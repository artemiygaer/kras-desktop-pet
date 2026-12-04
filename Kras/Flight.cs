namespace Kras;

internal sealed record Flight(Point Origin, Point Destination, double Started, double Duration, double Summit)
{
    private const double Takeoff = 0.32;
    private int Facing => Destination.X > Origin.X ? 1 : -1;

    public static Flight? TryCreate(Point origin, Rectangle area, double now)
    {
        const int Margin = 18;
        int left = area.Left + Margin, right = area.Right - SpriteSheet.Width - Margin;
        int top = area.Top + Margin, bottom = area.Bottom - SpriteSheet.Height - Margin;
        if (right - left < 80 || bottom <= top) return null;

        // Pick a different perch far enough away for a visible flight, on the same display.
        int distance = Math.Min(420, (right - left) / 2);
        int nearLeft = Math.Min(right, origin.X - distance);
        int nearRight = Math.Max(left, origin.X + distance);
        int leftChoices = Math.Max(0, nearLeft - left + 1);
        int rightChoices = Math.Max(0, right - nearRight + 1);
        var random = Random.Shared;
        int choice = random.Next(leftChoices + rightChoices);
        int x = choice < leftChoices ? left + choice : nearRight + choice - leftChoices;
        int y = random.Next(top + (bottom - top) / 2, bottom + 1);
        var destination = new Point(x, y);

        double height = Math.Clamp(Math.Abs(x - origin.X) * 0.4, 135, 310);
        double summit = Math.Max(Math.Min(origin.Y, top), Math.Min(origin.Y, y) - height);
        double duration = Math.Clamp(1.75 + Math.Abs(x - origin.X) / 410.0, 2.2, 4.1);
        return new Flight(origin, destination, now, duration, summit);
    }

    public Point Position(double elapsed)
    {
        double t = Progress(elapsed);
        double travel = Smooth(t);
        // A quadratic arch rises off the perch and eases down to the destination.
        double remaining = 1 - travel;
        double y = Origin.Y * remaining * remaining + 2 * Summit * remaining * travel + Destination.Y * travel * travel;
        return new Point(
            (int)Math.Round(Origin.X + (Destination.X - Origin.X) * travel),
            (int)Math.Round(y));
    }

    public PetFrame Frame(double elapsed)
    {
        if (elapsed < Takeoff - 0.1)
            return new(new Pose(4, elapsed < 0.11 ? 0 : 1), Facing: Facing,
                Y: (int)(5 * Math.Sin(Math.PI * elapsed / (Takeoff - 0.1))));

        double t = Progress(elapsed);
        float wing = (float)Math.Sin((elapsed - Takeoff) * Math.Tau * 3.2);
        float spread = (float)Math.Min(Smooth((elapsed - 0.22) / 0.23), Smooth((1 - t) / 0.12));
        float tilt = (float)((-12 * (1 - t) + 10 * t) * Math.Sin(Math.PI * Math.Sqrt(t)));
        var pose = t > 0.92 ? new Pose(4, 3) : SpriteSheet.Look(Facing > 0 ? 4 : 12);
        return new(pose, Y: (int)(wing * spread * 4), Facing: Facing,
            Wingbeat: wing, WingSpread: spread, Tilt: Facing * tilt);
    }

    private double Progress(double elapsed) => Math.Clamp((elapsed - Takeoff) / (Duration - Takeoff), 0, 1);

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
