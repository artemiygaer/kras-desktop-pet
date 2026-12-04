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

    public Point Position(double t)
    {
        const double ramp = 0.15;
        double phase = Math.Clamp(t / TravelTime, 0, 1);
        double progress = phase < ramp ? phase * phase / (2 * ramp) : phase - ramp / 2;
        if (phase > 1 - ramp) progress = 1 - ramp - Math.Pow(1 - phase, 2) / (2 * ramp);
        return new Point(Origin.X + (int)Math.Round((Destination.X - Origin.X) * progress / (1 - ramp)), Origin.Y);
    }

    public PetFrame Frame(double t)
    {
        if (t < TravelTime)
        {
            int step = (int)(t / 0.145) % 8;
            return SpriteSheet.Step(Facing, step);
        }

        double search = t - TravelTime;
        var profile = SpriteSheet.FlightPose(Facing);
        if (!Forage || search < 0.13) return new(profile);
        if (search < 0.69)
            return new(SpriteSheet.Look(Facing > 0 ? (search < 0.36 ? 5 : 6) : (search < 0.36 ? 11 : 10)));

        float lean = 0;
        for (int i = 0; i < Contacts.Length; i++)
        {
            double closeness = Math.Clamp(1 - Math.Abs(search - Contacts[i]) / 0.25, 0, 1);
            lean += FeedingAngle(i) * (float)(closeness * closeness * (3 - 2 * closeness));
        }
        if (lean > 0) return new(profile, Facing: Facing, Tilt: Facing * lean, FeetPivot: true);
        return search > 1.82 ? new(new Pose(8, search < 2.04 ? 4 : 5)) : new(profile);
    }

    public void DrawEffect(Graphics g, double t, Point position, double renderScale)
    {
        double search = t - TravelTime;
        if (!Forage || search < -0.65) return;
        float offset = (float)((Destination.X - position.X) / renderScale);
        for (int i = 0; i < Contacts.Length; i++)
        {
            var grain = GrainLocation(i);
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

    private static float FeedingAngle(int index) => index == 0 ? 67 : 73;

    private PointF GrainLocation(int index)
    {
        var tip = Performance.BeakOrigin(Facing);
        var foot = SpriteSheet.FeedingPivot(Facing);
        float tilt = Facing * FeedingAngle(index);
        double angle = tilt * Math.PI / 180;
        double dx = tip.X - foot.X, dy = tip.Y - foot.Y;
        return new PointF(foot.X + (float)((dx * Math.Cos(angle) - dy * Math.Sin(angle)) * SpriteSheet.FeedingWidth(tilt)),
            foot.Y + (float)(dx * Math.Sin(angle) + dy * Math.Cos(angle)));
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
