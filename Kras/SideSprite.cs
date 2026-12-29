using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Kras;

// Coordinates in the right-facing sprite. Feet are independent of the shoulder and neck.
internal readonly record struct Foot(float X, float Y, float Angle = 0);
internal readonly record struct SidePose(Foot Near, Foot Far, float Rise = 0, float Pitch = 0,
    float Reach = 0, float Nod = 0, float HeadLift = 0, float Open = 0, float Beat = 0,
    float Flex = 0, float Tail = 0, float Tuck = 0, float Swing = 0);

internal sealed class SideSprite : IDisposable
{
    private readonly Part head, body, lining, wing;
    private readonly Bitmap foot, farFoot;
    private readonly Bitmap primary, secondary, covert, tail;

    public SideSprite(Bitmap source)
    {
        // Split the original walking pose at the knitted collar, shoulder seam and ankles.
        // The small overlap under the collar keeps the neck covered when the head bobs.
        head = Cut(source, [new(40, 0), new(165, 0), new(165, 126), new(145, 128),
            new(132, 131), new(114, 131), new(97, 128), new(81, 122), new(65, 114), new(40, 111)]);
        body = Cut(source, [new(58, 130), new(72, 118), new(98, 121), new(117, 124),
            new(121, 115), new(143, 115), new(148, 130), new(155, 175),
            new(134, 180), new(119, 185), new(105, 185), new(80, 179), new(67, 177),
            new(64, 173), new(48, 165), new(50, 154), new(67, 143)]);
        lining = Cut(source, [new(68, 122), new(132, 127), new(142, 131), new(140, 143),
            new(117, 148), new(74, 141)]);
        wing = Cut(source, [new(30, 109), new(64, 113), new(76, 119), new(94, 125),
            new(92, 136), new(86, 145), new(78, 151), new(66, 157), new(55, 160),
            new(34, 157)]);
        foot = source.Clone(new Rectangle(100, 187, 37, 13), PixelFormat.Format32bppPArgb);
        farFoot = new Bitmap(foot.Width, foot.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(farFoot);
        using var tone = new ImageAttributes();
        tone.SetColorMatrix(new ColorMatrix { Matrix00 = 0.75f, Matrix11 = 0.65f, Matrix22 = 0.6f });
        g.DrawImage(foot, new Rectangle(0, 0, foot.Width, foot.Height), 0, 0, foot.Width, foot.Height, GraphicsUnit.Pixel, tone);

        primary = Feather(66, 17, 0xff4320, 0x94161a);
        secondary = Feather(48, 19, 0xff652b, 0xb5170d);
        covert = Feather(30, 15, 0xff7137, 0xbf100d);
        tail = Feather(55, 19, 0xe83919, 0x790f19);
    }

    private readonly record struct Part(Bitmap Image, Rectangle Bounds) : IDisposable
    {
        public void Dispose() => Image.Dispose();
    }

    private static Part Cut(Bitmap source, Point[] edge)
    {
        var bounds = Rectangle.FromLTRB(edge.Min(p => p.X), edge.Min(p => p.Y), edge.Max(p => p.X), edge.Max(p => p.Y));
        var result = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var paint = new TextureBrush(source);
        g.TranslateTransform(-bounds.X, -bounds.Y);
        g.FillPolygon(paint, edge);
        return new Part(result, bounds);
    }

    public static PointF Beak(SidePose pose, int facing)
    {
        float angle = pose.Nod * MathF.PI / 180;
        float x = 102 + pose.Reach + 46 * MathF.Cos(angle) + 33 * MathF.Sin(angle);
        float y = 122 - pose.Rise - pose.HeadLift + 46 * MathF.Sin(angle) - 33 * MathF.Cos(angle);
        return new(facing > 0 ? x : SpriteSheet.Width - x, y);
    }

    public void Draw(Graphics g, SidePose pose, int facing)
    {
        var state = g.Save();
        if (facing < 0)
        {
            g.TranslateTransform(SpriteSheet.Width, 0);
            g.ScaleTransform(-1, 1);
        }

        float y = 127 - pose.Rise;
        if (pose.Open > 0.01f) DrawWing(g, pose, 118, y + 1, far: true);
        if (pose.Tuck < 0.96f)
        {
            DrawLeg(g, pose.Far, pose, far: true);
            DrawLeg(g, pose.Near, pose, far: false);
        }
        DrawPart(g, lining, 6 * pose.Tuck, y - 133);
        var torso = g.Save();
        g.TranslateTransform(100, y);
        g.RotateTransform(pose.Pitch);
        g.TranslateTransform(-100, -124);
        if (pose.Tuck > 0.01f)
        {
            for (int i = 0; i < 3; i++)
                Place(g, tail, 74 + i * 6, 148 + i * 5, -26 - 16 * i + pose.Tail,
                    0.32f + 0.83f * pose.Tuck, pose.Tuck);
        }
        // A shaded patch of plumage behind the folded wing becomes visible on the upstroke.
        Place(g, secondary, 105, 121, -17, 1, 1);
        Place(g, covert, 89, 134, -16, 1, 1);
        DrawPart(g, body);
        g.Restore(torso);

        var neck = g.Save();
        g.TranslateTransform(102 + pose.Reach, y - 5 - pose.HeadLift);
        g.RotateTransform(pose.Nod);
        g.TranslateTransform(-102, -119);
        DrawPart(g, head);
        g.Restore(neck);
        DrawWing(g, pose, 85, y + 7, far: false);
        g.Restore(state);
    }

    private void DrawLeg(Graphics g, Foot step, SidePose pose, bool far)
    {
        var state = g.Save();
        g.TranslateTransform(step.X, step.Y);
        float hip = (far ? 105 : 91) - pose.Tuck * 36;
        using var leather = new LinearGradientBrush(new Point(-7, 0), new Point(2, 0),
            far ? Color.FromArgb(84, 36, 15) : Color.FromArgb(135, 57, 17),
            far ? Color.FromArgb(174, 85, 34) : Color.FromArgb(248, 169, 79));
        using var leg = new Pen(leather, 9)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(leg, -3, -7, hip - step.X, 169 - pose.Rise - 21 * pose.Tuck - step.Y);
        g.RotateTransform(step.Angle);
        g.DrawImage(far ? farFoot : foot, -17, -11, foot.Width, foot.Height);
        g.Restore(state);
    }

    private void DrawWing(Graphics g, SidePose pose, float x, float y, bool far)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        if (far) g.ScaleTransform(-0.80f, 0.93f);
        float open = pose.Open;
        float angle = -34 + pose.Swing + open * (49 + (far ? 43 : 54) * pose.Beat);
        g.RotateTransform(angle);
        if (open > 0.01f)
        {
            // The wrist trails the elbow and folds towards the body on the recovery stroke.
            float span = open * (1 - 0.25f * Math.Max(0, pose.Flex));
            float bend = -24 * pose.Flex;
            for (int i = 0; i < 6; i++)
                Place(g, primary, -42 * span + 3 * i, i * 2 - 7, bend + 13 - i * 10,
                    span * (1 - 0.055f * i), open);
            for (int i = 0; i < 5; i++)
                Place(g, secondary, -25 * span + 4 * i, i * 2 - 8, 0.55f * bend + 8 - i * 14, span, open);
            for (int i = 0; i < 4; i++)
                Place(g, covert, -17 * span + 4 * i, i * 2 - 9, 4 - i * 16, span, open);
        }
        if (!far)
        {
            g.RotateTransform(34);
            g.TranslateTransform(-85, -131);
            DrawPart(g, wing);
        }
        g.Restore(state);
    }

