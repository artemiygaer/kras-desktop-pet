using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Kras;

internal sealed class FlameEffect : IDisposable
{
    private const int Width = 178, Height = 108, MouthX = 9, MouthY = 76;
    private const double BreathLength = 0.62, FlowSpeed = 315;
    private static readonly float[] Turbulence = CreateTurbulence();
    private static readonly Color[] Heat =
    [
        Color.FromArgb(195, 32, 7), Color.FromArgb(248, 60, 9), Color.FromArgb(255, 108, 13),
        Color.FromArgb(255, 153, 20), Color.FromArgb(255, 190, 36), Color.FromArgb(255, 221, 80),
        Color.FromArgb(255, 239, 133), Color.FromArgb(255, 250, 192), Color.FromArgb(255, 255, 232)
    ];

    private readonly Bitmap plume = new(Width, Height, PixelFormat.Format32bppArgb);
    private readonly int[] pixels = new int[Width * Height];

    public void Draw(Graphics graphics, double time, Performance scene)
    {
        double age = time - 0.28;
        if (age <= 0) return;
        // After the last exhalation the plume drifts on without following the recovering head.
        var frame = scene.Frame(Math.Min(time, 0.28 + BreathLength));
        var mouth = Performance.Mouth(frame);
        var state = graphics.Save();
        graphics.TranslateTransform(mouth.X + frame.Facing * 2, mouth.Y + 2);
        graphics.RotateTransform((frame.Front?.Roll ?? 0) * 0.70f);
        graphics.ScaleTransform(frame.Facing, 1);

        DrawSmoke(graphics, age);
        if (age < BreathLength + Width / FlowSpeed)
        {
            int reflectedLight = (int)(111 * Smooth(age / 0.13) * Smooth((BreathLength - age) / 0.19));
            if (reflectedLight > 0)
                Glow(graphics, -11, 0, 24, 17, Color.FromArgb(reflectedLight, 255, 158, 69));
            PaintPlume(age);
            graphics.DrawImage(plume, new Rectangle(-MouthX, -MouthY, Width, Height),
                new Rectangle(0, 0, Width, Height), GraphicsUnit.Pixel);
        }
        DrawEmbers(graphics, age);
        graphics.Restore(state);
    }

    private void PaintPlume(double age)
    {
        Array.Clear(pixels);
        for (int col = 0; col < Width; col++)
        {
            int x = col - MouthX;
            double distance = Math.Max(0, x);
            double along = distance / 158;
            double drift = (distance - FlowSpeed * age) / 22;
            double launch = age - distance / FlowSpeed;
            double breakup = Noise(drift, 11) - 0.5;
            double feed = Smooth((launch + breakup * along * 0.10) / 0.09) *
                Smooth((BreathLength - launch + breakup * along * 0.11) / 0.15);
            double fade = Smooth((1.06 - along) / 0.42) * Smooth((x + MouthX) / (double)MouthX);
            if (feed * fade < 0.01) continue;

            double bend = -35 * along * along + 22 * along * (Noise(drift, 6) - 0.5);
            double radius = (4 + 30 * along) * (0.32 + feed * 0.68) * (0.74 + Noise(drift, 8) * 0.47);
            double center = MouthY + bend;
            int first = Math.Max(0, (int)(center - radius * 2.3));
            int last = Math.Min(Height - 1, (int)(center + radius * 2.3));
            for (int row = first; row <= last; row++)
            {
                double across = (row - center) / radius;
                double rolling = Noise(drift + across * 0.65, row / 12.0 - age * 3);
                double detail = Noise(drift * 2.2, row / 5.2 + age * 5);
                double density = 1 - across * across + (rolling - 0.5) * (0.45 + along * 1.65) + (detail - 0.5) * 0.28;
                double body = Smooth((density + 0.19) / 0.45) * feed * fade;
                double halo = Math.Max(0, 1 - Math.Abs(across) / 2.1);
                double opacity = Math.Clamp(body * (0.68 + 0.31 * density) + halo * halo * 0.20 * feed * fade, 0, 1);
                if (opacity < 0.008) continue;

                double temperature = (0.45 * density + 0.34 * rolling + 0.24 * detail + 0.18) * (1.13 - along * 0.67);
                pixels[row * Width + col] = FireColor(temperature, opacity);
            }
        }

        var data = plume.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { plume.UnlockBits(data); }
    }

