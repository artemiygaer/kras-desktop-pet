using System.Drawing.Drawing2D;

namespace Kras;

internal enum Act { Beak, Flame, Knock, Wave, Jump, Scarf, Doze, Dance, Curious, Landing }
internal readonly record struct PetFrame(Pose Pose, int X = 0, int Y = 0, int Facing = 1, float Beak = 0);

internal sealed class Performance(Act act, double started, int facing)
{
    public Act Act { get; } = act;
    public double Started { get; } = started;
    public int Facing { get; } = facing;
    private static readonly int[] SleepFrames = [0, 1, 2, 3, 4, 4, 4, 5, 6, 7];
    private static readonly int[] ScarfFrames = [0, 1, 2, 3, 2, 3, 4, 5];
    private static readonly int[] WaveFrames = [0, 1, 2, 2, 1, 2, 3];
    private static readonly int[] CuriousFrames = [0, 1, 2, 3, 4, 4, 5];
    private static readonly PointF[][] Fractures =
    [
        [new(0,0), new(15,-13), new(30,-16), new(44,-39), new(61,-44), new(76,-63), new(99,-68)],
        [new(0,0), new(14,9), new(32,8), new(46,27), new(69,32), new(85,55), new(106,63)],
        [new(0,0), new(8,-27), new(3,-43), new(18,-62), new(22,-82)],
        [new(0,0), new(9,24), new(0,40), new(9,58), new(4,77)],
        [new(0,0), new(-13,-12), new(-31,-11), new(-43,-30), new(-55,-35)],
        [new(0,0), new(-15,8), new(-26,28), new(-46,31), new(-55,47)],
        [new(15,-13), new(24,-28), new(20,-47)],
        [new(46,27), new(38,43), new(43,58), new(33,69)],
        [new(69,32), new(88,28), new(96,36), new(120,39)],
        [new(44,-39), new(48,-56), new(52,-65)],
        [new(14,9), new(20,19), new(15,29)],
        [new(-26,28), new(-32,14), new(-46,11)]
    ];

    public double Duration => Act switch
    {
        Act.Beak => 0.78, Act.Flame => 1.65, Act.Knock => 1.95, Act.Wave => 1.14,
        Act.Jump => 0.8, Act.Scarf => 1.54, Act.Doze => 4.9, Act.Dance => 2.65,
        Act.Curious => 1.7, Act.Landing => 0.49, _ => 0
    };

    private Pose Profile => SpriteSheet.Look(Facing > 0 ? 4 : 12);

    public PetFrame Frame(double t)
    {
        switch (Act)
        {
            case Act.Beak:
                float click = Math.Max(Pulse(t, 0.19, 0.10), Pulse(t, 0.47, 0.10));
                return new(Profile, 0, (int)Math.Round(click * 2), Facing, click);
            case Act.Flame:
                return new(Profile, -(int)Math.Round(6 * Pulse(t, 0.22, 0.22)) * Facing, 0, Facing,
                    Math.Clamp((float)((t - 0.12) * 7), 0, 1) * Math.Clamp((float)((1.0 - t) * 5), 0, 1));
            case Act.Knock:
                float strike = Pulse(t, 0.46, 0.14);
                int recoil = (int)Math.Round(5 * Pulse(t, 0.61, 0.14));
                var pose = SpriteSheet.Look(strike > 0.36 ? (Facing > 0 ? 5 : 11) : (Facing > 0 ? 4 : 12));
                return new(pose, (-(int)(3 * Pulse(t, 0.24, 0.21)) + (int)(strike * 19) - recoil) * Facing,
                    (int)(strike * 5), Facing);
            case Act.Wave:
                return new(new Pose(3, Cell(WaveFrames, t, 0.16)));
            case Act.Jump:
                return new(new Pose(4, Math.Min((int)(t / 0.15), 4)), 0,
                    -(int)(13 * Math.Sin(Math.PI * Math.Clamp(t / 0.73, 0, 1))));
            case Act.Scarf:
                return new(new Pose(7, Cell(ScarfFrames, t, 0.19)));
            case Act.Doze:
                return new(new Pose(5, t is > 1.1 and < 4.2 ? 3 + (int)(t * 1.25) % 2 :
                    Cell(SleepFrames, t < 1.1 ? t : t - 3.18, 0.16)));
            case Act.Dance:
                var sway = Math.Sin(t * Math.PI * 2.3);
                var step = Math.Cos(t * Math.PI * 2.3);
                return new(new Pose(step > 0 ? 1 : 2, (int)(t * 12) % 8),
                    (int)(sway * 18), -(int)(Math.Abs(sway) * 7));
            case Act.Curious:
                return new(new Pose(8, Cell(CuriousFrames, t, 0.24)));
            case Act.Landing:
                return new(new Pose(4, t < 0.08 ? 3 : 4), 0, (int)(Pulse(t, 0.12, 0.12) * 4));
            default:
                return new(new Pose(0, 0));
        }
    }

