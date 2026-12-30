using System.Drawing.Drawing2D;

namespace Kras;

internal enum Act
{
    Beak, Flame, Knock, Wave, Jump, Scarf, Doze, Wake, Dance, Curious, Landing,
    Ruffle, Sneeze, Firefly, Worm, WingGlow, Pet, Stretch, Bubbles, Snowflake
}
internal readonly record struct PetFrame(Pose Pose, int X = 0, int Y = 0, int Facing = 1, float Beak = 0,
    float Tilt = 0, float Compression = 0, float Lean = 0, SidePose? Side = null, FrontPose? Front = null,
    float Shadow = 1, float Blink = 0);

internal sealed partial class Performance(Act act, double started, int facing, bool automatic)
{
    public Act Act { get; } = act;
    public double Started { get; } = started;
    public int Facing { get; } = facing;
    public bool Automatic { get; } = automatic;
    public float ReleaseSwing { get; init; }
    public static bool StartsInProfile(Act act) =>
        act is Act.Beak or Act.Knock or Act.Flame or Act.Worm or Act.Sneeze or Act.Bubbles;
    public bool IsSleeping(double t) => Act == Act.Doze && t >= DozeEntry && t < Duration - WakeDuration;
    public bool HasOverlay(double t) => Act switch
    {
        Act.Wave or Act.Wake or Act.Stretch => false,
        Act.Doze => t >= DozeEntry && (Automatic || t < NapDuration - WakeDuration),
        Act.Beak => t >= BeakClicks[0] && t < BeakClicks[^1] + 0.16,
        Act.Knock => t >= KnockClicks[0] && t < KnockClicks[0] + 1.44,
        Act.Scarf => t is >= 1.50 and < 2.02,
        Act.Jump => t >= JumpContact && t < JumpContact + 0.25,
        Act.Landing => t >= DropContact && t < DropContact + 0.4,
        Act.Curious => t is >= 0.25 and < 1.87,
        Act.Flame => t >= 0.28,
        Act.Worm => t >= WormTaps[0],
        _ => true
    };

