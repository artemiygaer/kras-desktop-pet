namespace Kras;

internal enum FlightStyle { Glide, Somersault, Swoop }

internal sealed record Flight(Point Origin, Point Destination, double Started, double AirTime, double Summit,
    FlightStyle Style, double Scale)
{
    internal const double WindUp = 0.47, Settle = 0.48;
    private const double Climb = 0.36, Accelerate = 0.26, Brake = 0.30;

    private int Facing => Destination.X > Origin.X ? 1 : -1;
    public double Duration => WindUp + AirTime + Settle;

    public static Flight? TryCreate(Point origin, Rectangle area, Size footprint, double now,
        FlightStyle? requested = null, Point? avoid = null)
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
        int x, y, attempts = 0;
        do
        {
            if (++attempts > 10) return null;
            int choice = random.Next(leftChoices + rightChoices);
            x = choice < leftChoices ? left + choice : nearRight + choice - leftChoices;
            y = random.Next(top + (bottom - top) / 2, bottom + 1);
        } while (avoid is { } cursor &&
            Rectangle.Inflate(new Rectangle(x, y, footprint.Width, footprint.Height), 55, 55).Contains(cursor));

        int span = Math.Abs(x - origin.X);
        double scale = footprint.Height / (double)SpriteSheet.Height;
        double lift = Math.Clamp(span * 0.19, 62 * scale, 162 * scale);
        double summit = Math.Max(Math.Min(origin.Y, top), Math.Min(origin.Y, y) - lift);
        double airTime = Math.Clamp(1.12 + (span + Math.Abs(y - origin.Y) * 0.45) / (465 * scale), 1.85, 5.2);
        var style = requested ?? (random.Next(5) == 0 ? FlightStyle.Swoop : FlightStyle.Glide);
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
            ? Mix(Origin.Y, Summit, 1 - Math.Pow(1 - t / Climb, 2.15))
            : Mix(Summit, Destination.Y, Smooth((t - Climb) / (1 - Climb)));
        if (Style == FlightStyle.Somersault)
            y -= 13 * Scale * Arc(SomersaultProgress(t));
        else if (Style == FlightStyle.Swoop)
            y += (Destination.Y - Summit) * 0.50 * Arc(SwoopProgress(t));
        return new Point((int)Math.Round(Mix(Origin.X, Destination.X, travel)), (int)Math.Round(y));
    }

    public PetFrame Frame(double elapsed)
    {
        double air = elapsed - WindUp;
        double t = Math.Clamp(air / AirTime, 0, 1);
        double prep = Math.Clamp(elapsed / WindUp, 0, 1);
        double land = Math.Clamp((air - AirTime) / Settle, 0, 1);
        double open = Smooth((prep - 0.22) / 0.78) * (1 - Smooth(land));
        double fly = Smooth(t / 0.25) * Smooth((1 - t) / 0.23);
        double tuck = Smooth(air / 0.38) * Smooth((AirTime - air) / 0.44);
        double glide = Smooth((t - 0.22) / 0.18) * Smooth((0.79 - t) / 0.16);
        double roll = Style == FlightStyle.Somersault ? SomersaultProgress(t) : 0;
        double dive = Style == FlightStyle.Swoop ? SwoopProgress(t) : 0;

        // A whole number of beats ends with both wings raised for braking. The wrist follows
        // the shoulder by a quarter cycle, folding on the way up and extending on the downbeat.
        double phase = Math.Tau * Math.Round(AirTime * 2.75) * t;
        double stroke = Mix(Math.Cos(phase), 0.06 + 0.08 * Math.Cos(t * Math.Tau), glide);
        double flex = -Math.Sin(phase) * (1 - glide);
        double flap = (1 - glide) * Smooth(t / 0.09) * Smooth((1 - t) / 0.10);
        double pitch = fly * 43 + 11 * Math.Sin(Math.Tau * dive) + 4 * stroke * flap;
        double nod = 7 * fly + 12 * Math.Sin(Math.Tau * dive) - 11 * open * (1 - fly);
        double squat = 10 * Arc(prep) + 9 * Arc(Math.Min(1, land * 1.55));
        double rise = -squat - 4.5 * stroke * flap + 2.5 * Arc(land);
        double tail = -10 * flex + 12 * (1 - fly);
        double spread = open * (1 - 0.83 * Arc(roll) - 0.21 * Arc(dive));
        var near = new Foot((float)Mix(83, 53, tuck), (float)Mix(201, 168 - rise, tuck), (float)(45 * tuck));
        var far = new Foot((float)Mix(109, 66, tuck), (float)Mix(201, 162 - rise, tuck), (float)(40 * tuck));
        var pose = new SidePose(near, far, (float)rise, (float)pitch, (float)(15 * fly + 2 * open),
            (float)nod, (float)(-6 * fly - 0.35 * rise), (float)spread, (float)stroke, (float)flex, (float)tail,
            Tuck: (float)tuck);
        return new(SpriteSheet.FlightPose(Facing), Facing: Facing, Side: pose,
            Tilt: (float)(Facing * 360 * Smooth(roll)), Shadow: (float)(1 - Smooth(air / 0.17) * Smooth((AirTime - air) / 0.21)));
    }

    private static double SomersaultProgress(double t) => Math.Clamp((t - 0.30) / 0.40, 0, 1);
    private static double SwoopProgress(double t) => Smooth((t - 0.29) / 0.49);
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
