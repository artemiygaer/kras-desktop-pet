using System.Drawing.Drawing2D;
using System.Text.Json;
using Kras;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void CheckWalk(GroundWalk walk)
{
    Check(walk.Position(0) == walk.Origin && walk.Position(walk.Duration) == walk.Destination, "Walk endpoints");
    int direction = Math.Sign(walk.Destination.X - walk.Origin.X);
    double? near = null, far = null;
    for (double t = 0; t < walk.Duration; t += 1.0 / 120)
    {
        var pose = walk.Frame(t).Side!.Value;
        var position = walk.Position(t);
        Check(position.Y == walk.Origin.Y, "Ground changed");
        Check(Math.Abs(Math.Max(pose.Near.Y, pose.Far.Y) - 201) < 0.01, "Lost ground contact");
        CheckFoot(pose.Near, ref near);
        CheckFoot(pose.Far, ref far);

        void CheckFoot(Foot foot, ref double? last)
        {
            double x = position.X + direction * walk.Scale * (foot.X - 96);
            if (foot.Y < 200.99f) last = null;
            else
            {
                Check(last is null || Math.Abs(x - last.Value) < 0.01, "Foot slipped during stance");
                last ??= x;
            }
        }
    }
}

using var sprites = new SpriteSheet();
using var buffer = new Bitmap(400, 420);
using var g = Graphics.FromImage(buffer);
g.SmoothingMode = SmoothingMode.AntiAlias;
g.PixelOffsetMode = PixelOffsetMode.Half;
int frames = 0;
void Render(PetFrame frame, float scale)
{
    g.Clear(Color.Transparent);
    g.ResetTransform();
    g.ScaleTransform(scale, scale);
    g.TranslateTransform(48, 48);
    sprites.Draw(g, frame);
    g.Flush();
    int right = (int)Math.Round(288 * scale) - 1, bottom = (int)Math.Round(304 * scale) - 1;
    for (int i = 0; i <= bottom; i++)
        Check(buffer.GetPixel(0, i).A == 0 && buffer.GetPixel(right, i).A == 0, "Horizontal clipping");
    for (int i = 0; i <= right; i++)
        Check(buffer.GetPixel(i, 0).A == 0 && buffer.GetPixel(i, bottom).A == 0, "Vertical clipping");
    frames++;
}

foreach (float scale in new[] { 0.7f, 1f, 1.3f })
foreach (int side in new[] { -1, 1 })
{
    var origin = new Point(-960, 310);
    var area = new Rectangle(-1920, 0, 1920, 1040);
    var size = new Size((int)Math.Round(192 * scale), (int)Math.Round(208 * scale));
    var cursor = new Point(origin.X + side * 650, 735);
    for (int attempt = 0; attempt < 50; attempt++)
    {
        var route = Flight.TryCreate(origin, area, size, 0, avoid: cursor);
        if (route is null) continue;
        var landing = new Rectangle(route.Destination, size);
        Check(area.Contains(landing) && !Rectangle.Inflate(landing, 55, 55).Contains(cursor), "Unsafe landing");
        Check(route.Style != FlightStyle.Somersault, "Unexpected automatic roll");
    }
    foreach (int span in new[] { 37, 96, 123, 145, 195 })
    {
        var to = origin with { X = origin.X + side * (int)Math.Round(scale * span) };
        var walk = new GroundWalk(origin, to, 0, 1.85, scale, Forage: true);
        CheckWalk(walk);
        if (span == 145)
            for (double t = 0; t <= walk.Duration; t += 0.08) Render(walk.Frame(t), scale);
    }
    foreach (FlightStyle style in Enum.GetValues<FlightStyle>())
    {
        var to = new Point(origin.X + side * 725, 425);
        var flight = new Flight(origin, to, 0, 2.6, 185, style, scale);
        Check(flight.Position(0) == origin && flight.Position(flight.Duration) == to, "Flight endpoints");
        Check(flight.Frame(0).Shadow == 1 && flight.Frame(flight.Duration).Shadow == 1, "Landing shadow");
        int x = origin.X;
        for (double t = 0; t <= flight.Duration; t += 0.06)
        {
            var p = flight.Position(t);
            Check((p.X - x) * side >= 0 && p.Y <= to.Y, "Reversal or overshoot");
            x = p.X;
            Render(flight.Frame(t), scale);
        }
    }
}
for (int i = 0; i < 16; i++)
    foreach (float blink in new[] { 0.48f, 1f, 0.36f })
        Render(new PetFrame(SpriteSheet.Look(i), Blink: blink), 1);