    // Logical bounds relative to the sprite. Avoid uploading a full effects surface for small gestures.
    public Rectangle? OverlayBounds => Act switch
    {
        Act.Doze => new(108, -32, 112, 132),
        Act.Jump or Act.Landing or Act.Dance => new(14, 156, 164, 94),
        Act.Scarf => new(72, 96, 76, 80),
        Act.Beak or Act.Curious => new(-32, -40, 256, 200),
        _ => null
    };
    private const double DozeEntry = 1.05, WakeDuration = 0.88, NapDuration = 5.85;
    private const double Takeoff = 0.24, JumpContact = 0.80, SneezeContact = 0.78, DropContact = 0.10;
    private const double DanceBeat = 0.39;
    private static readonly Pose Rest = new(0, 0), Smile = new(8, 5);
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
        Act.Beak => 0.86, Act.Flame => 1.95, Act.Knock => 2.08, Act.Wave => 1.62,
        Act.Jump => 1.24, Act.Scarf => 2.15, Act.Doze => Automatic ? double.PositiveInfinity : NapDuration,
        Act.Wake => WakeDuration, Act.Dance => DanceBeat * 8, Act.Curious => 2.1, Act.Landing => 0.57,
        Act.Ruffle => 1.65, Act.Sneeze => 1.86, Act.Firefly => 3.65, Act.Worm => 4.65,
        Act.WingGlow => 3.28, Act.Pet => 1.65, Act.Stretch => 2.48, Act.Bubbles => 3.9,
        Act.Snowflake => 4.1, _ => throw new ArgumentOutOfRangeException(nameof(Act))
    };

    private Pose Profile => SpriteSheet.FlightPose(Facing);

    public PetFrame Frame(double t)
    {
        switch (Act)
        {
            case Act.Beak:
                float click = 0, follow = 0, prep = 0;
                foreach (double cue in BeakClicks)
                {
                    click += Window(t, cue - 0.16, cue, 0.09, 0.06);
                    prep += Bump(t, cue - 0.11, 0.10);
                    follow += Bump(t, cue, 0.105);
                }
                return ProfileFrame(8 * follow - 4 * prep, 0.035f * follow, 6 * follow - 5 * prep, click);
            case Act.Flame:
                float inhale = Bump(t, 0.21, 0.21);
                float breath = Window(t, 0.24, 1.07, 0.13, 0.2);
                float recoil = Bump(t, 0.39, 0.16), recovery = Bump(t, 1.23, 0.31);
                return ProfileFrame(16 * breath - 10 * inhale - 6 * recoil - 6 * recovery,
                    0.075f * breath - 0.052f * inhale + 0.04f * recovery,
                    4 * breath - 7 * inhale - 4 * recovery, breath,
                    24 * breath + 12 * recoil, Bump(t, 1.37, 0.12));
            case Act.Knock:
                var peck = ScreenPeck(t, KnockClicks);
                float inspect = Bump(t, 1.25, 0.57);
                return peck with { Lean = peck.Lean + Facing * 12 * inspect,
                    Compression = peck.Compression - 0.04f * inspect, Blink = Bump(t, 0.65, 0.11) };
            case Act.Wave:
                float lift = Window(t, 0.09, 1.45, 0.35, 0.38);
                float wave = lift * (119 + 21 * (float)Math.Sin((t - 0.34) * Math.Tau / 0.39));
                return new(t is > 0.50 and < 1.03 ? Smile : Rest, Lean: -Facing * 9 * lift,
                    Compression: 0.053f * Bump(t, 0.13, 0.12) - 0.028f * lift,
                    Front: new(Facing < 0 ? wave : 9 * lift, Facing > 0 ? wave : 9 * lift,
                        -Facing * (5 * lift + 2 * Bump(t, 0.70, 0.21))));
            case Act.Jump:
                double air = Math.Clamp((t - Takeoff) / (JumpContact - Takeoff), 0, 1);
                float height = (float)(4 * air * (1 - air));
                float crouch = Bump(t, 0.13, 0.12), push = Bump(t, 0.26, 0.095);
                float land = Bump(t, JumpContact + 0.085, 0.12), spring = Bump(t, 1.035, 0.13);
                float wings = 17 * crouch + 92 * Bump(t, 0.36, 0.25) + 52 * Bump(t, 0.74, 0.23);
                return new(air is > 0.28 and < 0.69 ? Smile : Rest, Y: -(int)Math.Round(42 * height),
                    Compression: 0.13f * crouch - 0.054f * push + 0.14f * land - 0.025f * spring,
                    Front: new(wings, wings, Nod: 4 * land - 2 * push), Shadow: 1 - 0.8f * height);
            case Act.Scarf:
                float tug = Bump(t, 0.68, 0.28), straighten = Bump(t, 1.17, 0.32);
                int scarf = t switch { < 0.22 => 0, < 0.47 => 1, < 0.82 => 2, < 0.99 => 3,
                    < 1.31 => 2, < 1.56 => 3, < 1.83 => 4, _ => 5 };
                return new(new Pose(7, scarf), Lean: 10 * tug - 9 * straighten,
                    Compression: 0.064f * (tug + straighten) - 0.035f * Bump(t, 1.72, 0.21));
            case Act.Doze:
                float drift = (float)Smooth(t / DozeEntry);
                if (t < DozeEntry)
                    return new(new Pose(5, t < 0.26 ? 0 : t < 0.67 ? 1 : 2),
                        Lean: -7 * drift, Compression: 0.07f * drift - 0.025f * Bump(t, 0.38, 0.2));
                if (!Automatic && t >= NapDuration - WakeDuration)
                    return WakingFrame(t - (NapDuration - WakeDuration));
                // Subpixel changes smaller than one breathing step reuse the previous window.
                float breathing = (float)(Math.Round(6 * Math.Sin((t - DozeEntry) * Math.Tau / 2.65)) / 6);
                return new(new Pose(5, breathing < -0.5 ? 4 : 3),
                    Lean: -7 + 2 * breathing, Compression: 0.07f + 0.018f * breathing);
            case Act.Wake:
                return WakingFrame(t);
            case Act.Dance:
                return DanceFrame(t);
            case Act.Curious:
                float curious = Bump(t, 0.56, 0.48), second = Bump(t, 1.32, 0.54);
                float tilt = Facing * (16 * curious - 12 * second);
                return new(t is > 0.88 and < 1.02 ? new Pose(0, 2) : Rest,
                    Lean: Facing * (11 * curious - 6 * second), Compression: 0.06f * curious - 0.043f * second,
                    Front: new(6 * second, 6 * curious, tilt, Nod: 3 * curious));
            case Act.Landing:
                return LandingFrame(t, ReleaseSwing);
            case Act.Ruffle:
                float flutter = Window(t, 0.18, 1.18, 0.25, 0.49), coil = Bump(t, 0.23, 0.2);
                float shake = (float)Math.Sin(t * Math.Tau * 5.4) * flutter;
                float rustle = 34 * flutter + 16 * shake;
                return new(t is > 0.38 and < 0.87 ? new Pose(0, 3) : Rest, Lean: 7 * shake,
                    Front: new(rustle + 8 * shake, rustle - 9 * shake, -8 * shake, Nod: 3 * coil),
                    Compression: 0.075f * coil - 0.027f * flutter + 0.016f * shake);
            case Act.Sneeze:
                float charge = Bump(t, 0.59, 0.28) + 0.45f * Bump(t, 0.21, 0.18);
                float sneeze = Bump(t, SneezeContact, 0.13), back = Bump(t, 0.976, 0.17);
                return ProfileFrame(24 * sneeze - 14 * charge - 7 * back,
                    0.124f * sneeze - 0.055f * charge, 15 * sneeze - 10 * charge - 5 * back,
                    sneeze, 35 * sneeze + 15 * back, Window(t, 0.51, 1.08, 0.18, 0.15) + Bump(t, 1.32, 0.1));
            case Act.Firefly:
            case Act.Snowflake:
                return VisitorFrame(t);
            case Act.Bubbles:
                return BubbleFrame(t);
            case Act.Worm:
                return WormFrame(t);
            case Act.WingGlow:
                return GlowFrame(t);
            case Act.Pet:
                float nuzzle = Bump(t, 0.32, 0.32) + 0.6f * Bump(t, 0.82, 0.40);
                float delight = Window(t, 0, 1.36, 0.2, 0.36);
                var smile = t < 0.06 ? Rest : t < 0.15 ? new Pose(0, 1) : t < 1.14 ? Smile
                    : t < 1.25 ? new Pose(0, 4) : Rest;
                return new(smile, Lean: Facing * (7 * delight + 6 * nuzzle),
                    Front: new(9 * delight, 9 * delight, Facing * (9 * delight - 6 * nuzzle), Nod: 4 * nuzzle),
                    Compression: 0.09f * nuzzle - 0.026f * delight);
            case Act.Stretch:
                float stretch = Window(t, 0.24, 2.06, 0.68, 0.61);
                float left = Window(t, 0.19, 1.94, 0.74, 0.59);
                float right = Window(t, 0.40, 2.18, 0.60, 0.72);
                float lean = 11 * (Bump(t, 0.86, 0.42) - Bump(t, 1.43, 0.49));
                return new(t is > 0.46 and < 1.76 ? Smile : Rest,
                    Lean: lean, Compression: 0.073f * Bump(t, 0.23, 0.21) - 0.083f * stretch
                        + 0.04f * Bump(t, 2.03, 0.23),
                    Front: new(144 * left, 144 * right, -0.8f * lean, Nod: -4 * stretch));
            default:
                throw new ArgumentOutOfRangeException(nameof(Act));
        }
    }

    private PetFrame ProfileFrame(float lean, float compression, float angle, float beak = 0,
        float wings = 0, float blink = 0) =>
        new(Profile, Facing: Facing, Beak: beak, Lean: Facing * lean, Compression: compression,
            Front: new(wings, wings, Facing * angle, Facing * lean * 0.24f), Blink: blink);

    public static PetFrame LandingFrame(double t, float swing)
    {
        float falling = 1 - (float)Math.Pow(Math.Clamp(t / DropContact, 0, 1), 2);
        float fold = 43 * (float)(1 - Smooth(t / 0.41));
        float absorb = Bump(t, 0.18, 0.08), rebound = Bump(t, 0.35, 0.15);
        return new(Rest, Y: -(int)Math.Round(11 * falling), Tilt: 11 * swing * falling,
            Lean: swing * (8 * absorb - 4 * rebound), Compression: 0.13f * absorb - 0.032f * rebound,
            Front: new(fold, fold, -6 * swing * falling, Nod: 4 * absorb - 2 * rebound), Shadow: 1 - falling);
    }

    public static Performance WakeFrom(Performance nap, double now)
    {
        // If interrupted mid-nod, skip the closed-eye part of the wake-up.
        double sleepTime = now - nap.Started;
        double skip = sleepTime < 0.26 ? 0.39 : sleepTime < 0.67 ? 0.18 : 0;
        return new Performance(Act.Wake, now - skip, nap.Facing, automatic: true);
    }

    private static PetFrame WakingFrame(double t)
    {
        float relax = (float)(1 - Smooth(t / 0.43));
        float stretch = Bump(t, 0.55, 0.32);
        if (t < 0.39)
            return new(new Pose(5, t < 0.18 ? 5 : 6), Lean: -7 * relax, Compression: 0.07f * relax);
        float wings = 23 * Bump(t, 0.62, 0.23);
        return new(Rest, Lean: 5 * stretch, Compression: -0.045f * stretch, Front: new(wings, wings));
    }

    private PetFrame DanceFrame(double t)
    {
        // Six alternating kicks, a two-foot hop and a bow. Only the free foot leaves the floor.
        double beat = t / DanceBeat;
        float rhythm = Window(beat, 0, 6, 0.4, 0.55);
        float pulse = (float)Math.Sin(beat * Math.PI) * rhythm;
        float sway = (float)Math.Sin((beat + 0.13) * Math.PI) * rhythm;
        float kick = pulse * Math.Abs(pulse);
        float finish = Bump(beat, 6.5, 0.49), bow = Bump(beat, 7.26, 0.63);
        float wings = 60 * rhythm + 112 * finish;
        return new(beat is > 2.2 and < 3.7 or > 6 and < 7.75 ? Smile : Rest,
            Y: -(int)Math.Round(17 * finish), Shadow: 1 - 0.48f * finish,
            Lean: -16 * sway, Compression: 0.08f * bow + rhythm * (0.046f - 0.077f * Math.Abs(kick)),
            Front: new(wings - 38 * pulse, wings + 38 * pulse, -10 * sway, Nod: 5 * bow, Kick: kick));
    }

    public static PointF BeakOrigin(int facing) => facing > 0 ? new(145, 78) : new(41, 88);

    public static PointF Mouth(PetFrame frame) => FrontSprite.HeadPoint(frame, BeakOrigin(frame.Facing));

    public static void DrawBeak(Graphics graphics, int facing, float open)
    {
        if (open <= 0.04) return;
        var origin = BeakOrigin(facing);
        var state = graphics.Save();
        graphics.TranslateTransform(origin.X, origin.Y);
        graphics.ScaleTransform(facing, 1);
        float gap = 1 + open * 6;
        using var mouth = new LinearGradientBrush(new PointF(0, 0), new PointF(0, gap + 1),
            Color.FromArgb(68, 13, 9), Color.FromArgb(182, 59, 29));
        using var bill = new LinearGradientBrush(new PointF(0, gap - 1), new PointF(0, gap + 5),
            Color.FromArgb(255, 213, 135), Color.FromArgb(152, 64, 30));
        using var inside = new GraphicsPath();
        inside.AddBezier(-17, 1, -11, 0, -6, 1, -2, 0);
        inside.AddBezier(-2, 0, -3, gap + 4, -11, gap + 3, -17, 1);
        graphics.FillPath(mouth, inside);
        using var jaw = new GraphicsPath();
        jaw.AddBezier(-17, 1, -12, gap - 1, -7, gap + 1, -1, gap);
        jaw.AddBezier(-1, gap, -6, gap + 5, -13, gap + 5, -17, 1);
        graphics.FillPath(bill, jaw);
        using var glint = new Pen(Color.FromArgb(217, 255, 224, 159), 0.9f);
        graphics.DrawBezier(glint, -11, gap, -8, gap + 1, -5, gap + 1, -2, gap);
        graphics.Restore(state);
    }

    public void DrawEffect(Graphics g, double t, FlameEffect flame)
    {
        switch (Act)
        {
            case Act.Flame:
                flame.Draw(g, t, this);
                break;
            case Act.Beak:
                foreach (double click in BeakClicks)
                    DrawClick(g, click, t - click);
                break;
            case Act.Scarf:
                float shine = Bump(t, 1.76, 0.26);
                if (shine <= 0.01f) break;
                var badge = SpriteSheet.BodyPoint(Frame(t), new PointF(107, 136));
                FlameEffect.Glow(g, badge.X, badge.Y, 17, 15, Color.FromArgb((int)(158 * shine), 255, 164, 47));
                using (var gold = new SolidBrush(Color.FromArgb((int)(244 * shine), 255, 244, 179)))
                    Star(g, gold, badge.X, badge.Y, 9.5f * shine, 2.2f * shine);
                break;
            case Act.Knock:
                if (t >= KnockClicks[0]) DrawCrack(g, t - KnockClicks[0]);
                break;
            case Act.Jump:
                DrawSparks(g, SpriteSheet.Feet, t - JumpContact, 0.25, 10, 50);
                break;
            case Act.Landing:
                DrawSparks(g, SpriteSheet.Feet, t - DropContact, 0.4, 12, 58);
                break;
            case Act.Doze:
                DrawSleep(g, t);
                break;
            case Act.Dance:
                for (int i = 1; i <= 6; i++)
                    DrawSparks(g, new(i % 2 == 0 ? 77 : 115, 199), t - i * DanceBeat, 0.26, 5, 37);
                DrawSparks(g, SpriteSheet.Feet, t - DanceBeat * 7, 0.36, 14, 69);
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
            case Act.Snowflake:
                DrawSnowflake(g, t);
                break;
            case Act.Bubbles:
                DrawBubbles(g, t);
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

    private void DrawClick(Graphics g, double cue, double age)
    {
        if (age < 0 || age > 0.16) return;
        var tip = Mouth(Frame(cue));
        float progress = (float)(age / 0.16);
        using var accent = new Pen(Color.FromArgb((int)(225 * (1 - progress)), 255, 210, 115), 1.8f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = -1; i <= 1; i++)
        {
            float x = Facing * MathF.Cos(i * 0.65f), y = MathF.Sin(i * 0.65f);
            float start = 6 + 13 * progress, end = start + (1 - progress) * (i == 0 ? 9 : 6);
            g.DrawLine(accent, tip.X + x * start, tip.Y + y * start, tip.X + x * end, tip.Y + y * end);
        }
    }

    private void DrawSneeze(Graphics graphics, double t)
    {
        var beak = Mouth(Frame(SneezeContact));
        for (int i = 0; i < 12; i++)
        {
            double age = (t - i * 0.021) / 0.53;
            if (age < 0 || age >= 1) continue;
            float distance = (float)((1 - Math.Pow(1 - age, 2)) * (30 + Noise(i, 3) * 42));
            float x = beak.X + Facing * distance;
            float y = beak.Y + (float)((Noise(i, 4) - 0.42) * 55 * age + 10 * age * age);
            float radius = (float)(4 + age * 13);
            int alpha = (int)(180 * Math.Min(age * 8, 1 - age));
            FlameEffect.Glow(graphics, x, y, radius, radius * 0.78f, Color.FromArgb(alpha, 218, 237, 255));
            if (i % 2 == 0)
            {
                using var fleck = new SolidBrush(Color.FromArgb(alpha, 224, 245, 255));
                graphics.FillEllipse(fleck, x - 1.8f, y - 1.2f, 3.6f, 2.4f);
            }
        }
    }


    private void DrawFeathers(Graphics g, double age)
    {
        for (int i = 0; i < 5; i++)
        {
            var t = (float)((age - i * 0.07) / 0.79);
            if (t is < 0 or >= 1) continue;
            int side = i % 2 == 0 ? -1 : 1;
            var origin = FrontSprite.Tip(Frame(0.32 + i * 0.07), side);
            float x = origin.X + side * (52 * t + 9 * (float)Math.Sin(8 * t + i) * t);
            float y = origin.Y - (107 + 9 * i) * t + 149 * t * t;
            int alpha = (int)(230 * Window(t, 0, 1, 0.12, 0.45));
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
            if (i < 6 && growth < 1)
            {
                using var glint = new SolidBrush(Color.FromArgb((int)(240 * (1 - growth)), 232, 247, 255));
                Star(g, glint, segment[^1].X, segment[^1].Y, 4, 1.3f);
            }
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
        ReadOnlySpan<PointF> letter = [new(4, 7), new(9, 7), new(4, 13), new(9, 13)];
        var spot = SpriteSheet.BodyPoint(Frame(t), new(132, 44));
        for (int i = 0; i < 3; i++)
        {
            var age = (t - DozeEntry - i * 0.55) % 2.65;
            if (age <= 0 || age >= 1.95) continue;
            double fade = Automatic ? 1 : Smooth((NapDuration - WakeDuration - t) / 0.44);
            var alpha = (int)(227 * fade * Window(age, 0, 1.95, 0.32, 0.56));
            if (alpha == 0) continue;
            using var ink = new Pen(Color.FromArgb(alpha * 2 / 3, 56, 49, 90), 1.65f)
                { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            float x = spot.X + (float)(17 * age + 3 * Math.Sin(5 * age)), y = spot.Y - (float)(28 * age);
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform((float)(11 * Math.Sin(age * 4)));
            float size = (float)(0.84 + 0.33 * age);
            g.ScaleTransform(size, size);
            g.TranslateTransform(1, 1);
            g.DrawLines(ink, letter);
            g.TranslateTransform(-1, -1);
            ink.Color = Color.FromArgb(alpha, 213, 227, 255);
            g.DrawLines(ink, letter);
            g.Restore(state);
        }
    }

    private void DrawCurious(Graphics g, double t, PetFrame frame)
    {
        if (t < 0.25) return;
        float fade = Window(t, 0.25, 1.87, 0.19, 0.38);
        if (fade < 0.01f) return;
        var alpha = (int)(238 * fade);
        var spot = FrontSprite.HeadPoint(frame, new(96 + Facing * 62, 42));
        var state = g.Save();
        g.TranslateTransform(spot.X, spot.Y);
        g.RotateTransform(Facing * (float)(10 * Math.Sin(t * 6)));
        float scale = 0.7f + 0.38f * fade + 0.2f * Bump(t, 0.5, 0.19);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-153, -43);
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

    private static float Window(double t, double start, double end, double attack, double release) =>
        (float)(Smooth((t - start) / attack) * Smooth((end - t) / release));

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
