using System.Drawing.Drawing2D;

namespace Kras;

internal sealed partial class Performance
{
    private static readonly double[] WormTaps = [0.42, 0.88, 1.37];
    private static readonly double[] WingBeats = [0.49, 1.03, 1.57, 2.11];
    private static readonly double[] BeakClicks = [0.24, 0.52];
    private static readonly double[] KnockClicks = [0.46];

    public ReadOnlySpan<double> SoundCues => Act switch
    {
        Act.Beak => BeakClicks, Act.Knock => KnockClicks, Act.Worm => WormTaps, _ => []
    };

    private void DrawHearts(Graphics g, double t)
    {
        using var heart = new GraphicsPath();
        heart.AddBezier(0, 9, -18, -3, -7, -13, 0, -6);
        heart.AddBezier(0, -6, 7, -13, 18, -3, 0, 9);
        for (int i = 0; i < 3; i++)
        {
            double birth = 0.14 + 0.21 * i;
            double age = (t - birth) / 1.08;
            if (age <= 0 || age >= 1) continue;
            var start = FrontSprite.HeadPoint(Frame(birth), new(96 + Facing * 39, 59));
            float x = start.X + Facing * (float)(22 + age * 26 + Math.Sin(age * 5 + i) * 8);
            float y = start.Y - (float)(age * 78) + i * 4;
            int alpha = (int)(255 * Smooth(age / 0.13) * Smooth((1 - age) / 0.34));
            float scale = (float)((i == 1 ? 1.18 : 0.75) * Smooth(age / 0.18));
            if (scale < 0.01f) continue;
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(Facing * (i == 1 ? 14 : -9));
            g.ScaleTransform(scale, scale);
            FlameEffect.Glow(g, 0, 0, 21, 21, Color.FromArgb(alpha / 2, 255, 138, 92));
            using var red = new LinearGradientBrush(new Point(0, -10), new Point(0, 10),
                Color.FromArgb(alpha, 255, 133, 109), Color.FromArgb(alpha, 210, 26, 54));
            using var rim = new Pen(Color.FromArgb(alpha, 255, 225, 160), 1.3f);
            g.FillPath(red, heart);
            g.DrawPath(rim, heart);
            using var highlight = new SolidBrush(Color.FromArgb(alpha, 255, 248, 218));
            g.FillEllipse(highlight, -6.5f, -6, 3.4f, 2.4f);
            g.Restore(state);
        }
    }

    private PetFrame WormFrame(double t)
    {
        if (t >= 3.80)
        {
            float nod = Bump(t, 3.99, 0.18), relax = Bump(t, 4.31, 0.28);
            return ProfileFrame(7 * nod - 4 * relax, 0.08f * nod - 0.036f * relax,
                7 * nod - 4 * relax, blink: Window(t, 3.80, 4.27, 0.13, 0.16));
        }
        // Let the last recoil return to neutral before reaching into the hole.
        double ready = WormTaps[^1] + 0.26;
        if (t < ready) return ScreenPeck(t, WormTaps);

        float pull = (float)Smooth((t - 1.85) / 0.67);
        float reach = (float)Smooth((t - ready) / (1.78 - ready));
        float release = (float)(1 - Smooth((t - 3.42) / 0.38));
        float strain = Bump(t, 2.19, 0.18) - 0.55f * Bump(t, 2.47, 0.18);
        float chewing = Math.Max(Bump(t, 3.07, 0.20), Bump(t, 3.46, 0.20));
        float grip = reach * (1 - pull);
        float recoil = pull * release;
        return ProfileFrame(30 * grip - 17 * recoil + 11 * strain + 8 * chewing,
            0.09f * grip + 0.08f * strain - 0.046f * recoil + 0.095f * chewing,
            10 * grip - 12 * recoil + 7 * chewing, 0.38f * reach * release + 0.49f * chewing,
            24 * Bump(t, 2.47, 0.34), Bump(t, 2.43, 0.12));
    }

    private PetFrame ScreenPeck(double t, ReadOnlySpan<double> taps)
    {
        float brace = 0, strike = 0, rebound = 0;
        foreach (double tap in taps)
        {
            brace = Math.Max(brace, Bump(t, tap - 0.15, 0.12));
            strike = Math.Max(strike, Bump(t, tap, 0.105));
            rebound = Math.Max(rebound, Bump(t, tap + 0.14, 0.12));
        }
        return ScreenPeckPose(strike, brace, rebound);
    }