using var effects = new Bitmap(540, 338);
using var overlay = Graphics.FromImage(effects);
using var flame = new FlameEffect();
overlay.SmoothingMode = SmoothingMode.AntiAlias;
overlay.PixelOffsetMode = PixelOffsetMode.Half;
overlay.InterpolationMode = InterpolationMode.HighQualityBilinear;
overlay.TranslateTransform(174, 76);
// The ordinary 24 Hz sweep misses the last few milliseconds of the worm's disappearance.
foreach (float scale in new[] { 0.7f, 1f, 1.3f })
foreach (int side in new[] { -1, 1 })
{
    var worm = new Performance(Act.Worm, 0, side, true);
    var state = overlay.Save();
    overlay.ResetTransform();
    overlay.ScaleTransform(scale, scale);
    overlay.TranslateTransform(174, 76);
    worm.DrawEffect(overlay, 3.637859265780011, flame);
    for (int i = 0; i <= 400; i++)
        worm.DrawEffect(overlay, 3.60 + i * 0.0001, flame);
    overlay.Restore(state);
}
var nap = new Performance(Act.Doze, 0, 1, true);
Check(double.IsPositiveInfinity(nap.Duration), "An idle nap should wait for input");
Check(!nap.IsSleeping(0) && nap.IsSleeping(3600), "Idle sleep cadence");
var manualNap = new Performance(Act.Doze, 0, 1, false);
Check(!manualNap.IsSleeping(manualNap.Duration - 0.1), "Restore wake cadence");
for (int direction = 0; direction < 16; direction++)
    Render(new PetFrame(new Pose(0, 0, direction)), 1);
foreach (double time in new[] { 0.1, 0.48, 1.21, 86.0 })
{
    var waking = Performance.WakeFrom(nap, time);
    var first = waking.Frame(time - waking.Started);
    Check(time >= 0.67 || first.Pose != new Pose(5, 5), "Interrupted nod jumped into deep sleep");
    Render(first, 1);
}
foreach (float swing in new[] { -1f, 0f, 1f })
{
    var landing = new Performance(Act.Landing, 0, 1, false) { ReleaseSwing = swing };
    Check(landing.Frame(0) == Performance.LandingFrame(0, swing), "Release discontinuity");
    Check(landing.Frame(landing.Duration) is { Y: 0, Tilt: 0, Shadow: 1 }, "Landing did not settle");
    Render(landing.Frame(0), 1.3f);
}
foreach (Act action in Enum.GetValues<Act>())
foreach (int side in new[] { -1, 1 })
{
    var scene = new Performance(action, 0, side, false);
    Check(double.IsFinite(scene.Duration) && scene.Duration > 0, "Invalid duration");
    foreach (var cue in scene.SoundCues)
    {
        Check(cue > 0 && cue < scene.Duration, "Sound cue outside scene");
        if (action == Act.Beak)
            Check(scene.Frame(cue).Beak == 0 && scene.Frame(cue - 0.07).Beak > 0.9f, "Late beak click");
        else
        {
            var contact = Performance.Mouth(scene.Frame(cue));
            Check(side * (contact.X - Performance.Mouth(scene.Frame(cue - 0.06)).X) > 5, "Missed strike");
        }
    }

    int samples = (int)Math.Ceiling(scene.Duration * 24);
    for (int i = 0; i <= samples; i++)
    {
        double t = i * scene.Duration / samples;
        var frame = scene.Frame(t);
        if (action == Act.Dance && frame.Front is { } dance && Math.Abs(dance.Kick) > 0.8f)
            Check(frame.Y == 0 && dance.Kick * frame.Lean < 0, "Weight on lifted foot");
        if (action == Act.Wave && t is > 0.45 and < 1)
            Check(frame.Front is { } wave && (wave.Right - wave.Left) * side > 70, "Waving on wrong side");
        Check(frame.Shadow is >= 0 and <= 1 && frame.Blink is >= 0 and <= 1, "Invalid opacity");
        try
        {
            Render(frame, 0.7f);
            Render(frame, 1);
            Render(frame, 1.3f);
            overlay.Clear(Color.Transparent);
            scene.DrawEffect(overlay, t, flame);
            overlay.Flush();
            var region = scene.OverlayBounds ?? new Rectangle(-174, -76, 540, 338);
            region.Offset(174, 76);
            for (int x = region.Left; x < region.Right; x++)
                Check(effects.GetPixel(x, region.Top).A == 0 && effects.GetPixel(x, region.Bottom - 1).A == 0, "Effect clipped vertically");
            for (int y = region.Top; y < region.Bottom; y++)
                Check(effects.GetPixel(region.Left, y).A == 0 && effects.GetPixel(region.Right - 1, y).A == 0, "Effect clipped horizontally");
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"{action} facing {side} at {t:F3}s", error);
        }
    }
}
var old = JsonSerializer.Deserialize<PetSettings>("""{"Quiet":true,"Size":1}""");
Check(old is { Quiet: true, Stay: false, Size: PetSize.Small }, "Old settings");
Console.WriteLine($"Passed walk, flight, gaze, settings and {Enum.GetValues<Act>().Length} scene checks. Rendered {frames} frames.");
