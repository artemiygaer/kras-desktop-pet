using System.Drawing.Drawing2D;

namespace Kras;

internal sealed partial class Performance
{
    private static readonly double[] WormTaps = [0.42, 0.88, 1.37];
    private static readonly double[] WingBeats = [0.55, 1.09, 1.63, 2.17];
    private static readonly double[] BeakClicks = [0.24, 0.52];
    private static readonly double[] KnockClicks = [0.46];

    public ReadOnlySpan<double> SoundCues => Act switch
    {
        Act.Beak => BeakClicks, Act.Knock => KnockClicks, Act.Worm => WormTaps, _ => []
    };

    private PetFrame WormFrame(double t)
    {
        if (t >= 3.80) return new(new Pose(8, t < 4.12 ? 5 : 4));
        if (t < 1.54)
        {
            float strike = 0;
            foreach (double tap in WormTaps) strike = Math.Max(strike, Pulse(t, tap, 0.12));
            return new(Profile, X: Facing * (int)Math.Round(24 * strike), Y: (int)(strike * 2), Facing: Facing);
        }

        double pull = Smooth((t - 1.83) / 0.66);
        double reach = Smooth((t - 1.54) / 0.24);
        float chewing = Math.Max(Pulse(t, 3.07, 0.19), Pulse(t, 3.46, 0.19));
        return new(Profile, X: Facing * (int)Math.Round(reach * (23 - 31 * pull)),
            Y: -(int)Math.Round(4 * pull), Facing: Facing,
            Beak: (float)(0.44 * reach * (1 - Smooth((t - 3.42) / 0.25)) + 0.46 * chewing));
    }

