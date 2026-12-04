namespace Kras;

internal enum FlightStyle { Glide, Somersault, Swoop }

internal sealed record Flight(Point Origin, Point Destination, double Started, double AirTime, double Summit,
    FlightStyle Style, double Scale)
{
    private const double WindUp = 0.39, Settle = 0.52;
    private const double Climb = 0.34, Accelerate = 0.25, Brake = 0.32;

    private int Facing => Destination.X > Origin.X ? 1 : -1;
    private Pose Body => SpriteSheet.FlightPose(Facing);
    public double Duration => WindUp + AirTime + Settle;

    public static Flight? TryCreate(Point origin, Rectangle area, Size footprint, double now, FlightStyle? requested = null)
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
        var style = requested ?? (random.Next(4) switch
        {
            0 => FlightStyle.Somersault,
            1 => FlightStyle.Swoop,
            _ => FlightStyle.Glide
        });
        if (style == FlightStyle.Somersault && (span < 205 * scale || summit < area.Top + 35 * scale))
            style = FlightStyle.Swoop;

        if (style == FlightStyle.Somersault) airTime = Math.Max(airTime, 2.45);
        return new Flight(origin, new Point(x, y), now, airTime, summit, style, scale);
    }

    public Point Position(double elapsed)
    {
        double t = Math.Clamp((elapsed - WindUp) / AirTime, 0, 1);
        double travel = HorizontalTravel(t);
        double y = t < Climb
            ? Mix(Origin.Y, Summit, 1 - Math.Pow(1 - t / Climb, 2.4))
            : Mix(Summit, Destination.Y, Smooth((t - Climb) / (1 - Climb)));
        if (Style == FlightStyle.Somersault)
            y -= 13 * Scale * Arc(SomersaultProgress(t));
        else if (Style == FlightStyle.Swoop)
            y = Mix(y, Destination.Y, 0.68 * Arc(SwoopProgress(t)));
        return new Point((int)Math.Round(Mix(Origin.X, Destination.X, travel)), (int)Math.Round(y));
    }

    public PetFrame Frame(double elapsed)
    {
        if (elapsed < WindUp)
        {
            double prep = elapsed / WindUp;
            return new(Body, Facing: Facing, Wingbeat: -0.78f,
                WingSpread: (float)(0.76 * Smooth((prep - 0.16) / 0.84)),
                Tilt: (float)(-6 * Facing * Smooth(prep)), Compression: (float)(0.145 * Math.Sin(Math.PI * prep)),
                Lean: (float)(Facing * (-20 * Arc(prep) + 10 * Smooth((prep - 0.67) / 0.33))));
        }

        double airborne = elapsed - WindUp;
        if (airborne >= AirTime)
        {
            double recovery = Math.Clamp((airborne - AirTime) / Settle, 0, 1);
            return new(Body, Facing: Facing, Wingbeat: (float)Mix(-0.19, 0.42, Smooth(recovery)),
                WingSpread: (float)(0.90 * (1 - Smooth((recovery - 0.08) / 0.92))),
                Tilt: (float)(-8 * Facing * (1 - Smooth(recovery))),
                Compression: (float)(0.17 * Arc(recovery) * (1 - recovery)),
                Lean: (float)(Facing * (23 * Arc(recovery) - 7 * Arc(Smooth((recovery - 0.46) / 0.54)))));
        }

        double t = airborne / AirTime;
        double glide = Smooth((t - 0.29) / 0.16) * (1 - Smooth((t - 0.70) / 0.10));
        double flare = Smooth((t - 0.76) / 0.24);
        // The wing cycle eases into a glide before the final flare. Pitch follows the flight phase.
        double stroke = Math.Sin(airborne * Math.Tau * 3.1 - 0.89);
        stroke = Mix(Mix(stroke, 0.09, glide), -0.19, flare);
        double lean = Mix(-6, 27 + 6 * glide, Smooth(t / 0.24));
        lean = Mix(lean, -8, flare);
        double lift = 4 * (1 - glide) * (1 - flare) * Smooth(t / 0.08) * stroke;
        double spread = Mix(Mix(0.76, 1, Smooth(t / 0.1)), 0.90, flare);
        double load = (1 - glide) * (1 - flare) * Smooth(t / 0.09);
        double tuck = 0;
        if (Style == FlightStyle.Somersault)
        {
            double turn = SomersaultProgress(t);
            tuck = Arc(turn);
            lean += 360 * Smooth(turn);
            spread *= 1 - 0.71 * tuck;
        }
        else if (Style == FlightStyle.Swoop)
        {
            double dive = SwoopProgress(t);
            lean += 24 * Math.Sin(dive * Math.Tau);
            spread *= 1 - 0.20 * Arc(dive);
        }

        return new(Body, Y: (int)Math.Round(-lift), Facing: Facing, Wingbeat: (float)stroke,
            WingSpread: (float)spread, Tilt: (float)(Facing * lean),
            Compression: (float)(0.05 * tuck - 0.054 * stroke * load),
            Lean: (float)(Facing * (10 * (1 - Smooth(t / 0.14)) + 11 * stroke * load)));
    }

    private static double SomersaultProgress(double t) => Math.Clamp((t - 0.30) / 0.40, 0, 1);
    private static double SwoopProgress(double t) => Math.Clamp((t - 0.35) / 0.48, 0, 1);
    private static double Arc(double progress) => Math.Pow(Math.Sin(Math.PI * progress), 2);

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
