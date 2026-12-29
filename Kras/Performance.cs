using System.Drawing.Drawing2D;

namespace Kras;

internal enum Act { Beak, Flame, Knock, Wave, Jump, Scarf, Doze, Wake, Dance, Curious, Landing, Ruffle, Sneeze, Firefly, Worm, WingGlow, Pet }
internal readonly record struct PetFrame(Pose Pose, int X = 0, int Y = 0, int Facing = 1, float Beak = 0,
    float Wingbeat = 0, float WingSpread = 0, float Tilt = 0, float Compression = 0, float Lean = 0,
    SidePose? Side = null, float Shadow = 1, float Blink = 0);

internal sealed partial class Performance(Act act, double started, int facing, bool automatic)
{
    public Act Act { get; } = act;
    public double Started { get; } = started;
    public int Facing { get; } = facing;
    public bool Automatic { get; } = automatic;
    private const double DozeEntry = 0.78, WakeDuration = 0.54, NapDuration = 4.9;
    private const double JumpContact = 0.73, SneezeContact = 0.66;
    private static readonly int[] ScarfFrames = [0, 1, 2, 3, 2, 3, 4, 5];
    private static readonly int[] WaveFrames = [0, 1, 2, 2, 1, 2, 3];
    private static readonly int[] CuriousFrames = [0, 1, 2, 3, 4, 4, 5];
    private static readonly int[] JumpRise = [0, 15, 30, 18, 0];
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
        Act.Beak => 0.78, Act.Flame => 1.85, Act.Knock => 1.95, Act.Wave => 1.14,
        Act.Jump => 1.00, Act.Scarf => 1.54, Act.Doze => Automatic ? double.PositiveInfinity : NapDuration,
        Act.Wake => WakeDuration, Act.Dance => 2.65,
        Act.Curious => 1.7, Act.Landing => 0.49, Act.Ruffle => 1.42, Act.Sneeze => 1.6,
        Act.Firefly => 2.8, Act.Worm => 4.65, Act.WingGlow => 3.28, Act.Pet => 1.65, _ => 0
    };

    private Pose Profile => SpriteSheet.Look(Facing > 0 ? 4 : 12);

    public PetFrame Frame(double t)
    {
        switch (Act)
        {
            case Act.Beak:
                float click = Math.Max(Pulse(t, 0.19, 0.10), Pulse(t, 0.47, 0.10));
                float beakFollow = Bump(t, 0.22, 0.14) + Bump(t, 0.50, 0.14);
                float beakPrep = Bump(t, 0.09, 0.09) + Bump(t, 0.37, 0.09);
                return new(Profile, Facing: Facing, Beak: click, Lean: Facing * (16 * beakFollow - 8 * beakPrep),
                    Compression: 0.055f * beakFollow - 0.025f * beakPrep, Tilt: Facing * 5 * beakFollow);
            case Act.Flame:
                float inhale = Bump(t, 0.20, 0.20);
                float breath = (float)(Smooth((t - 0.24) / 0.13) * Smooth((1.12 - t) / 0.28));
                float recoil = Bump(t, 0.39, 0.19);
                float exhaleRecovery = Bump(t, 1.26, 0.37);
                return new(Profile, Facing: Facing, Beak: breath,
                    Lean: Facing * (21 * breath - 17 * inhale - 5 * recoil - 11 * exhaleRecovery),
                    Compression: -0.07f * inhale + 0.10f * breath + 0.045f * exhaleRecovery,
                    Tilt: Facing * (7 * breath - 6 * inhale - 3 * exhaleRecovery));
            case Act.Knock:
                var peck = ScreenPeck(t, KnockClicks);
                float inspect = Bump(t, 1.13, 0.53);
                return peck with { Lean = peck.Lean + Facing * 14 * inspect, Compression = peck.Compression - 0.05f * inspect };
            case Act.Wave:
                float lift = Bump(t, 0.54, 0.49);
                float swing = (float)Math.Sin((t - 0.22) * Math.Tau / 0.33) * lift;
                return new(new Pose(3, Cell(WaveFrames, t, 0.16)), Lean: -13 * lift + 6 * swing,
                    Tilt: -7 * lift + 3 * swing, Compression: -0.055f * lift + 0.035f * swing);
            case Act.Jump:
                double air = Math.Clamp((t - 0.19) / (JumpContact - 0.19), 0, 1);
                float anticipation = Bump(t, 0.115, 0.105);
                float cushion = Bump(t, 0.80, 0.09);
                float extension = Bump(t, 0.245, 0.10);
                int jumpPose = t < 0.19 || air >= 0.94 ? 0 : air < 0.28 ? 1 : air < 0.69 ? 2 : 3;
                return new(new Pose(jumpPose == 0 ? 0 : 4, jumpPose), Y: JumpRise[jumpPose] - (int)(40 * Math.Sin(Math.PI * air)),
                    Compression: 0.145f * anticipation + 0.15f * cushion - 0.08f * extension,
                    Lean: -7 * anticipation + 6 * extension + 8 * cushion,
                    Shadow: 1 - 0.78f * (float)Math.Sin(Math.PI * air));
            case Act.Scarf:
                float tug = Bump(t, 0.49, 0.25), lastTug = Bump(t, 0.94, 0.28);
                return new(new Pose(7, Cell(ScarfFrames, t, 0.19)), Lean: 15 * tug - 14 * lastTug,
                    Tilt: 4 * (tug - lastTug), Compression: 0.09f * (tug + lastTug));
            case Act.Doze:
                float drift = (float)Smooth(t / DozeEntry);
                if (t < DozeEntry) return new(new Pose(5, (int)(t / (DozeEntry / 3))),
                    Lean: -8 * drift, Compression: 0.07f * drift);
                if (!Automatic && t >= NapDuration - WakeDuration)
                    return WakingFrame(t - (NapDuration - WakeDuration));
                float resting = (float)Math.Sin((t - DozeEntry) * Math.Tau / 2.45);
                return new(new Pose(5, 3 + (int)((t - DozeEntry) / 0.82) % 2),
                    Lean: -8 + 3 * resting, Compression: 0.071f + 0.022f * resting);
            case Act.Wake:
                return WakingFrame(t);
            case Act.Dance:
                double momentum = Math.Clamp(Math.Min(t * 5, (Duration - t) * 5), 0, 1);
                var sway = Math.Sin(t * Math.PI * 2.3);
                var step = Math.Cos(t * Math.PI * 2.3);
                var dance = SpriteSheet.Step(step > 0 ? 1 : -1, (int)(t * 12) % 8);
                return dance with { X = (int)(sway * 18 * momentum), Y = dance.Y - (int)(Math.Abs(sway) * 7 * momentum),
                    Lean = (float)(18 * step * momentum), Tilt = (float)(9 * step * momentum),
                    Compression = (float)(0.075 * Math.Abs(sway) * momentum) };
            case Act.Curious:
                float interest = Bump(t, 0.74, 0.72), settle = Bump(t, 1.33, 0.33);
                return new(new Pose(8, Cell(CuriousFrames, t, 0.24)), Lean: Facing * (15 * interest - 8 * settle),
                    Tilt: Facing * 8 * interest, Compression: 0.085f * interest - 0.04f * settle);
            case Act.Landing:
                float absorb = Bump(t, 0.085, 0.085), recover = Bump(t, 0.24, 0.13);
                return new(new Pose(0, 0), Compression: 0.14f * absorb - 0.038f * recover, Lean: 7 * absorb - 4 * recover);
            case Act.Ruffle:
                float flutter = Bump(t, 0.57, 0.42), coil = Bump(t, 0.25, 0.22);
                float shake = (float)Math.Sin(t * Math.Tau * 6) * flutter;
                return new(Profile, Facing: Facing, WingSpread: 0.55f * flutter, Wingbeat: shake,
                    Lean: 18 * shake, Tilt: 8 * shake,
                    Compression: 0.09f * coil - 0.05f * flutter);
            case Act.Sneeze:
                float charge = Bump(t, 0.48, 0.33), sneeze = Bump(t, SneezeContact, 0.13);
                float returnBack = Bump(t, 0.84, 0.14);
                return new(sneeze > 0.08 ? Profile : new Pose(8, t < 0.25 ? 1 : t < 0.60 ? 2 : 5), Facing: Facing,
                    Beak: sneeze, Lean: Facing * (34 * sneeze - 21 * charge - 11 * returnBack),
                    Tilt: Facing * (10 * sneeze - 5 * charge), Compression: 0.15f * sneeze - 0.09f * charge);
            case Act.Firefly:
                var target = Firefly(t);
                var look = Math.Atan2(target.X - 97, 77 - target.Y);
                float tracking = (float)(Smooth(t / 0.28) * Smooth((2.8 - t) / 0.33));
                float reach = Bump(t, 2.27, 0.24);
                var gaze = t > 2.24 ? new Pose(8, t < 2.53 ? 4 : 5) :
                    SpriteSheet.Look(((int)Math.Round(look * 8 / Math.PI) + 16) % 16);
                return new(gaze, Lean: (target.X - 96) * (0.18f * tracking + 0.21f * reach),
                    Tilt: (target.X - 96) * 0.071f * tracking, Compression: -0.065f * tracking + 0.14f * reach);
            case Act.Worm:
                return WormFrame(t);
            case Act.WingGlow:
                return GlowFrame(t);
            case Act.Pet:
                float nuzzle = Bump(t, 0.32, 0.32) + 0.6f * Bump(t, 0.82, 0.40);
                float delight = (float)(Smooth(t / 0.2) * Smooth((1.36 - t) / 0.36));
                var smile = t < 0.12 ? new Pose(0, 1) : t < 1.14 ? new Pose(8, 5)
                    : t < 1.25 ? new Pose(0, 4) : new Pose(0, 0);
                return new(smile, Lean: Facing * (8 * delight + 9 * nuzzle),
                    Tilt: Facing * (3 * delight - 3 * nuzzle), Compression: 0.115f * nuzzle - 0.035f * delight);
            default:
                return new(new Pose(0, 0));
        }
    }

    private static PetFrame WakingFrame(double t)
    {
        float relax = (float)(1 - Smooth(t / 0.26));
        float stretch = Bump(t, 0.32, 0.19);
        return new(new Pose(5, 5 + Math.Min((int)(t / (WakeDuration / 3)), 2)),
            Lean: -8 * relax + 9 * stretch, Compression: 0.07f * relax - 0.07f * stretch);
    }

    public static PointF BeakOrigin(int facing) => facing > 0 ? new(145, 78) : new(42, 81);

    public static PointF Mouth(PetFrame frame) => SpriteSheet.BodyPoint(frame, BeakOrigin(frame.Facing));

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
            case Act.Knock:
                if (t >= KnockClicks[0]) DrawCrack(g, t - KnockClicks[0]);
                break;
            case Act.Jump:
                DrawSparks(g, SpriteSheet.Feet, t - JumpContact, 0.25, 10, 50);
                break;
            case Act.Landing:
                DrawSparks(g, SpriteSheet.Feet, t, 0.46, 12, 58);
                break;
            case Act.Doze:
                DrawSleep(g, t);
                break;
            case Act.Dance:
                var dance = Frame(t);
                for (int i = 0; i < 4; i++)
                {
                    var age = (t + i * 0.28) % 0.85;
                    float fade = (float)Math.Min(Smooth(t / 0.25), Smooth((Duration - t) / 0.32));
                    DrawSparks(g, new PointF(95 + dance.X + (i % 2 == 0 ? 43 : -43), 123 + dance.Y + i * 13),
                        age, 0.61, 3, 44, fade);
                }
                break;
            case Act.Curious:
                DrawCurious(g, t, Frame(t));
                break;
            case Act.Ruffle:
                DrawFeathers(g, t - 0.32);
                break;
            case Act.Sneeze:
                DrawSneeze(g, t - SneezeContact);
                break;
            case Act.Firefly:
                DrawFirefly(g, t);
                break;
            case Act.Worm:
                DrawWormScene(g, t);
                break;
            case Act.WingGlow:
                DrawWingGlow(g, t);
                break;
            case Act.Pet:
                DrawHearts(g, t);
                break;
        }
    }

    private void DrawSneeze(Graphics graphics, double t)
    {
        var beak = Mouth(Frame(SneezeContact));
        for (int i = 0; i < 7; i++)
        {
            double age = (t - i * 0.021) / 0.53;
            if (age < 0 || age >= 1) continue;
            float distance = (float)((1 - Math.Pow(1 - age, 2)) * (30 + Noise(i, 3) * 42));
            float x = beak.X + Facing * distance;
            float y = beak.Y + (float)((Noise(i, 4) - 0.53) * 36 * age - 12 * age * age);
            float radius = (float)(4 + age * 10);
            int alpha = (int)(145 * Math.Min(age * 8, 1 - age));
            FlameEffect.Glow(graphics, x, y, radius, radius * 0.78f, Color.FromArgb(alpha, 238, 224, 206));
        }
    }

    private PointF Firefly(double time)
    {
        double progress = Math.Clamp(time / 2.65, 0, 1);
        double orbit = progress * Math.Tau * 0.62 - 0.39;
        return new PointF(96 + Facing * (float)(Math.Cos(orbit) * 88 + 19),
            61 - (float)(Math.Sin(orbit) * 48 + Math.Sin(time * 10) * 6) - (float)(progress * progress * 24));
    }

    private void DrawFirefly(Graphics g, double t)
    {
        for (int i = 8; i >= 0; i--)
        {
            var sample = t - i * 0.038;
            if (sample < 0) continue;
            var point = Firefly(sample);
            var fade = Math.Clamp(Math.Min(sample * 6, (2.8 - t) * 3), 0, 1);
            var twinkle = 0.78 + 0.22 * Math.Sin(sample * 24);
            var alpha = (int)(fade * twinkle * (i == 0 ? 255 : 125 - i * 12));
            if (i == 0) FlameEffect.Glow(g, point.X, point.Y, 19, 16, Color.FromArgb(alpha * 2 / 3, 241, 255, 119));
            using var brush = new SolidBrush(Color.FromArgb(alpha, 255, 251, i == 0 ? 203 : 123));
            Star(g, brush, point.X, point.Y, i == 0 ? 5.7f : 2.4f, i == 0 ? 2.6f : 1.1f);
        }
    }

    private void DrawFeathers(Graphics g, double age)
    {
        for (int i = 0; i < 5; i++)
        {
            var t = (float)((age - i * 0.07) / 0.79);
            if (t is < 0 or >= 1) continue;
            int side = i % 2 == 0 ? -1 : 1;
            var origin = SpriteSheet.BodyPoint(Frame(0.32 + i * 0.07), new(96 + side * 43, 124 - i * 9));
            float x = origin.X + side * 37 * t + 6 * (float)Math.Sin(7 * t + i);
            float y = origin.Y - 34 * t + 38 * t * t;
            int alpha = (int)(230 * Math.Min(t * 10, 1 - t));
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(side * (t * 180 + i * 13));
            using var ink = new SolidBrush(Color.FromArgb(alpha, 231, 74, 34));
            using var vein = new Pen(Color.FromArgb(alpha, 255, 182, 91), 0.8f);
            using var feather = new GraphicsPath();
            feather.AddBezier(0, 7, -7, 0, -4, -7, 3, -9);
            feather.AddBezier(3, -9, 7, -5, 6, 2, 0, 7);
            g.FillPath(ink, feather);
            g.DrawLine(vein, -1, 8, 2, -6);
            g.Restore(state);
        }
    }

    private void DrawCrack(Graphics g, double age)
    {
        var alpha = (int)(255 * Math.Clamp((1.44 - age) / 0.52, 0, 1));
        if (alpha <= 0) return;
        var tip = Mouth(Frame(KnockClicks[0]));
        var state = g.Save();
        g.TranslateTransform(tip.X + 2 * Facing, tip.Y + 1);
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

    private void DrawSleep(Graphics g, double t)
    {
        using var font = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
        var spot = SpriteSheet.BodyPoint(Frame(t), new(132, 44));
        for (int i = 0; i < 3; i++)
        {
            var age = (t - 0.86 - i * 0.4) % 1.55;
            if (age <= 0 || !Automatic && t >= NapDuration - WakeDuration) continue;
            var alpha = (int)(217 * Math.Clamp(Math.Min(age * 5, (1.55 - age) * 1.4), 0, 1));
            using var ink = new SolidBrush(Color.FromArgb(alpha, 213, 227, 255));
            using var shadow = new SolidBrush(Color.FromArgb(alpha * 2 / 3, 56, 49, 90));
            float x = spot.X + (float)(13 * age) + i * 4, y = spot.Y - (float)(23 * age);
            g.DrawString("z", font, shadow, x + 1, y + 1);
            g.DrawString("z", font, ink, x, y);
        }
    }

    private static void DrawCurious(Graphics g, double t, PetFrame frame)
    {
        if (t < 0.25) return;
        var alpha = (int)(238 * Math.Clamp(Math.Min((t - 0.25) * 8, (1.7 - t) * 4), 0, 1));
        var spot = SpriteSheet.BodyPoint(frame, new(153, 43));
        var state = g.Save();
        g.TranslateTransform(spot.X - 153, spot.Y - 43);
        using var pen = new Pen(Color.FromArgb(alpha, 255, 219, 139), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var ink = new SolidBrush(pen.Color);
        g.DrawBezier(pen, 146, 34, 147, 23, 164, 24, 161, 33);
        g.DrawBezier(pen, 161, 33, 161, 37, 153, 38, 153, 43);
        g.FillEllipse(ink, 151.3f, 47, 3.4f, 3.4f);
        g.Restore(state);
    }

    private static void DrawSparks(Graphics g, PointF center, double age, double duration, int count, float speed, float strength = 1)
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
            using var ink = new SolidBrush(Color.FromArgb((int)(230 * strength * (1 - step)), 255,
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

    private static float Bump(double t, double center, double halfWidth) => (float)Smooth(Pulse(t, center, halfWidth));

    private static int Cell(int[] cells, double t, double step) =>
        cells[Math.Clamp((int)(t / step), 0, cells.Length - 1)];

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