    public static PointF BeakOrigin(int facing) => facing > 0 ? new(145, 78) : new(42, 81);

    public static void DrawBeak(Graphics graphics, int facing, float open)
    {
        if (open <= 0.04) return;
        var origin = BeakOrigin(facing);
        var state = graphics.Save();
        graphics.TranslateTransform(origin.X, origin.Y);
        graphics.ScaleTransform(facing, 1);
        using var mouth = new SolidBrush(Color.FromArgb(78, 28, 17));
        using var bill = new LinearGradientBrush(new PointF(0, 0), new PointF(0, 10),
            Color.FromArgb(237, 177, 108), Color.FromArgb(169, 79, 39));
        graphics.FillPolygon(mouth, [new PointF(-16, 1), new(-1, 0), new(1, 2 + open * 5), new(-9, 4 + open * 5)]);
        graphics.FillPolygon(bill, [new PointF(-15, 3), new(1, 2 + open * 5), new(-3, 5 + open * 5), new(-10, 5 + open * 5)]);
        graphics.Restore(state);
    }

    public void DrawEffect(Graphics g, double t)
    {
        switch (Act)
        {
            case Act.Flame:
                DrawFlame(g, t);
                break;
            case Act.Knock:
                if (t >= 0.46) DrawCrack(g, t - 0.46);
                break;
            case Act.Jump:
                if (t >= 0.55) DrawSparks(g, new(96, 199), t - 0.55, 0.25, 10, 50);
                break;
            case Act.Landing:
                DrawSparks(g, new(96, 199), t, 0.46, 12, 58);
                break;
            case Act.Doze:
                DrawSleep(g, t);
                break;
            case Act.Dance:
                for (int i = 0; i < 4; i++)
                {
                    var age = (t + i * 0.28) % 0.85;
                    DrawSparks(g, new PointF(95 + (i % 2 == 0 ? 43 : -43), 123 + i * 13), age, 0.61, 3, 44);
                }
                break;
            case Act.Curious:
                DrawCurious(g, t);
                break;
        }
    }

