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
var pet = new Performance(Act.Pet, 0, 1, false);
for (double t = 0; t < pet.Duration; t += 0.03)
{
    Render(pet.Frame(t), 1);
    pet.DrawEffect(g, t);
}
var old = JsonSerializer.Deserialize<PetSettings>("""{"Quiet":true,"Size":1}""");
Check(old is { Quiet: true, Stay: false, Size: PetSize.Small }, "Old settings");
Console.WriteLine($"Passed walk, flight, gaze, interaction and settings checks. Rendered {frames} frames.");
