using System.Drawing.Drawing2D;

namespace Kras;

internal sealed partial class Performance
{
    private const double Perch = 2.27, Departure = 2.93;

    // Track the free flight first. Once within reach the beak drives the visitor's position.
    private PointF Approach(double t)
    {
        float u = (float)Math.Clamp(t / Perch, 0, 1);
        float x, y;
        if (Act == Act.Snowflake)
        {
            x = 68 + 36 * MathF.Sin(3.2f * MathF.PI * u + 0.4f);
            y = -42 + 112 * u + 6 * MathF.Sin(5 * MathF.PI * u);
        }
        else
        {
            x = 119 - 104 * MathF.Sin(MathF.PI * u) + 10 * MathF.Sin(5 * MathF.PI * u);
            y = 93 - 102 * MathF.Sin(MathF.PI * u) - 13 * MathF.Sin(4 * MathF.PI * u);
        }
        return new(96 + Facing * x, y);
    }

    private PetFrame VisitorFrame(double t)
    {
        if (t < 1.65)
        {
            var spot = Approach(t);
            double angle = Math.Atan2(spot.X - 96, 77 - spot.Y);
            angle += (Facing * Math.PI / 2 - angle) * Smooth((t - 1.46) / 0.19);
            int look = ((int)Math.Round(angle * 8 / Math.PI) + 16) % 16;
            float interest = Window(t, 0, 1.65, 0.38, 0.33);
            return new(SpriteSheet.Look(look), Facing: Facing, Lean: (spot.X - 96) * 0.11f * interest,
                Compression: -0.05f * interest);
        }

        float lift = Window(t, 1.65, Departure + 0.44, 0.45, 0.57);
        float touch = Bump(t, Perch + 0.12, 0.18);
        float toss = Bump(t, Departure + 0.14, 0.24);
        return ProfileFrame(9 * lift - 6 * toss, -0.036f * lift + 0.045f * touch,
            -12 * lift + 8 * touch - 9 * toss, wings: 14 * toss, blink: Bump(t, Perch + 0.16, 0.12));
    }

    private PointF VisitorPosition(double t)
    {
        var spot = Approach(t);
        if (t < 1.65) return spot;
        bool snow = Act == Act.Snowflake;
        var beak = Mouth(VisitorFrame(snow ? t : Math.Min(t, Departure)));
        float p = (float)Smooth((t - 1.65) / (Perch - 1.65));
        float away = snow ? 0 : (float)Smooth((t - Departure) / 0.75);
        return new(spot.X + p * (beak.X - 6 * Facing - spot.X) + Facing * away * 76,
            spot.Y + p * (beak.Y - (snow ? 17 : 12) - spot.Y) - 78 * away);
    }

    private void DrawFirefly(Graphics g, double t)
    {
        for (int i = 9; i >= 0; i--)
        {
            double sample = t - i * 0.027;
            if (sample < 0) continue;
            var point = VisitorPosition(sample);
            float fade = Window(t, 0, Duration, 0.18, 0.32);
            if (i > 0)
            {
                fade *= 1 - Window(t, Perch, Departure + 0.15, 0.20, 0.14);
                using var trail = new SolidBrush(Color.FromArgb((int)(fade * (180 - 18 * i)), 195, 255, 171));
                Star(g, trail, point.X, point.Y, 3.1f - 0.17f * i, 0.94f);
                continue;
            }
            int alpha = (int)(fade * 255);
            float beat = (float)Math.Sin(t * Math.Tau * 12);
            float shine = 0.84f + 0.16f * (float)Math.Sin(t * 15);
            FlameEffect.Glow(g, point.X, point.Y, 25, 23, Color.FromArgb((int)(alpha * shine * 0.74f), 191, 255, 92));
            using var shell = new SolidBrush(Color.FromArgb(alpha, 53, 65, 47));
            using var light = new SolidBrush(Color.FromArgb(alpha, 251, 255, 156));
            using var wing = new SolidBrush(Color.FromArgb(alpha * 3 / 4, 220, 251, 245));
            float h = 5 + beat * 3;
            g.FillEllipse(wing, point.X - 8, point.Y - h, 8, h);
            g.FillEllipse(wing, point.X, point.Y - h, 8, h);
            g.FillEllipse(shell, point.X - 3.4f, point.Y - 4, 6.8f, 9.5f);
            g.FillEllipse(light, point.X - 2.9f, point.Y - 1, 5.8f, 6);
        }
    }

    private void DrawSnowflake(Graphics g, double t)
    {
        var p = VisitorPosition(t);
        float visible = Window(t, 0, 3.22, 0.32, 0.38);
        float spin = (float)(125 * Math.Min(t, Perch));
        Crystal(g, p, 10.5f * visible, spin, visible);
        if (t > Departure)
            DrawSparks(g, VisitorPosition(Departure), t - Departure, 0.72, 10, 43);
        for (int i = 0; i < 7; i++)
        {
            float u = (float)((t - i * 0.18) / 2.72);
            if (u <= 0 || u >= 1) continue;
            float x = 96 + (i % 2 == 0 ? 1 : -1) * (75 + 45 * (float)Noise(i, 2)) + 15 * MathF.Sin(7 * u + i);
            Crystal(g, new(x, -31 + 210 * u), 3 + i % 3, 80 * u, 0.75f * Window(u, 0, 1, 0.2, 0.3));
        }
    }

    private static void Crystal(Graphics g, PointF p, float radius, float angle, float fade)
    {
        if (radius < 0.4f || fade < 0.01f) return;
        var state = g.Save();
        g.TranslateTransform(p.X, p.Y);
        g.RotateTransform(angle);
        FlameEffect.Glow(g, 0, 0, radius * 2.5f, radius * 2.5f, Color.FromArgb((int)(175 * fade), 112, 199, 255));
        using var ice = new Pen(Color.FromArgb((int)(255 * fade), 225, 251, 255), radius > 6 ? 1.7f : 1)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 0; i < 6; i++)
        {
            g.DrawLine(ice, 0, 0, 0, radius);
            if (radius > 6)
            {
                g.DrawLine(ice, 0, radius * 0.55f, -2.4f, radius * 0.79f);
                g.DrawLine(ice, 0, radius * 0.55f, 2.4f, radius * 0.79f);
            }
            g.RotateTransform(60);
        }
        g.Restore(state);
    }
}
