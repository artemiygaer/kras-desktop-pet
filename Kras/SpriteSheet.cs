using System.Drawing.Imaging;
using System.Reflection;

namespace Kras;

internal readonly record struct Pose(int Row, int Column, int EyeDirection = -1);

internal sealed class SpriteSheet : IDisposable
{
    public const int Width = 192, Height = 208;
    public static readonly Size Size = new(Width, Height);
    public static readonly Point Feet = new(96, 201);
    private static readonly Rectangle CellBounds = new(Point.Empty, Size);
    private static readonly int[] Columns = [6, 8, 8, 4, 5, 8, 6, 6, 6, 8, 8];
    private static readonly int[] RightStepRise = [2, 2, 9, 2, 0, 0, 2, 7];
    private static readonly int[] LeftStepRise = [2, 1, 13, 13, 0, 0, 5, 2];
    private readonly Bitmap[][] frames;
    private readonly Bitmap[] nearGaze;
    private readonly FlightSprite flightRight, flightLeft;

    public SpriteSheet()
    {
        using var stream = Resource("Kras.SpriteSheet");
        using var sheet = new Bitmap(stream);
        frames = Columns.Select((count, row) => Enumerable.Range(0, count)
            .Select(column => sheet.Clone(new Rectangle(column * Width, row * Height, Width, Height),
                PixelFormat.Format32bppArgb)).ToArray()).ToArray();

        // For nearby targets, shift the pupils a few pixels inside the original iris artwork.
        nearGaze = Enumerable.Range(0, 16).Select(direction =>
        {
            var frame = (Bitmap)frames[0][0].Clone();
            var angle = direction * Math.PI / 8;
            float dx = (float)(2.4 * Math.Sin(angle)), dy = (float)(-2.4 * Math.Cos(angle));
            ShiftPupil(frames[0][0], frame, new Point(77, 75), 10, dx, dy);
            ShiftPupil(frames[0][0], frame, new Point(120, 65), 8, dx, dy);
            return frame;
        }).ToArray();

        flightRight = new FlightSprite(Frame(FlightPose(1)), facing: 1);
        flightLeft = new FlightSprite(Frame(FlightPose(-1)), facing: -1);
    }

    public static Stream Resource(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Missing application resource {name}.");

    public Bitmap Frame(Pose pose) => pose.EyeDirection >= 0
        ? nearGaze[pose.EyeDirection]
        : frames[pose.Row][pose.Column];

    public void Draw(Graphics graphics, PetFrame frame)
    {
        if (frame.WingSpread <= 0.02f && frame.Tilt == 0 && frame.Compression == 0)
        {
            graphics.DrawImage(Frame(frame.Pose), CellBounds, CellBounds, GraphicsUnit.Pixel);
            return;
        }

        if (frame.FeetPivot)
        {
            var foot = FeedingPivot(frame.Facing);
            var bend = graphics.Save();
            graphics.TranslateTransform(foot.X, foot.Y);
            graphics.ScaleTransform(FeedingWidth(frame.Tilt), 1);
            graphics.RotateTransform(frame.Tilt);
            graphics.TranslateTransform(-foot.X, -foot.Y);
            graphics.DrawImage(Frame(frame.Pose), CellBounds, CellBounds, GraphicsUnit.Pixel);
            graphics.Restore(bend);
            return;
        }

        var state = graphics.Save();
        graphics.TranslateTransform(Feet.X, Feet.Y);
        graphics.ScaleTransform(1 + frame.Compression * 0.28f, 1 - frame.Compression);
        graphics.TranslateTransform(-Feet.X, -Feet.Y);
        graphics.TranslateTransform(96, 118);
        graphics.RotateTransform(frame.Tilt);
        graphics.TranslateTransform(-96, -118);
        if (frame.WingSpread > 0.02f)
            (frame.Facing > 0 ? flightRight : flightLeft).Draw(graphics, frame.WingSpread, frame.Wingbeat);
        else
            graphics.DrawImage(Frame(frame.Pose), CellBounds, CellBounds, GraphicsUnit.Pixel);
        graphics.Restore(state);
    }

    public static Pose Look(int direction) => new(9 + direction / 8, direction % 8);
    public static Pose FlightPose(int facing) => Look(facing > 0 ? 4 : 12);
    public static Point FeedingPivot(int facing) => new(Feet.X + facing * 10, Feet.Y - 1);
    public static float FeedingWidth(float tilt) => 1 - 0.28f * Math.Abs(tilt) / 70;

    public static PetFrame Step(int facing, int step) => facing > 0
        ? new(new Pose(1, step), Y: RightStepRise[step], Facing: facing)
        : new(new Pose(2, step), Y: LeftStepRise[step], Facing: facing);

    private static void ShiftPupil(Bitmap source, Bitmap frame, Point center, int radius, float dx, float dy)
    {
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
        {
            var distance = Math.Sqrt(x * x + y * y) / radius;
            var weight = 1 - Math.Clamp((distance - 0.3) / 0.7, 0, 1);
            if (weight <= 0) continue;
            var sampleX = center.X + x - dx * weight;
            var sampleY = center.Y + y - dy * weight;
            var ix = (int)Math.Floor(sampleX);
            var iy = (int)Math.Floor(sampleY);
            var top = Mix(source.GetPixel(ix, iy), source.GetPixel(ix + 1, iy), sampleX - ix);
            var bottom = Mix(source.GetPixel(ix, iy + 1), source.GetPixel(ix + 1, iy + 1), sampleX - ix);
            frame.SetPixel(center.X + x, center.Y + y, Mix(top, bottom, sampleY - iy));
        }
    }

    private static Color Mix(Color a, Color b, double amount) => Color.FromArgb(
        (int)Math.Round(a.R + (b.R - a.R) * amount),
        (int)Math.Round(a.G + (b.G - a.G) * amount),
        (int)Math.Round(a.B + (b.B - a.B) * amount));

    public void Dispose()
    {
        flightRight.Dispose();
        flightLeft.Dispose();
        foreach (var frame in frames.SelectMany(row => row).Concat(nearGaze))
            frame.Dispose();
    }
}