    private PetFrame ScreenPeckPose(float strike, float brace, float rebound) =>
        ProfileFrame(30 * strike - 14 * brace - 10 * rebound,
            0.09f * strike - 0.05f * brace + 0.035f * rebound,
            10 * strike - 7 * brace - 4 * rebound, wings: 12 * strike + 8 * rebound);

    private void DrawWormScene(Graphics g, double t)
    {
        var contact = Mouth(ScreenPeckPose(1, 0, 0));
        float holeX = contact.X + 2 * Facing, holeY = contact.Y + 1;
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
        if (t < 1.78 || t >= 3.64) return;

        double pickup = Smooth((t - 1.78) / 0.16);
        double eaten = 0.32 * Smooth((t - 2.94) / 0.25) + 0.68 * Smooth((t - 3.30) / 0.34);
        float length = (float)(pickup * (1 - eaten));
        // GDI+ can reject DrawCurve when all 17 control points round to the same pixel.
        // Skip the subpixel tail, including at the smallest supported scale (70%).
        if (43 * length * 0.7f < 1) return;

        var mouth = Mouth(Frame(t));
        float x0 = mouth.X, y0 = mouth.Y + 3;
        double detach = Smooth((t - 2.03) / 0.48);
        float tailX = (float)((holeX - x0) * (1 - detach) + Facing * (14 + 10 * Math.Sin((t - 2.2) * 9)) * detach * length);
        float tailY = (float)((holeY - y0) * (1 - detach) + 43 * detach * length);
        Span<PointF> points = stackalloc PointF[17];
        for (int i = 0; i < points.Length; i++)
        {
            float p = i / (float)(points.Length - 1);
            float wave = (float)(Math.Sin(t * 15 - p * 9) * Math.Sin(Math.PI * p) * 7 * length);
            points[i] = new(x0 + tailX * p + wave * Facing,
                y0 + tailY * p + (float)((7 + 7 * detach) * Math.Sin(p * Math.PI) * length));
        }
        float width = 6.6f * MathF.Sqrt(length);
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
        float opening = Window(t, 0.05, 2.92, 0.3, 0.53);
        float stroke = (float)Math.Cos((t - WingBeats[0]) * Math.Tau / 0.54);
        float swing = (float)Math.Sin(t * Math.Tau / 1.08) * opening;
        float wings = opening * (86 + 53 * stroke);
        return new(t is > 1.31 and < 2.31 ? Smile : Rest,
            Front: new(wings + 5 * swing, wings - 5 * swing, 6 * swing),
            Lean: 7 * swing, Compression: opening * (0.015f + 0.058f * stroke));
    }

    private void DrawWingGlow(Graphics g, double t)
    {
        float light = Window(t, 0.18, 2.79, 0.2, 0.37);
        if (light > 0)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var tip = FrontSprite.Tip(GlowFrame(t), side);
                FlameEffect.Glow(g, tip.X, tip.Y, 23, 23, Color.FromArgb((int)(207 * light), 255, 181, 73));
                using var glow = new Pen(Color.Transparent) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                using var gold = new Pen(Color.Transparent) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                // Follow the tip's actual arc, including the changing extension of the outer feathers.
                for (int i = 1; i <= 10; i++)
                {
                    var previous = FrontSprite.Tip(GlowFrame(t - i * 0.014), side);
                    float strength = light * (11 - i) / 10;
                    glow.Width = 9 * strength + 1;
                    glow.Color = Color.FromArgb((int)(69 * strength), 255, 112, 52);
                    gold.Width = 2.5f * strength + 0.5f;
                    gold.Color = Color.FromArgb((int)(244 * strength), 255, 230, 151);
                    g.DrawLine(glow, tip, previous);
                    g.DrawLine(gold, tip, previous);
                    tip = previous;
                }
            }
        }
        for (int beat = 0; beat < WingBeats.Length; beat++)
        {
            double elapsed = t - WingBeats[beat];
            if (elapsed < 0 || elapsed > 0.95) continue;
            var flap = GlowFrame(WingBeats[beat]);
            for (int side = -1; side <= 1; side += 2)
            {
                var tip = FrontSprite.Tip(flap, side);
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
