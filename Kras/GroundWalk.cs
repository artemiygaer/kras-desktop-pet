using System.Drawing.Drawing2D;

namespace Kras;

internal sealed record GroundWalk(Point Origin, Point Destination, double Started, double TravelTime, double Scale, bool Forage)
{
    private static readonly double[] Contacts = [0.96, 1.55];
    private int Facing => Destination.X > Origin.X ? 1 : -1;
    public double Duration => TravelTime + (Forage ? 2.48 : 0.32);
    private static int Steps(double distance) => Math.Max(2, (int)Math.Round(distance / 29));

    public static GroundWalk? TryCreate(Point origin, Rectangle area, Size footprint, double now, bool forage)
    {
        // Recover the configured percentage after the window size was rounded to whole pixels.
        double scale = Math.Round(footprint.Width / (double)SpriteSheet.Width, 2);
        int margin = (int)Math.Ceiling((forage ? 48 : 10) * scale);
        int left = area.Left + margin, right = area.Right - footprint.Width - margin;
        if (right <= left) return null;

        int minimum = (int)Math.Ceiling(37 * scale);
        int leftRoom = origin.X - left, rightRoom = right - origin.X;
        if (Math.Max(leftRoom, rightRoom) < minimum) return null;

        var random = Random.Shared;
        bool goRight = leftRoom < minimum || (rightRoom >= minimum && random.Next(2) == 0);
        int distance = Math.Min(goRight ? rightRoom : leftRoom, (int)Math.Round(random.Next(96, 196) * scale));
        int target = origin.X + (goRight ? distance : -distance);
        double travel = 0.33 * Steps(distance / scale) + 0.20;
        return new GroundWalk(origin, new Point(target, origin.Y), now, travel, scale, forage);
    }

    public Point Position(double t) =>
        new(Origin.X + (int)Math.Round((Destination.X - Origin.X) * TravelProgress(t)), Origin.Y);

    private double TravelProgress(double t)
    {
        const double ramp = 0.11;
        double phase = Math.Clamp(t / TravelTime, 0, 1);
        double progress = phase < ramp ? phase * phase / (2 * ramp) : phase - ramp / 2;
        if (phase > 1 - ramp) progress = 1 - ramp - Math.Pow(1 - phase, 2) / (2 * ramp);
        return progress / (1 - ramp);
    }

    public PetFrame Frame(double t)
    {
        double search = t - TravelTime;
        if (Forage && search >= 0)
            return new(SpriteSheet.FlightPose(Facing), Facing: Facing, Side: FeedingPose(search));
        double distance = Math.Abs(Destination.X - Origin.X) / Scale;
        int steps = Steps(distance);
        float stride = (float)(distance / steps);

        double progress = TravelProgress(t) * steps;
        int index = Math.Min(steps - 1, (int)progress);
        float p = (float)(progress - index);
        // Both contacts are defined in screen space. Only the free foot advances.
        float offset = Math.Abs(Position(t).X - Origin.X) / (float)Scale;
        float planted = 96 + (index + 0.5f) * stride - offset;
        float swing = (float)Smooth((p - 0.04) / 0.9);
        float lift = MathF.Sin(MathF.PI * p);
        var support = new Foot(planted, 201);
        var free = new Foot(planted + stride * (2 * swing - 1), 201 - 14 * lift,
            24 * MathF.Sin(MathF.Tau * p) * lift);
        bool near = index % 2 == 0;
        float weight = (float)(Smooth(t / 0.21) * Smooth(-search / 0.20));
        float dip = (float)Math.Sin(Math.PI * Math.Clamp(search / 0.28, 0, 1));
        float rise = 5 * lift * lift - 3 * dip;
        // The head holds its position for part of a stride, then catches up with the chest.
        float nod = MathF.Sin(MathF.Tau * p) * weight;
        var side = new SidePose(near ? free : support, near ? support : free, rise,
            Pitch: 4 * weight - 2 * nod, Reach: 3 * weight - 4.5f * nod,
            Nod: 3 * nod + 3 * dip, HeadLift: -0.62f * rise, Swing: 6 * lift - 2 * nod);
        return new(SpriteSheet.FlightPose(Facing), Facing: Facing, Side: side);
    }

    public void DrawEffect(Graphics g, double t, Point position, double renderScale)
    {
        double search = t - TravelTime;
        if (!Forage || search < -0.65) return;
        float offset = (float)((Destination.X - position.X) / renderScale);
        for (int i = 0; i < Contacts.Length; i++)
        {
            var grain = SideSprite.Beak(FeedingPose(Contacts[i]), Facing);
            float x = offset + grain.X;
            double age = search - Contacts[i];
            if (age < 0)
                DrawGrain(g, x, grain.Y, i, (int)(255 * Math.Clamp((search + 0.65) * 5, 0, 1)));
            else if (age < 0.23)
            {
                int alpha = (int)(220 * (1 - age / 0.23));
                using var crumbs = new SolidBrush(Color.FromArgb(alpha, 255, 215, 115));
                for (int fragment = 0; fragment < 4; fragment++)
                    g.FillEllipse(crumbs, x + (float)(age * (fragment * 25 - 38)),
                        grain.Y - (float)(Math.Sin(age / 0.23 * Math.PI) * (3 + fragment * 3)), 2.5f, 2);
            }
        }
    }

    private SidePose FeedingPose(double t)
    {
        float Peck(double contact) =>
            (float)(Smooth((t - contact + 0.25) / 0.25) * Smooth((contact + 0.29 - t) / 0.29));
        float first = Peck(Contacts[0]), second = Peck(Contacts[1]);
        float bow = first + second;
        float spot = (float)(Smooth(t / 0.42) * Smooth((1.84 - t) / 0.20));
        float swallow = (float)(Smooth((t - 1.84) / 0.15) * Smooth((2.36 - t) / 0.27));
        float brake = (float)Math.Sin(Math.PI * Math.Clamp(t / 0.28, 0, 1));
        float distance = (float)(Math.Abs(Destination.X - Origin.X) / Scale);
        int steps = Steps(distance);
        float stance = distance / (2 * steps) * (steps % 2 == 0 ? -1 : 1);
        return new SidePose(new Foot(96 + stance, 201), new Foot(96 - stance, 201),
            Rise: -3 * brake - 3 * spot - 6 * bow + 3 * swallow, Pitch: 9 * spot + 38 * bow,
            Reach: 6 * spot + 4 * first + 19 * second - 4 * swallow, Nod: 25 * spot + 65 * bow - 14 * swallow,
            HeadLift: -16 * bow, Swing: 18 * bow + 4 * spot);
    }

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static void DrawGrain(Graphics g, float x, float y, int index, int alpha)
    {
        if (alpha == 0) return;
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(index == 0 ? -31 : 26);
        using var shadow = new SolidBrush(Color.FromArgb(alpha * 2 / 3, 73, 35, 18));
        using var gold = new LinearGradientBrush(new PointF(-2, -6), new PointF(3, 5),
            Color.FromArgb(alpha, 255, 229, 143), Color.FromArgb(alpha, 196, 106, 34));
        g.FillEllipse(shadow, -4.1f, -5.7f, 9.2f, 13);
        g.FillEllipse(gold, -3.4f, -6.3f, 7.3f, 12.3f);
        using var vein = new Pen(Color.FromArgb(alpha * 2 / 3, 255, 247, 185), 1.05f);
        g.DrawLine(vein, -0.3f, -3.8f, -1.2f, 2.8f);
        g.Restore(state);
    }
}
