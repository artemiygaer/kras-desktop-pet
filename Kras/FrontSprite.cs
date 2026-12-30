using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Kras;

// Angles are measured outwards from each folded wing. A signed kick frees one foot at a time.
internal readonly record struct FrontPose(float Left = 0, float Right = 0, float Roll = 0,
    float Reach = 0, float Nod = 0, float Kick = 0);

internal sealed class FrontSprite : IDisposable
{
    private readonly SpritePart body, folded, fan;
    private readonly Bitmap foot, button;
    private readonly Dictionary<Pose, SpritePart> heads = new();
    private readonly Bitmap closed;

    public FrontSprite(Bitmap[][] frames, Bitmap wave, Bitmap smile)
    {
        var rest = frames[0][0];
        closed = frames[0][3];
        body = SpritePart.Cut(rest, [new(60, 109), new(131, 109), new(135, 137), new(140, 153),
            new(139, 162), new(134, 172), new(124, 180), new(112, 187), new(101, 190),
            new(89, 190), new(79, 187), new(66, 181), new(57, 173), new(52, 164), new(51, 151)]);
        folded = SpritePart.Cut(rest, [new(125, 118), new(141, 116), new(163, 140), new(160, 181),
            new(137, 179), new(131, 164), new(129, 143), new(125, 135)]);
        // The outstretched primary feathers come from the original wave.
        fan = SpritePart.Cut(wave, [new(120, 97), new(132, 66), new(151, 54), new(170, 72),
            new(169, 138), new(131, 138), new(121, 127)]);
        foot = rest.Clone(new Rectangle(95, 188, 28, 16), PixelFormat.Format32bppPArgb);
        button = rest.Clone(new Rectangle(125, 122, 13, 13), PixelFormat.Format32bppPArgb);
        for (int i = 0; i <= 4; i++) AddHead(new Pose(0, i), 125);
        AddHead(new Pose(8, 5), 130, smile);
        AddHead(SpriteSheet.FlightPose(1), 122);
        AddHead(SpriteSheet.FlightPose(-1), 127);

        void AddHead(Pose pose, int bottom, Bitmap? source = null) =>
            heads.Add(pose, SpritePart.Cut(source ?? frames[pose.Row][pose.Column],
                [new(16, 0), new(175, 0), new(175, 92), new(137, bottom - 18),
                 new(133, bottom - 7), new(116, bottom - 1), new(91, bottom + 1),
                 new(69, bottom - 3), new(55, bottom - 10), new(50, bottom - 23), new(16, 93)]));
    }

    public void Draw(Graphics g, PetFrame frame, FrontPose pose)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            float kick = Math.Max(0, side * pose.Kick);
            var ankle = g.Save();
            g.TranslateTransform(96 + side * (13 + 13 * kick), 201 - 12 * kick);
            g.ScaleTransform(side, 1);
            g.RotateTransform(-23 * kick);
            g.DrawImage(foot, -14, -13, foot.Width, foot.Height);
            g.Restore(ankle);
        }
        body.Draw(g);
        DrawWing(g, -1, pose.Left);
        DrawWing(g, 1, pose.Right);
        var state = g.Save();
        using var head = HeadTransform(pose);
        g.MultiplyTransform(head);
        heads[frame.Pose].Draw(g);
        if (frame.Blink > 0) Eyelids.Draw(g, closed, frame.Pose, frame.Blink);
        Performance.DrawBeak(g, frame.Facing, frame.Beak);
        g.Restore(state);
    }

    private static Matrix HeadTransform(FrontPose pose)
    {
        var m = new Matrix();
        m.Translate(96 + pose.Reach, 113 + pose.Nod);
        m.Rotate(pose.Roll);
        m.Translate(-96, -113);
        return m;
    }

    public static PointF HeadPoint(PetFrame frame, PointF p)
    {
        if (frame.Front is { } pose)
        {
            using var m = HeadTransform(pose);
            Span<PointF> points = stackalloc PointF[] { p };
            m.TransformPoints(points);
            p = points[0];
        }
        return SpriteSheet.BodyPoint(frame, p);
    }

    private static Matrix WingTransform(int side, float angle)
    {
        var m = new Matrix();
        m.Translate(96 + side * 35, 128);
        m.Scale(side, 1);
        m.Rotate(-angle);
        return m;
    }

    private static Matrix FanTransform(float angle)
    {
        float extension = Math.Clamp(angle / 92, 0, 1);
        var m = new Matrix();
        m.Rotate(148 + (1 - extension) * 9);
        m.Scale(0.52f + 0.53f * extension, 0.60f + 0.57f * extension);
        m.Translate(-123, -120);
        return m;
    }

    private void DrawWing(Graphics g, int side, float angle)
    {
        var state = g.Save();
        using var root = WingTransform(side, angle);
        g.MultiplyTransform(root);
        if (angle > 1)
        {
            var outer = g.Save();
            using var elbow = FanTransform(angle);
            g.MultiplyTransform(elbow);
            fan.Draw(g);
            g.Restore(outer);
        }
        folded.Draw(g, -131, -128);
        g.DrawImage(button, -6, -6, button.Width, button.Height);
        g.Restore(state);
    }

    public static PointF Tip(PetFrame frame, int side)
    {
        var pose = frame.Front!.Value;
        float angle = side < 0 ? pose.Left : pose.Right;
        using var root = WingTransform(side, angle);
        using var elbow = FanTransform(angle);
        Span<PointF> tip = stackalloc PointF[] { new(149, 62) };
        elbow.TransformPoints(tip);
        root.TransformPoints(tip);
        return SpriteSheet.BodyPoint(frame, tip[0]);
    }

    public void Dispose()
    {
        body.Dispose();
        folded.Dispose();
        fan.Dispose();
        foot.Dispose();
        button.Dispose();
        foreach (var head in heads.Values) head.Dispose();
    }
}