    private void DrawFlame(Graphics g, double t)
    {
        var age = t - 0.29;
        if (age < 0) return;
        var origin = BeakOrigin(Facing);
        var state = g.Save();
        g.TranslateTransform(origin.X + Facing * 2, origin.Y + 1);
        g.ScaleTransform(Facing, 1);
        if (age < 0.67)
        {
            var power = Math.Min(1, Math.Min(age * 9, (0.67 - age) * 7));
            var length = (float)(25 + 109 * power);
            FillTongue(g, length * 1.08f, (float)(25 * power), -1, age + 0.26,
                Color.FromArgb(0, 246, 86, 10), Color.FromArgb(82, 255, 152, 20));
            FillTongue(g, length * (0.75f + (float)Math.Sin(age * 48) * 0.09f), (float)(10 * power),
                -8, age + 0.48, Color.FromArgb(104, 239, 88, 15), Color.FromArgb(208, 255, 160, 30));
            FillTongue(g, length, (float)(15 * power), -3, age, Color.FromArgb(196, 236, 82, 16),
                Color.FromArgb(219, 255, 171, 33));
            FillTongue(g, length * 0.83f, (float)(11 * power), 1, age + 0.31, Color.FromArgb(255, 154, 26),
                Color.FromArgb(244, 255, 224, 89));
            FillTongue(g, length * 0.52f, (float)(6 * power), 2, age + 0.52, Color.FromArgb(255, 210, 45),
                Color.FromArgb(254, 255, 251, 195));
        }

        for (int i = 0; i < 27; i++)
        {
            var local = age - i * 0.025;
            if (local < 0 || local > 0.72) continue;
            var x = (float)((82 + Noise(i, 2) * 120) * local);
            var y = (float)((Noise(i, 3) - 0.5) * 63 * local - 15 * local * local);
            var radius = (float)((1.6 + Noise(i, 4) * 3.5) * (1 - local));
            var alpha = (int)(234 * (1 - local / 0.72));
            using var brush = new SolidBrush(Color.FromArgb(alpha, 255, (int)(125 + 115 * Noise(i, 5)), 37));
            g.FillEllipse(brush, x - radius, y - radius, radius * 2, radius * 2);
        }

        for (int i = 0; i < 3; i++)
        {
            var local = (age - 0.64 - i * 0.14) * 1.5;
            if (local < 0 || local >= 1) continue;
            var size = 5 + (float)local * 15;
            using var smoke = new Pen(Color.FromArgb((int)(125 * (1 - local)), 192, 178, 169), 2.3f);
            g.DrawEllipse(smoke, (float)(8 + local * 36) - size / 2,
                (float)(-3 - local * 43) - size / 2, size, size * 0.83f);
        }
        g.Restore(state);
    }

    private static void FillTongue(Graphics g, float length, float height, float y, double t, Color tip, Color core)
    {
        if (height < 0.05f) return;
        var flicker = (float)Math.Sin(t * 41) * height * 0.38f;
        using var path = new GraphicsPath();
        path.AddBezier(0, y, length * 0.22f, y - height, length * 0.67f, y - height * 1.2f,
            length, y - height * 0.48f + flicker);
        path.AddBezier(length, y - height * 0.48f + flicker, length * 0.71f, y + height * 0.14f,
            length * 0.46f, y + height * 1.14f, length * 0.30f, y + height * 0.48f);
        path.AddBezier(length * 0.30f, y + height * 0.48f, length * 0.18f, y + height * 0.67f, 4, y + 3, 0, y);
        path.CloseFigure();
        using var brush = new LinearGradientBrush(new PointF(0, y), new PointF(length, y), core, tip);
        g.FillPath(brush, path);
    }

    private void DrawCrack(Graphics g, double age)
    {
        var alpha = (int)(255 * Math.Clamp((1.44 - age) / 0.52, 0, 1));
        if (alpha <= 0) return;
        var tip = BeakOrigin(Facing);
        float impactX = tip.X + Facing * 20;
        float impactY = tip.Y + 12;
        var state = g.Save();
        g.TranslateTransform(impactX, impactY);
        g.ScaleTransform(Facing, 1);

        using var shadow = new Pen(Color.FromArgb(alpha * 180 / 255, 28, 22, 26), 2.3f);
        using var edge = new Pen(Color.FromArgb(alpha * 218 / 255, 240, 246, 255), 0.9f);
        shadow.LineJoin = edge.LineJoin = LineJoin.Round;
        for (int i = 0; i < Fractures.Length; i++)
        {
            var branch = Fractures[i];
            var growth = Math.Clamp((age + 0.055 - (i >= 6 ? 0.058 : 0)) * 7, 0, 1);
            if (growth <= 0) continue;
            var points = Math.Min(branch.Length, 2 + (int)(growth * (branch.Length - 1)));
            var segment = new PointF[points];
            Array.Copy(branch, segment, points);
            var p = branch[points - 2];
            var q = branch[points - 1];
            var partial = (float)Math.Clamp(growth * (branch.Length - 1) - (points - 2), 0, 1);
            segment[^1] = new PointF(p.X + (q.X - p.X) * partial, p.Y + (q.Y - p.Y) * partial);
            g.DrawLines(shadow, segment);
            g.TranslateTransform(0.75f, -0.75f);
            g.DrawLines(edge, segment);
            g.TranslateTransform(-0.75f, 0.75f);
        }

        if (age < 0.22)
        {
            var radius = 4 + 39 * (float)age;
            using var flash = new SolidBrush(Color.FromArgb((int)(218 * (1 - age / 0.22)), 255, 248, 225));
            Star(g, flash, 0, 0, radius, radius * 0.27f);
        }
        g.Restore(state);
    }

