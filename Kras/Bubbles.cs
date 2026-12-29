using System.Drawing.Drawing2D;

namespace Kras;

internal sealed partial class Performance
{
    private static readonly (double Release, float Radius, double Life)[] Bubbles =
        [(0.65, 14, 1.53), (1.29, 22, 1.39), (2.03, 17, 1.16)];

    private PetFrame BubbleFrame(double t)
    {
        float blow = 0, inhale = 0, surprise = 0;
        foreach (var bubble in Bubbles)
        {
            double elapsed = t - bubble.Release;
            blow += Window(elapsed, -0.36, 0.15, 0.13, 0.16);
            inhale += Bump(elapsed, -0.47, 0.16);
            surprise += Bump(elapsed, bubble.Life + 0.08, 0.14);
        }
        float watch = Window(t, 2.04, 3.78, 0.88, 0.46);
        return ProfileFrame(10 * blow - 7 * inhale - 6 * surprise,
            0.051f * blow - 0.04f * inhale + 0.046f * surprise, -6 * blow - 17 * watch + 6 * surprise,
            0.8f * blow, 10 * blow + 13 * surprise, surprise);
    }

    private void DrawBubbles(Graphics g, double t)
    {
        for (int i = 0; i < Bubbles.Length; i++)
        {
            var (release, size, life) = Bubbles[i];
            double elapsed = t - release;
            if (elapsed < -0.32 || elapsed > life + 0.43) continue;
            // While inflating, the near edge stays pinned to the bill. A released bubble
            // drifts independently even as the bird inhales or turns to watch it.
            var origin = Mouth(BubbleFrame(Math.Min(t, release)));
            float radius = size * (float)Smooth((elapsed + 0.32) / 0.32);
            if (radius < 0.4f) continue;
            float u = (float)Math.Clamp(elapsed / life, 0, 1);
            float x = origin.X + Facing * (radius + u * (105 - 22 * i) + 10 * MathF.Sin(7 * u));
            float y = origin.Y + 3 - 10 * u - (100 - i * 18) * u * u;
            if (elapsed >= life)
            {
                DrawSparks(g, new(x, y), elapsed - life, 0.42, 9, radius * 2.3f);
                continue;
            }
            float wobble = 1 + 0.055f * MathF.Sin(14 * u) * (1 - u);
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(wobble, 1 / wobble);
            var box = new RectangleF(-radius, -radius, 2 * radius, 2 * radius);
            using var film = new LinearGradientBrush(box, Color.FromArgb(78, 137, 245, 255),
                Color.FromArgb(90, 249, 149, 212), 63f)
            {
                InterpolationColors = new ColorBlend
                {
                    Positions = [0, 0.36f, 0.69f, 1],
                    Colors = [Color.FromArgb(122, 147, 226, 255), Color.FromArgb(20, 162, 255, 242),
                        Color.FromArgb(33, 248, 188, 219), Color.FromArgb(163, 242, 165, 255)]
                }
            };
            using var edge = new Pen(Color.FromArgb(222, 186, 239, 255), 1.15f);
            using var gleam = new Pen(Color.FromArgb(250, 240, 255, 255), radius * 0.14f)
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.FillEllipse(film, box);
            g.DrawEllipse(edge, box);
            box.Inflate(-radius * 0.21f, -radius * 0.21f);
            g.DrawArc(gleam, box, 208, 38);
            g.DrawArc(gleam, box, 257, 3);
            gleam.Color = Color.FromArgb(214, 255, 218, 164);
            gleam.Width *= 0.53f;
            g.DrawArc(gleam, box, 32, 54);
            g.Restore(state);
        }
    }
}
