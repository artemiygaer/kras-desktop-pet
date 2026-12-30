using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace Kras;

internal readonly record struct Pose(int Row, int Column, int EyeDirection = -1);

// Keep the source coordinates but transform only the pixels belonging to each joint.
internal readonly record struct SpritePart(Bitmap Image, Rectangle Bounds) : IDisposable
{
    public static SpritePart Cut(Bitmap source, Point[] edge)
    {
        var bounds = Rectangle.FromLTRB(edge.Min(p => p.X), edge.Min(p => p.Y), edge.Max(p => p.X), edge.Max(p => p.Y));
        var result = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var paint = new TextureBrush(source);
        g.TranslateTransform(-bounds.X, -bounds.Y);
        g.FillPolygon(paint, edge);
        return new SpritePart(result, bounds);
    }

    public void Draw(Graphics g, float x = 0, float y = 0) =>
        g.DrawImage(Image, x + Bounds.X, y + Bounds.Y, Image.Width, Image.Height);

    public void Dispose() => Image.Dispose();
}

internal sealed class SpriteSheet : IDisposable
{
    public const int Width = 192, Height = 208;
    public static readonly Size Size = new(Width, Height);
    public static readonly Point Feet = new(96, 201);
    public static readonly Size ShadowSize = new(136, 24);
    private static readonly Rectangle CellBounds = new(Point.Empty, Size);
    // Keep only poses drawn whole. Parts used by the articulated poses are cut once below.
    private static readonly int[] Columns = [5, 0, 0, 0, 0, 7, 0, 6, 0, 8, 8];
    private readonly Bitmap[][] frames;
    private readonly Bitmap?[] nearGaze = new Bitmap?[16];
    private readonly FrontSprite front;
    private readonly SideSprite side;

    public SpriteSheet()
    {
        using var stream = Resource("Kras.SpriteSheet");
        using var png = new Bitmap(stream);
        // Decode the sheet once. Cloning regions directly from a PNG may re-decode it for each pose.
        using var sheet = new Bitmap(png.Width, png.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(sheet)) g.DrawImageUnscaled(png, Point.Empty);
        Bitmap Cell(int row, int column) =>
            sheet.Clone(new Rectangle(column * Width, row * Height, Width, Height), PixelFormat.Format32bppPArgb);
        frames = Columns.Select((count, row) => Enumerable.Range(0, count)
            .Select(column => Cell(row, column)).ToArray()).ToArray();

        using var wave = Cell(3, 2);
        using var smile = Cell(8, 5);
        using var step = Cell(1, 0);
        front = new FrontSprite(frames, wave, smile);
        side = new SideSprite(step);
    }

    private Bitmap NearGaze(int direction)
    {
        var frame = (Bitmap)frames[0][0].Clone();
        var angle = direction * Math.PI / 8;
        float dx = (float)(2.4 * Math.Sin(angle)), dy = (float)(-2.4 * Math.Cos(angle));
        ShiftPupil(frames[0][0], frame, new Point(77, 75), 10, dx, dy);
        ShiftPupil(frames[0][0], frame, new Point(120, 65), 8, dx, dy);
        return frame;
    }

    public static Stream Resource(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Missing application resource {name}.");

    public Bitmap Frame(Pose pose) => pose.EyeDirection >= 0
        ? nearGaze[pose.EyeDirection] ??= NearGaze(pose.EyeDirection)
        : frames[pose.Row][pose.Column];

    public void Draw(Graphics graphics, PetFrame frame)
    {
        bool movable = frame.X != 0 || frame.Y != 0 || frame.Tilt != 0 || frame.Compression != 0 || frame.Lean != 0;
        if (!movable && frame.Side is null && frame.Front is null && frame.Blink == 0)
        {
            graphics.DrawImage(Frame(frame.Pose), CellBounds, CellBounds, GraphicsUnit.Pixel);
            return;
        }

        var state = graphics.Save();
        if (movable)
        {
            using var transform = BodyTransform(frame);
            graphics.MultiplyTransform(transform);
        }
        if (frame.Side is { } pose)
            side.Draw(graphics, pose, frame.Facing);
        else if (frame.Front is { } stance)
            front.Draw(graphics, frame, stance);
        else
        {
            graphics.DrawImage(Frame(frame.Pose), CellBounds, CellBounds, GraphicsUnit.Pixel);
            if (frame.Blink > 0) Eyelids.Draw(graphics, frames[0][3], frame.Pose, frame.Blink);
        }
        graphics.Restore(state);
    }

    public static PointF BodyPoint(PetFrame frame, PointF point)
    {
        using var transform = BodyTransform(frame);
        Span<PointF> points = stackalloc PointF[] { point };
        transform.TransformPoints(points);
        return points[0];
    }

    public static void DrawShadow(Graphics g, float contact)
    {
        float x = ShadowSize.Width / 2, y = ShadowSize.Height / 2;
        FlameEffect.Glow(g, x, y, 65 - 10 * contact, 10, Color.FromArgb((int)(86 * contact), 46, 22, 24));
        FlameEffect.Glow(g, x, y, 36, 4, Color.FromArgb((int)(104 * contact * contact), 38, 17, 15));
    }

    private static Matrix BodyTransform(PetFrame frame)
    {
        // The lean shears the torso above the feet. Squash and stretch also leave the ground line fixed.
        float width = 1 + frame.Compression * 0.28f;
        var transform = new Matrix(width, 0, -frame.Lean / Feet.Y, 1 - frame.Compression,
            frame.X + Feet.X * (1 - width) + frame.Lean, frame.Y + Feet.Y * frame.Compression);
        if (frame.Tilt != 0) transform.RotateAt(frame.Tilt, new Point(96, 118));
        return transform;
    }

    public static Pose Look(int direction) => new(9 + direction / 8, direction % 8);
    public static Pose FlightPose(int facing) => Look(facing > 0 ? 4 : 12);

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
        front.Dispose();
        side.Dispose();
        foreach (var row in frames)
            foreach (var frame in row) frame.Dispose();
        foreach (var frame in nearGaze) frame?.Dispose();
    }
}
