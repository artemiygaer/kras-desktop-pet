using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Kras;

internal sealed class FlightSprite : IDisposable
{
    private static readonly Rectangle Cell = new(Point.Empty, SpriteSheet.Size);
    private static readonly Rectangle Coverts = new(0, 110, SpriteSheet.Width, 44);
    private static readonly Rectangle FlightFeathers = new(0, 143, SpriteSheet.Width, 38);

    private readonly Bitmap body, left, right;
    private readonly Point leftShoulder, rightShoulder;
    private readonly int facing;

    public FlightSprite(Bitmap pose, int facing)
    {
        this.facing = facing;
        body = (Bitmap)pose.Clone();
        left = new Bitmap(Cell.Width, Cell.Height, PixelFormat.Format32bppArgb);
        right = new Bitmap(Cell.Width, Cell.Height, PixelFormat.Format32bppArgb);
        leftShoulder = Shoulder(facing, -1);
        rightShoulder = Shoulder(facing, 1);

        // Separate the feather plates on the parked pose along their inner seams.
        if (facing > 0)
        {
            SeparateWing(pose, left, -1, [new(53, 112), new(69, 120), new(73, 127),
                new(67, 140), new(63, 154), new(62, 165), new(60, 179)]);
            SeparateWing(pose, right, 1, [new(130, 112), new(123, 120), new(121, 127),
                new(123, 143), new(124, 156), new(122, 168), new(119, 179)]);
        }
        else
        {
            SeparateWing(pose, left, -1, [new(53, 114), new(65, 122), new(73, 130),
                new(67, 141), new(64, 154), new(62, 169), new(59, 180)]);
            SeparateWing(pose, right, 1, [new(132, 114), new(124, 122), new(121, 130),
                new(123, 144), new(125, 155), new(124, 168), new(119, 180)]);
        }
    }

    public void Draw(Graphics graphics, float opening, float stroke)
    {
        if (facing > 0)
        {
            DrawWing(graphics, right, rightShoulder, 1, opening, stroke, perspective: 0.79f);
            graphics.DrawImage(body, Cell, Cell, GraphicsUnit.Pixel);
            DrawWing(graphics, left, leftShoulder, -1, opening, stroke, perspective: 1);
        }
        else
        {
            DrawWing(graphics, left, leftShoulder, -1, opening, stroke, perspective: 0.79f);
            graphics.DrawImage(body, Cell, Cell, GraphicsUnit.Pixel);
            DrawWing(graphics, right, rightShoulder, 1, opening, stroke, perspective: 1);
        }
    }

    private void SeparateWing(Bitmap pose, Bitmap wing, int side, Point[] seam)
    {
        for (int i = 1; i < seam.Length; i++)
        {
            Point from = seam[i - 1], to = seam[i];
            for (int y = from.Y; y < to.Y; y++)
            {
                int edge = (int)Math.Round(from.X + (to.X - from.X) * (y - from.Y) / (double)(to.Y - from.Y));
                // Continue the shaded flank for a few pixels underneath the moving wing.
                int width = Math.Min(11, Math.Min(y - seam[0].Y, seam[^1].Y - y) + 1);
                for (int x = edge; x >= 0 && x < Cell.Width; x += side)
                {
                    var pixel = pose.GetPixel(x, y);
                    if (pixel.A == 0) continue;
                    wing.SetPixel(x, y, pixel);
                    int depth = Math.Abs(x - edge);
                    if (depth >= width)
                    {
                        body.SetPixel(x, y, Color.Transparent);
                        continue;
                    }
                    var flank = pose.GetPixel(edge - side * (1 + depth / 2), y);
                    double shade = 0.97 - 0.38 * depth / width;
                    int alpha = Math.Min(flank.A, 116 * (width - depth));
                    body.SetPixel(x, y, Color.FromArgb(alpha, (int)(flank.R * shade),
                        (int)(flank.G * shade), (int)(flank.B * shade)));
                }
            }
        }
    }

    private static void DrawWing(Graphics graphics, Bitmap wing, Point shoulder, int side,
        float opening, float stroke, float perspective)
    {
        var state = graphics.Save();
        using var root = WingTransform(shoulder, side, opening, stroke, perspective);
        graphics.MultiplyTransform(root);

        // The elbow bends separately from the shoulder. The two feather layers overlap at the joint.
        var upper = graphics.Save();
        using var feathers = FeatherTransform(shoulder, side, opening, stroke, perspective);
        graphics.MultiplyTransform(feathers);
        graphics.DrawImage(wing, FlightFeathers, FlightFeathers, GraphicsUnit.Pixel);
        graphics.Restore(upper);
        graphics.DrawImage(wing, Coverts, Coverts, GraphicsUnit.Pixel);
        graphics.Restore(state);
    }

    public static PointF Tip(int facing, int side, float opening, float stroke)
    {
        var shoulder = Shoulder(facing, side);
        float perspective = side == facing ? 0.79f : 1;
        using var root = WingTransform(shoulder, side, opening, stroke, perspective);
        using var feathers = FeatherTransform(shoulder, side, opening, stroke, perspective);
        PointF[] tip = [new(shoulder.X + side * 9, 174)];
        feathers.TransformPoints(tip);
        root.TransformPoints(tip);
        return tip[0];
    }

    private static Point Shoulder(int facing, int side) => (facing, side) switch
    {
        (1, -1) => new(60, 127), (1, 1) => new(129, 126),
        (-1, -1) => new(62, 130), _ => new(129, 130)
    };

    private static Matrix WingTransform(Point shoulder, int side, float opening, float stroke, float perspective)
    {
        var matrix = new Matrix();
        matrix.Translate(shoulder.X, shoulder.Y);
        matrix.Rotate(-side * opening * perspective * (72 + 43 * stroke));
        matrix.Scale(1 + opening * (0.18f - 0.13f * Math.Abs(stroke)), 1 + opening * 0.18f);
        matrix.Translate(-shoulder.X, -shoulder.Y);
        return matrix;
    }

    private static Matrix FeatherTransform(Point shoulder, int side, float opening, float stroke, float perspective)
    {
        var matrix = new Matrix();
        var elbow = new Point(shoulder.X + side * 8, 148);
        matrix.Translate(elbow.X, elbow.Y);
        matrix.Rotate(-side * opening * perspective * (10 + 16 * stroke));
        matrix.Translate(-elbow.X, -elbow.Y);
        return matrix;
    }

    public void Dispose()
    {
        right.Dispose();
        left.Dispose();
        body.Dispose();
    }
}