    private void DrawWormScene(Graphics g, double t)
    {
        var bill = BeakOrigin(Facing);
        float holeX = bill.X + 24 * Facing, holeY = bill.Y + 2;
        float fade = (float)(1 - Smooth((t - 3.70) / 0.85));
        if (t >= WormTaps[0])
        {
            int strikes = t >= WormTaps[2] ? 3 : t >= WormTaps[1] ? 2 : 1;
            using var shade = new SolidBrush(Color.FromArgb((int)(210 * fade), 42, 25, 38));
            using var rim = new Pen(Color.FromArgb((int)(202 * fade), 250, 230, 226), 1.05f);
            float holeSize = 3 + strikes * 2;
            g.FillEllipse(shade, holeX - holeSize, holeY - holeSize * 0.65f, holeSize * 2, holeSize * 1.3f);
            g.DrawEllipse(rim, holeX - holeSize, holeY - holeSize * 0.65f, holeSize * 2, holeSize * 1.3f);
            for (int i = 0; i < strikes * 3; i++)
            {
                double angle = i * Math.Tau / 9 + 0.2;
                float radius = 11 + (float)(Noise(i, 2) * strikes * 7);
                float x = (float)Math.Cos(angle), y = (float)Math.Sin(angle);
                g.DrawLines(rim, [new PointF(holeX + x * 5, holeY + y * 5),
                    new(holeX + x * radius * 0.67f + y * 2, holeY + y * radius * 0.67f),
                    new(holeX + x * radius, holeY + y * radius)]);
            }
            foreach (double tap in WormTaps) DrawSparks(g, new(holeX, holeY), t - tap, 0.20, 6, 25);
        }
        if (t < 1.63 || t >= 3.64) return;

        var frame = Frame(t);
        float x0 = bill.X + frame.X, y0 = bill.Y + frame.Y + 3;
        double detach = Smooth((t - 2.03) / 0.48);
        double pickup = Smooth((t - 1.63) / 0.15);
        double eaten = 0.32 * Smooth((t - 2.94) / 0.25) + 0.68 * Smooth((t - 3.30) / 0.34);
        float length = (float)(pickup * (1 - eaten));
        float tailX = (float)((holeX - x0) * (1 - detach) + Facing * (16 * detach * length));
        float tailY = (float)((holeY - y0) * (1 - detach) + 43 * detach * length);
        var points = new PointF[17];
        for (int i = 0; i < points.Length; i++)
        {
            float p = i / (float)(points.Length - 1);
            float wave = (float)(Math.Sin(t * 15 - p * 9) * Math.Sin(Math.PI * p) * 7 * length);
            points[i] = new(x0 + tailX * p + wave * Facing, y0 + tailY * p + 15 * (float)Math.Sin(p * Math.PI) * length);
        }
        float width = Math.Max(0.35f, 6.6f * (float)Math.Sqrt(pickup * (1 - eaten)));
        using var edge = new Pen(Color.FromArgb(229, 98, 36, 54), width + 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var pink = new Pen(Color.FromArgb(255, 238, 129, 121), width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var highlight = new Pen(Color.FromArgb(193, 255, 199, 157), Math.Max(0.4f, width * 0.26f));
        g.DrawCurve(edge, points, 0.42f);
        g.DrawCurve(pink, points, 0.42f);
        for (int i = 3; i < points.Length - 2; i += 3)
            g.DrawLine(highlight, points[i].X - width * 0.21f, points[i].Y - width * 0.26f,
                points[i].X + width * 0.20f, points[i].Y - width * 0.14f);
    }

    private PetFrame GlowFrame(double t)
    {
        var opening = (float)(Smooth((t - 0.05) / 0.32) * (1 - Smooth((t - 2.29) / 0.55)));
        float stroke = (float)Math.Sin((t - 0.17) * Math.Tau / 0.54);
        return new(SpriteSheet.FlightPose(Facing), Facing: Facing, Wingbeat: stroke, WingSpread: opening);
    }

    private void DrawWingGlow(Graphics g, double t)
    {
        for (int beat = 0; beat < WingBeats.Length; beat++)
        {
            double elapsed = t - WingBeats[beat];
            if (elapsed < 0 || elapsed > 0.95) continue;
            var flap = GlowFrame(WingBeats[beat]);
            for (int side = -1; side <= 1; side += 2)
            {
                var tip = FlightSprite.Tip(Facing, side, flap.WingSpread, flap.Wingbeat);
                DrawWingTrail(g, tip, side, beat, elapsed);
            }
        }
    }

    private static void DrawWingTrail(Graphics g, PointF tip, int side, int beat, double t)
    {
        double travel = Smooth(t / 0.85);
        float x = tip.X + side * (float)(travel * 95);
        float y = tip.Y - (float)(travel * 52 + Math.Sin(travel * Math.PI) * 15);
        int alpha = (int)(203 * Smooth(t / 0.09) * (1 - Smooth(t / 0.83)));
        if (alpha > 0)
        {
            using var trail = new GraphicsPath();
            trail.AddBezier(x - side * 31, y + 13, x - side * 23, y + 1, x - side * 12, y - 10, x, y - 7);
            using var haze = new Pen(Color.FromArgb(alpha / 3, 255, 98, 116), 10) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var ribbon = new Pen(Color.FromArgb(alpha, 255, 194, 115), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawPath(haze, trail);
            g.DrawPath(ribbon, trail);
            FlameEffect.Glow(g, x, y - 6, 20, 15, Color.FromArgb(alpha, 255, 180, 103));
        }

        for (int i = 0; i < 10; i++)
        {
            int seed = i + beat * 10;
            double life = (t - i * 0.018) / 0.76;
            if (life < 0 || life >= 1) continue;
            int a = (int)(247 * Smooth(life / 0.11) * (1 - Smooth(life)));
            float px = tip.X + side * (float)(life * (46 + Noise(seed, 4) * 93));
            float py = tip.Y - (float)(life * (13 + Noise(seed, 8) * 72) - 19 * life * life);
            float size = (float)((1.1 + Noise(seed, 5) * 3.15) * (1 - 0.47 * life));
            using var light = new SolidBrush(Color.FromArgb(a, 255, i % 3 == 0 ? 188 : 236, i % 3 == 0 ? 209 : 164));
            Star(g, light, px, py, size, size * 0.32f);
        }
    }
}