    private static void DrawSleep(Graphics g, double t)
    {
        using var font = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
        for (int i = 0; i < 3; i++)
        {
            var age = (t - 0.86 - i * 0.4) % 1.55;
            if (age <= 0 || t >= 4.3) continue;
            var alpha = (int)(217 * Math.Clamp(Math.Min(age * 5, (1.55 - age) * 1.4), 0, 1));
            using var ink = new SolidBrush(Color.FromArgb(alpha, 213, 227, 255));
            using var shadow = new SolidBrush(Color.FromArgb(alpha * 2 / 3, 56, 49, 90));
            float x = 132 + (float)(13 * age) + i * 4, y = 44 - (float)(23 * age);
            g.DrawString("z", font, shadow, x + 1, y + 1);
            g.DrawString("z", font, ink, x, y);
        }
    }

    private static void DrawCurious(Graphics g, double t)
    {
        if (t < 0.25) return;
        var alpha = (int)(238 * Math.Clamp(Math.Min((t - 0.25) * 8, (1.7 - t) * 4), 0, 1));
        using var pen = new Pen(Color.FromArgb(alpha, 255, 219, 139), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var ink = new SolidBrush(pen.Color);
        g.DrawBezier(pen, 146, 34, 147, 23, 164, 24, 161, 33);
        g.DrawBezier(pen, 161, 33, 161, 37, 153, 38, 153, 43);
        g.FillEllipse(ink, 151.3f, 47, 3.4f, 3.4f);
    }

    private static void DrawSparks(Graphics g, PointF center, double age, double duration, int count, float speed)
    {
        if (age < 0 || age > duration) return;
        var step = (float)(age / duration);
        for (int i = 0; i < count; i++)
        {
            var angle = Noise(i, 7) * Math.Tau;
            var distance = (float)(speed * step * (0.3 + Noise(i, 8) * 0.7));
            var x = center.X + (float)Math.Cos(angle) * distance;
            var y = center.Y + (float)Math.Sin(angle) * distance * 0.47f;
            var size = (float)((2 + 3 * Noise(i, 9)) * (1 - step * 0.55));
            using var ink = new SolidBrush(Color.FromArgb((int)(230 * (1 - step)), 255,
                i % 3 == 0 ? 162 : 221, i % 5 == 0 ? 185 : 99));
            Star(g, ink, x, y, size, size * 0.34f);
        }
    }

    private static void Star(Graphics g, Brush brush, float x, float y, float outer, float inner)
    {
        g.FillPolygon(brush,
        [
            new PointF(x, y - outer), new(x + inner, y - inner), new(x + outer, y),
            new(x + inner, y + inner), new(x, y + outer), new(x - inner, y + inner),
            new(x - outer, y), new(x - inner, y - inner)
        ]);
    }

    private static double Noise(int index, int salt)
    {
        uint value = unchecked((uint)(index + 31 * salt) * 747796405u + 2891336453u);
        var word = unchecked(((value >> (int)((value >> 28) + 4)) ^ value) * 277803737u);
        return ((word >> 22) ^ word) / (double)uint.MaxValue;
    }

    private static float Pulse(double t, double center, double halfWidth) =>
        (float)Math.Max(0, 1 - Math.Abs(t - center) / halfWidth);

    private static int Cell(int[] cells, double t, double step) =>
        cells[Math.Clamp((int)(t / step), 0, cells.Length - 1)];
}
