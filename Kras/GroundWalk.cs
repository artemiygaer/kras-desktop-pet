using System.Drawing.Drawing2D;

namespace Kras;

internal sealed record GroundWalk(Point Origin, Point Destination, double Started, double TravelTime, double Scale, bool Forage)
{
    private static readonly double[] Contacts = [0.96, 1.55];
    private int Facing => Destination.X > Origin.X ? 1 : -1;
    public double Duration => TravelTime + (Forage ? 2.48 : 0.20);

    public static GroundWalk? TryCreate(Point origin, Rectangle area, Size footprint, double now, bool forage)
    {
        double scale = footprint.Width / (double)SpriteSheet.Width;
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
        double travel = Math.Clamp(distance / (64 * scale) + 0.18, 0.85, 3.30);
        return new GroundWalk(origin, new Point(target, origin.Y), now, travel, scale, forage);
    }

    public Point Position(double t) =>
        new(Origin.X + (int)Math.Round((Destination.X - Origin.X) * TravelProgress(t)), Origin.Y);

    private double TravelProgress(double t)
    {
        const double ramp = 0.15;
        double phase = Math.Clamp(t / TravelTime, 0, 1);
        double progress = phase < ramp ? phase * phase / (2 * ramp) : phase - ramp / 2;
        if (phase > 1 - ramp) progress = 1 - ramp - Math.Pow(1 - phase, 2) / (2 * ramp);
        return progress / (1 - ramp);
    }

    public PetFrame Frame(double t)
    {
        if (t < TravelTime)
        {
            // Advance the feet with the distance covered, and transfer weight onto the next foot at each contact.
            double strides = Math.Max(1, Math.Round(Math.Abs(Destination.X - Origin.X) / (70 * Scale)));
            double phase = TravelProgress(t) * strides;
            var gait = SpriteSheet.Step(Facing, (int)(phase * 8) % 8);
            float weight = (float)(Smooth(t / 0.24) * Smooth((TravelTime - t) / 0.26));
            float transfer = (float)Math.Sin(phase * Math.Tau);
            float contact = (float)Math.Pow(Math.Cos(phase * Math.Tau), 2);
            return gait with { Y = (int)Math.Round(weight * (gait.Y - 4 * (1 - contact))),
                Lean = Facing * weight * (14 + 10 * transfer), Tilt = Facing * weight * (5 + 6 * transfer),
                Compression = weight * (0.095f * contact - 0.035f) };
        }

        double search = t - TravelTime;
        var profile = SpriteSheet.FlightPose(Facing);
        float braking = (float)Math.Sin(Math.PI * Math.Clamp(search / 0.24, 0, 1));
        if (!Forage || search < 0.13) return new(profile, Facing: Facing, Lean: Facing * 11 * braking,
            Compression: 0.08f * braking);
        if (search < 0.69)
        {
            float spot = (float)(Smooth((search - 0.13) / 0.28) * Smooth((0.76 - search) / 0.17));
            return new(SpriteSheet.Look(Facing > 0 ? (search < 0.36 ? 5 : 6) : (search < 0.36 ? 11 : 10)),
                Facing: Facing, Lean: Facing * (16 * spot + 7 * braking), Compression: 0.13f * spot + 0.04f * braking);
        }

        for (int i = 0; i < Contacts.Length; i++)
        {
            float bow = (float)(Smooth((search - Contacts[i] + 0.27) / 0.27) * Smooth((Contacts[i] + 0.29 - search) / 0.29));
            if (bow > 0) return FeedingFrame(i, bow);
        }
        float swallow = (float)(Smooth((search - 1.84) / 0.13) * Smooth((2.26 - search) / 0.23));
        return search > 1.82 ? new(new Pose(8, search < 2.04 ? 4 : 5), Lean: -Facing * 11 * swallow,
            Compression: -0.07f * swallow) : new(profile);
    }

    public void DrawEffect(Graphics g, double t, Point position, double renderScale)
    {
        double search = t - TravelTime;
        if (!Forage || search < -0.65) return;
        float offset = (float)((Destination.X - position.X) / renderScale);
        for (int i = 0; i < Contacts.Length; i++)
        {
            var grain = Performance.Mouth(FeedingFrame(i, 1));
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

    private PetFrame FeedingFrame(int index, float bow) => new(SpriteSheet.FlightPose(Facing), Facing: Facing,
        Tilt: Facing * (index == 0 ? 62 : 68) * bow, Compression: 0.25f * bow,
        FeetPivot: true, Lean: Facing * (index == 0 ? 18 : 28) * bow);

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