    private static void DrawPart(Graphics g, Part part, float x = 0, float y = 0) =>
        g.DrawImage(part.Image, x + part.Bounds.X, y + part.Bounds.Y, part.Image.Width, part.Image.Height);

    private static void Place(Graphics g, Bitmap feather, float x, float y, float angle, float length, float width)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(angle);
        g.ScaleTransform(length, width);
        g.DrawImage(feather, 3 - feather.Width, -feather.Height / 2f, feather.Width, feather.Height);
        g.Restore(state);
    }

    private static Bitmap Feather(int length, int width, int light, int shade)
    {
        var result = new Bitmap(length + 4, width + 4, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var outline = new GraphicsPath();
        float w = length, h = width;
        outline.AddBezier(1, h * 0.42f, w * 0.28f, -1, w - 4, 1, w + 2, h * 0.39f);
        outline.AddBezier(w + 2, h * 0.39f, w + 1, h + 5, w * 0.32f, h + 6, 1, h * 0.42f);
        using var paint = new LinearGradientBrush(new Point(0, 0), new Point(0, width + 3),
            Color.FromArgb(255, Color.FromArgb(light)), Color.FromArgb(255, Color.FromArgb(shade)));
        using var edge = new Pen(Color.FromArgb(205, 98, 21, 12), 1.3f);
        using var glint = new Pen(Color.FromArgb(147, 255, 182, 87), 1.1f);
        using var vein = new Pen(Color.FromArgb(115, 116, 20, 10), 0.9f);
        g.FillPath(paint, outline);
        g.DrawPath(edge, outline);
        g.DrawBezier(glint, 4, h * 0.40f, w * 0.35f, 1, w * 0.6f, 3, w * 0.72f, 3);
        g.DrawBezier(vein, 5, h * 0.52f, w * 0.24f, h * 0.66f, w * 0.65f, h * 0.63f, w, h * 0.46f);
        return result;
    }

    public void Dispose()
    {
        head.Dispose();
        body.Dispose();
        lining.Dispose();
        wing.Dispose();
        foot.Dispose();
        farFoot.Dispose();
        primary.Dispose();
        secondary.Dispose();
        covert.Dispose();
        tail.Dispose();
    }
}
