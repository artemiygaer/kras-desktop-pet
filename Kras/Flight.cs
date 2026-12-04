namespace Kras;

internal sealed record Flight(Point Origin, Point Destination, double Started, double AirTime, double Summit)
{
    private const double WindUp = 0.30, Settle = 0.34;
    private const double Climb = 0.34, Accelerate = 0.25, Brake = 0.32;

    private int Facing => Destination.X > Origin.X ? 1 : -1;
    private Pose Perched => SpriteSheet.Look(Facing > 0 ? 3 : 13);
    public double Duration => WindUp + AirTime + Settle;

    public static Flight? TryCreate(Point origin, Rectangle area, Size footprint, double now)
    {
        const int Margin = 18;
        int left = area.Left + Margin, right = area.Right - footprint.Width - Margin;
        int top = area.Top + Margin, bottom = area.Bottom - footprint.Height - Margin;
        if (right - left < 80 || bottom <= top) return null;

        int distance = Math.Min(420, (right - left) / 2);
        int nearLeft = Math.Min(right, origin.X - distance);
        int nearRight = Math.Max(left, origin.X + distance);
        int leftChoices = Math.Max(0, nearLeft - left + 1);
        int rightChoices = Math.Max(0, right - nearRight + 1);
        var random = Random.Shared;
        int choice = random.Next(leftChoices + rightChoices);
        int x = choice < leftChoices ? left + choice : nearRight + choice - leftChoices;
        int y = random.Next(top + (bottom - top) / 2, bottom + 1);

        int span = Math.Abs(x - origin.X);
        double scale = footprint.Height / (double)SpriteSheet.Height;
        double lift = Math.Clamp(span * 0.19, 62 * scale, 162 * scale);
        double summit = Math.Max(Math.Min(origin.Y, top), Math.Min(origin.Y, y) - lift);
        double airTime = Math.Clamp(1.34 + span / 410.0, 1.94, 3.82);
        return new Flight(origin, new Point(x, y), now, airTime, summit);
    }

    public Point Position(double elapsed)
    {
        double t = Math.Clamp((elapsed - WindUp) / AirTime, 0, 1);
        double travel = HorizontalTravel(t);
        double y = t < Climb
            ? Mix(Origin.Y, Summit, 1 - Math.Pow(1 - t / Climb, 2.4))
            : Mix(Summit, Destination.Y, Smooth((t - Climb) / (1 - Climb)));
        return new Point((int)Math.Round(Mix(Origin.X, Destination.X, travel)), (int)Math.Round(y));
    }

    public PetFrame Frame(double elapsed)
    {
        if (elapsed < WindUp)
        {
            double prep = elapsed / WindUp;
            return new(Perched, Facing: Facing, Wingbeat: -0.78f,
                WingSpread: (float)(0.65 * Smooth((prep - 0.38) / 0.62)),
                Tilt: (float)(-6 * Facing * Smooth(prep)), Compression: (float)(0.095 * Math.Sin(Math.PI * prep)));
        }

        double airborne = elapsed - WindUp;
        if (airborne >= AirTime)
        {
            double recovery = Math.Clamp((airborne - AirTime) / Settle, 0, 1);
            return new(Perched, Facing: Facing, Wingbeat: (float)Mix(-0.45, 0.82, Smooth(recovery)),
                WingSpread: (float)(0.63 * (1 - Smooth(recovery))), Tilt: (float)(-8 * Facing * (1 - Smooth(recovery))),
                Compression: (float)(0.12 * Math.Sin(Math.PI * recovery) * (1 - recovery)));
        }

        double t = airborne / AirTime;
        double glide = Smooth((t - 0.29) / 0.16) * (1 - Smooth((t - 0.70) / 0.10));
        double flare = Smooth((t - 0.76) / 0.24);
        // The wing cycle eases into a glide before the final flare. Pitch follows the flight phase.
        double stroke = Math.Sin(airborne * Math.Tau * 3.1 - 0.89);
        stroke = Mix(Mix(stroke, 0.09, glide), -0.45, flare);
        double lean = Mix(-6, 27 + 6 * glide, Smooth(t / 0.24));
        lean = Mix(lean, -8, flare);
        double lift = 4 * (1 - glide) * (1 - flare) * Smooth(t / 0.08) * stroke;
        double spread = Mix(Mix(0.65, 1, Smooth(t / 0.1)), 0.63, flare);
        var pose = t > 0.92 ? Perched : new Pose(Facing > 0 ? 1 : 2, 3);
        return new(pose, Y: (int)Math.Round(-lift), Facing: Facing, Wingbeat: (float)stroke,
            WingSpread: (float)spread, Tilt: (float)(Facing * lean));
    }

    private static double HorizontalTravel(double t)
    {
        const double total = 1 - (Accelerate + Brake) / 2;
        if (t < Accelerate) return Accelerate * RampDistance(t / Accelerate) / total;
        if (t > 1 - Brake) return 1 - Brake * RampDistance((1 - t) / Brake) / total;
        return (t - Accelerate / 2) / total;
    }

    private static double RampDistance(double t) => t * t * t * (1 - t / 2);

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static double Mix(double from, double to, double t) => from + (to - from) * t;
}