    private static void DrawEmbers(Graphics graphics, double age)
    {
        for (int i = 0; i < 29; i++)
        {
            double time = age - i * 0.023;
            double lifetime = 0.35 + Turbulence[i + 64] * 0.34;
            if (time < 0 || time >= lifetime) continue;

            double speed = 107 + 137 * Turbulence[i + 96];
            float x = (float)(speed * time - 45 * time * time);
            float y = (float)((Turbulence[i + 128] - 0.47) * 94 * time - 50 * time * time);
            float size = (1 + Turbulence[i + 192] * 2.2f) * (float)(1 - time / lifetime * 0.7);
            double twinkle = 0.83 + 0.17 * Math.Sin(time * 48 + i);
            int alpha = (int)(228 * Smooth(1 - time / lifetime) * twinkle);
            int yellow = 118 + (int)(Turbulence[i + 160] * 116);
            if (i % 3 == 0)
                Glow(graphics, x, y, size * 3.9f, size * 3.1f, Color.FromArgb(alpha / 2, 255, 113, 15));
            using var brush = new SolidBrush(Color.FromArgb(alpha, 255, yellow, 61));
            graphics.FillEllipse(brush, x - size, y - size * 0.56f, size * 2, size * 1.12f);
        }
    }

    private static void DrawSmoke(Graphics graphics, double age)
    {
        for (int i = 0; i < 9; i++)
        {
            double time = age - (0.23 + i * 0.073);
            if (time < 0 || time > 0.73) continue;

            float x = (float)(28 + i * 8 + time * (35 + Turbulence[256 + i] * 29));
            float y = (float)(-3 - 25 * time - 36 * time * time + Math.Sin(i * 3 + time * 8) * 8);
            float radius = (float)(9 + 23 * time);
            int alpha = (int)(75 * Smooth(time / 0.2) * Smooth((0.73 - time) / 0.45));
            Glow(graphics, x, y, radius * 1.22f, radius, Color.FromArgb(alpha, 125, 102, 97));
        }
    }

    internal static void Glow(Graphics graphics, float x, float y, float radiusX, float radiusY, Color center)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(x - radiusX, y - radiusY, radiusX * 2, radiusY * 2);
        using var glow = new PathGradientBrush(path)
        {
            CenterColor = center,
            SurroundColors = [Color.FromArgb(0, center)],
            Blend = new Blend { Factors = [0, 0.2f, 0.58f, 1], Positions = [0, 0.37f, 0.63f, 1] }
        };
        graphics.FillPath(glow, path);
    }

    private static int FireColor(double temperature, double opacity)
    {
        double index = Math.Clamp(temperature, 0, 0.999) * (Heat.Length - 1);
        int low = (int)index;
        var a = Heat[low];
        var b = Heat[low + 1];
        double mix = index - low;
        int red = (int)(a.R + (b.R - a.R) * mix);
        int green = (int)(a.G + (b.G - a.G) * mix);
        int blue = (int)(a.B + (b.B - a.B) * mix);
        return ((int)(opacity * 255) << 24) | (red << 16) | (green << 8) | blue;
    }

    private static double Noise(double x, double y)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        double tx = Smooth(x - ix), ty = Smooth(y - iy);
        int col = ix & 31, nextCol = (ix + 1) & 31;
        int row = (iy & 31) * 32, nextRow = ((iy + 1) & 31) * 32;
        double top = Turbulence[row + col] * (1 - tx) + Turbulence[row + nextCol] * tx;
        double bottom = Turbulence[nextRow + col] * (1 - tx) + Turbulence[nextRow + nextCol] * tx;
        return top * (1 - ty) + bottom * ty;
    }

    private static float[] CreateTurbulence()
    {
        var random = new Random(2178);
        var samples = new float[32 * 32];
        for (int i = 0; i < samples.Length; i++) samples[i] = random.NextSingle();
        return samples;
    }

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public void Dispose() => plume.Dispose();
}
