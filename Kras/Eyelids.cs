using System.Drawing.Drawing2D;

namespace Kras;

internal static class Eyelids
{
    // The sixteen head turns have different eye sockets. Preserve the current profile during a blink.
    private readonly record struct Eye(float X, float Y, float RadiusX, float RadiusY, float Tilt = 0);
    private static readonly (Eye Main, Eye Other)[] Sockets =
    [
        (new(78, 53, 12, 8, -38), new(119, 53, 11, 8, 39)),
        (new(84, 53, 13, 10, -31), new(122, 50, 9, 6, 43)),
        (new(97, 57, 14, 13), default),
        (new(106, 64, 13, 13), default),
        (new(111, 71, 13, 13), default),
        (new(108, 83, 12, 12), new(136, 75, 2, 6)),
        (new(101, 92, 12, 10, 12), new(135, 85, 5, 11, 17)),
        (new(94, 100, 13, 9, 22), new(131, 93, 5, 12, 32)),
        (new(73, 96, 14, 7, 37), new(118, 96, 14, 7, -37)),
        (new(109, 95, 13, 8, -36), new(66, 94, 12, 6, 46)),
        (new(102, 91, 13, 10, -28), new(60, 89, 11, 6, 52)),
        (new(84, 86, 13, 11, 20), new(53, 81, 3, 7, -12)),
        (new(76, 78, 13, 13), default),
        (new(85, 70, 14, 12, 15), default),
        (new(92, 64, 14, 12, 12), default),
        (new(101, 56, 14, 11, 28), new(65, 50, 8, 4, -50))
    ];

    public static void Draw(Graphics g, Bitmap closed, Pose pose, float closure)
    {
        var (main, other) = Sockets[(pose.Row - 9) * 8 + pose.Column];
        using var paint = new TextureBrush(closed);
        DrawEye(g, paint, main, closure);
        if (other != default) DrawEye(g, paint, other, closure);
    }

    private static void DrawEye(Graphics g, Brush paint, Eye eye, float closure)
    {
        var state = g.Save();
        g.TranslateTransform(eye.X, eye.Y);
        g.RotateTransform(eye.Tilt + 8);
        // Use the painted eyelid from the closed frame of the original frontal blink.
        g.ScaleTransform(eye.RadiusX / 12, eye.RadiusY / 12);
        g.TranslateTransform(-77, -75);
        using var lid = new GraphicsPath();
        float degrees = MathF.Acos(1 - 2 * closure) * 180 / MathF.PI;
        lid.AddArc(65, 63, 24, 24, 270 - degrees, 2 * degrees);
        lid.CloseFigure();
        g.FillPath(paint, lid);
        if (closure < 1)
        {
            using var seam = new Pen(Color.FromArgb(62, 16, 11), 1.65f);
            float y = 63 + 24 * closure;
            g.DrawBezier(seam, 65, y, 72, y + 3, 82, y + 3, 89, y);
        }
        g.Restore(state);
    }
}
