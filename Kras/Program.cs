using System.Diagnostics;
using System.Text.Json;

namespace Kras;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\Kras.DesktopPet", out var first);
        if (!first) return;

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try
        {
            using var pet = new DesktopPet();
            Application.Run(pet);
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "Крас", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

internal sealed class DesktopPet : ApplicationContext
{
    private const int Padding = 48, EffectX = 174, EffectY = 76;
    private const int LargePercent = 130;
    private const double MouseAttentionSeconds = 6, SleepAfter = 70;
    private static readonly Point Face = new(97, 77);
    private static readonly Size PetCanvas = new(SpriteSheet.Width + Padding * 2, SpriteSheet.Height + Padding * 2);
    private static readonly Size EffectsCanvas = new(540, 338);
    private static readonly Rectangle VisibleBird = new(34, 3, 125, 202);
    private static readonly (Act Act, string Label)[] MenuActs =
    [
        (Act.Beak, "Щёлкнуть клювом"), (Act.Flame, "Выпустить пламя"), (Act.Knock, "Постучать по экрану"),
        (Act.Wave, "Помахать крылом"), (Act.Jump, "Подпрыгнуть"), (Act.Scarf, "Поправить шарф"),
        (Act.Doze, "Вздремнуть"), (Act.Dance, "Потанцевать"), (Act.Curious, "Полюбопытствовать"),
        (Act.Ruffle, "Встряхнуть перья"), (Act.Sneeze, "Чихнуть"), (Act.Firefly, "Поймать светлячка")
    ];
    private static readonly Act[] Spontaneous =
        [Act.Beak, Act.Wave, Act.Scarf, Act.Jump, Act.Ruffle, Act.Curious, Act.Dance, Act.Flame, Act.Sneeze, Act.Beak];

    private readonly SpriteSheet sprites = new();
    private readonly LayeredWindow pet = new("Крас — питомец рабочего стола", ScaleSize(PetCanvas, LargePercent));
    private readonly LayeredWindow effects = new("Крас — эффекты", ScaleSize(EffectsCanvas, LargePercent), passThrough: true);
    private readonly ReadingWatcher reading = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 25 };
    private readonly ContextMenuStrip menu = new();
    private readonly NotifyIcon tray = new();
    private readonly ToolStripMenuItem quietItem = new("Тихий режим");
    private readonly ToolStripMenuItem actionsItem = new("Показать анимацию");
    private readonly ToolStripMenuItem sizeItem = new("Размер");
    private readonly ClickSound sound = new();
    private readonly FlameEffect flame = new();
    private readonly Icon icon;

    private Point position, grabOffset, grabCursor, lastCursor, idleTarget;
    private Point? drawnPosition;
    private PetFrame? drawnFrame;
    private Performance? performance;
    private Flight? flight;
    private Act? lastAutomatic;
    private PetSize petSize;
    private bool quiet, dragging, farGaze, physicalMouseMotion, playedFirst, playedSecond;
    private bool disposing;
    private int direction;
    private double angle, blinkAt, nextActAt, nextReadingSample, idleSeconds, lastTick;
    private double mouseMovedAt, nextLookAt, nextFireflyAt, nextFlightAt;

    public DesktopPet()
    {
        using var iconStream = SpriteSheet.Resource("Kras.Icon");
        using var embeddedIcon = new Icon(iconStream, 32, 32);
        icon = (Icon)embeddedIcon.Clone();

        var settings = PetSettings.Load();
        petSize = Enum.IsDefined(settings.Size) ? settings.Size : PetSize.Medium;
        position = FitOnScreen(settings.Position ?? InitialPosition());
        quiet = settings.Quiet;

        quietItem.Click += (_, _) => ToggleQuiet();
        foreach (var (act, label) in MenuActs)
            actionsItem.DropDownItems.Add(label, null, (_, _) => Start(act, Time));
        actionsItem.DropDownItems.Add("Перелететь на новое место", null, (_, _) => StartFlight(Time));
        actionsItem.DropDownItems.Add("Перелететь с кувырком", null, (_, _) => StartFlight(Time, FlightStyle.Somersault));
        actionsItem.DropDownItems.Add("Перелететь с нырком", null, (_, _) => StartFlight(Time, FlightStyle.Swoop));
        AddSizeOption(PetSize.Small, "Маленький (70%)");
        AddSizeOption(PetSize.Medium, "Средний (100%)");
        AddSizeOption(PetSize.Large, "Большой (130%)");
        menu.Items.Add(quietItem);
        menu.Items.Add(actionsItem);
        menu.Items.Add(sizeItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Вернуть в правый угол", null, (_, _) =>
        {
            StopAction();
            position = FitOnScreen(InitialPosition());
            nextLookAt = 0;
            ScheduleFlight(Time);
            Save();
        });
        menu.Items.Add("Выход", null, (_, _) => ExitThread());
        UpdateMenu();
        tray.Icon = icon;
        tray.Text = "Крас";
        tray.ContextMenuStrip = menu;
        tray.Visible = true;

        pet.Grabbed += Grab;
        pet.Released += Release;
        pet.MenuRequested += () => menu.Show(Cursor.Position);
        pet.MouseMotion += () => physicalMouseMotion = true;
        pet.ObserveMouseMotion();
        timer.Tick += (_, _) => Tick();
        blinkAt = 3.2;
        nextActAt = 14;
        lastCursor = Cursor.Position;
        mouseMovedAt = Time;
        nextFireflyAt = mouseMovedAt + 9;
        ScheduleFlight(Time);
        Redraw(new PetFrame(new Pose(0, 0)));
        timer.Start();
    }

    private double Time => clock.Elapsed.TotalSeconds;
    private int SizePercent => petSize switch { PetSize.Small => 70, PetSize.Large => LargePercent, _ => 100 };
    private Size SpriteFootprint => ScaleSize(SpriteSheet.Size, SizePercent);

    private int Scale(int length) => Scale(length, SizePercent);
    private Point Scale(Point offset) => new(Scale(offset.X), Scale(offset.Y));
    private static int Scale(int length, int percent) => (int)Math.Round(length * (percent / 100.0));
    private static Size ScaleSize(Size size, int percent) => new(Scale(size.Width, percent), Scale(size.Height, percent));

    private void Tick()
    {
        var now = Time;
        var dt = Math.Clamp(now - lastTick, 0.002, 0.1);
        lastTick = now;
        var cursor = Cursor.Position;
        // Moving the layered window can generate synthetic cursor updates. Raw motion keeps real input during flight.
        if (cursor != lastCursor && (flight is null || physicalMouseMotion))
        {
            lastCursor = cursor;
            mouseMovedAt = now;
            nextLookAt = 0;
            nextFireflyAt = now + 9;
        }
        physicalMouseMotion = false;
        var mouseIdleFor = now - mouseMovedAt;
        var mouseIdle = mouseIdleFor >= MouseAttentionSeconds;

        if (dragging)
        {
            MoveWithMouse(cursor);
            if ((Native.GetAsyncKeyState(0x01) & 0x8000) == 0) Release();
        }

        if (now >= nextReadingSample)
        {
            nextReadingSample = now + 0.9;
            idleSeconds = ReadingWatcher.InputIdleSeconds();
            if (!dragging && flight is null) position = FitOnScreen(position);
            if (!quiet) reading.Sample(now, idleSeconds);
        }

        if (flight is { } activeFlight)
        {
            var flightElapsed = now - activeFlight.Started;
            if (flightElapsed < activeFlight.Duration)
            {
                position = activeFlight.Position(flightElapsed);
                Redraw(activeFlight.Frame(flightElapsed));
                return;
            }

            flight = null;
            position = FitOnScreen(activeFlight.Destination);
            nextLookAt = 0;
            ScheduleFlight(now);
            nextActAt = Math.Max(nextActAt, now + 2);
            Save();
        }

        if (mouseIdleFor >= SleepAfter && !dragging)
        {
            if (performance is not { Act: Act.Doze, Automatic: true })
            {
                StopAction();
                performance = new Performance(Act.Doze, now, 1, automatic: true);
            }
        }
        else if (performance is { Act: Act.Doze, Automatic: true })
        {
            StopAction();
            performance = new Performance(Act.Wake, now, 1, automatic: true);
            ScheduleFlight(now);
            nextActAt = now + 14;
        }
        else if (performance is { } finished && (now - finished.Started >= finished.Duration ||
            finished.Act == Act.Firefly && finished.Automatic && !mouseIdle))
            StopAction();

        if (!quiet && !dragging && performance is null && !menu.Visible)
            PickAction(now, mouseIdle, cursor);

        if (flight is not null) return;

        if (performance is not { } act)
        {
            Redraw(TrackGaze(cursor, mouseIdle && !dragging, dt, now));
            return;
        }

        double elapsed = now - act.Started;
        var frame = act.Frame(elapsed);
        Redraw(frame);
        switch (act.Act)
        {
            case Act.Beak:
                if (!playedFirst && elapsed >= 0.24) { playedFirst = true; sound.Play(false); }
                if (!playedSecond && elapsed >= 0.52) { playedSecond = true; sound.Play(false); }
                break;
            case Act.Knock:
                if (!playedFirst && elapsed >= 0.46) { playedFirst = true; sound.Play(true); }
                break;
        }

        if (quiet || act.Act is Act.Beak or Act.Wave or Act.Scarf or Act.Wake)
            return;

        var effectOffset = new Point(Scale(EffectX), Scale(EffectY));
        effects.Paint(position - new Size(effectOffset), ScaleSize(EffectsCanvas, SizePercent), graphics =>
        {
            graphics.TranslateTransform(effectOffset.X, effectOffset.Y);
            graphics.ScaleTransform(SizePercent / 100f, SizePercent / 100f);
            if (act.Act == Act.Flame)
                flame.Draw(graphics, elapsed, act.Facing, frame.X);
            else
                act.DrawEffect(graphics, elapsed);
        });
    }

    private void PickAction(double now, bool mouseIdle, Point cursor)
    {
        if (reading.Ready(now))
        {
            reading.MarkKnock(now);
            Start(Act.Knock, now);
        }
        else if (now >= nextFlightAt && (mouseIdle || !new Rectangle(position, SpriteFootprint).Contains(cursor)))
        {
            StartFlight(now);
        }
        else if (mouseIdle && now >= nextFireflyAt)
        {
            nextFireflyAt = now + Random.Shared.Next(22, 38);
            Start(Act.Firefly, now, automatic: true);
        }
        else if (now >= nextActAt && idleSeconds < 60)
        {
            Act next;
            do { next = Spontaneous[Random.Shared.Next(Spontaneous.Length)]; }
            while (next == lastAutomatic);
            lastAutomatic = next;
            Start(next, now);
        }
    }

    private void Start(Act act, double now, bool automatic = false)
    {
        if (quiet || dragging) return;
        var interruptedFlight = flight is not null;
        StopAction();
        if (interruptedFlight)
        {
            position = FitOnScreen(position);
            nextLookAt = 0;
            ScheduleFlight(now);
            Save();
        }
        playedFirst = playedSecond = false;
        performance = new Performance(act, now, DirectionForEffect(act, now - mouseMovedAt < MouseAttentionSeconds), automatic);
        nextActAt = now + Random.Shared.Next(29, 59);
    }

    private void StartFlight(double now, FlightStyle? style = null)
    {
        if (quiet || dragging || flight is not null) return;
        var footprint = SpriteFootprint;
        var area = Screen.FromRectangle(new Rectangle(position, footprint)).WorkingArea;
        var route = Flight.TryCreate(position, area, footprint, now, style);
        ScheduleFlight(now);
        if (route is null || now - mouseMovedAt + route.Duration >= SleepAfter) return;
        StopAction();
        flight = route;
    }

    private void ScheduleFlight(double now) => nextFlightAt = now + Random.Shared.Next(22, 35);

    private void StopAction()
    {
        performance = null;
        flight = null;
        effects.Hide();
        sound.Stop();
    }

    private int DirectionForEffect(Act act, bool mouseAttention)
    {
        var face = position + new Size(Scale(Face));
        var anchor = face.X;
        var area = Screen.FromPoint(face).Bounds;
        int left = anchor - area.Left, right = area.Right - anchor;
        int room = Scale(act == Act.Flame ? 215 : 155);
        if (Math.Min(left, right) < room) return left > right ? -1 : 1;
        return mouseAttention ? (Cursor.Position.X < anchor ? -1 : 1) : (direction > 8 ? -1 : 1);
    }

    private PetFrame TrackGaze(Point cursor, bool mouseIdle, double dt, double now)
    {
        var face = position + new Size(Scale(Face));
        var spot = mouseIdle ? (quiet ? face : IdleLook(face, now)) : cursor;
        var dx = spot.X - face.X;
        var dy = spot.Y - face.Y;
        var distance = Math.Sqrt((double)dx * dx + (double)dy * dy);
        farGaze = distance >= Scale(farGaze ? 114 : 150);

        if (distance > Scale(10))
        {
            var target = Math.Atan2(dx, -dy);
            var difference = Math.IEEERemainder(target - angle, Math.Tau);
            angle = Math.IEEERemainder(angle + difference * (1 - Math.Exp(-dt * (mouseIdle ? 9 : 19))), Math.Tau);
            if (Math.Abs(Math.IEEERemainder(angle - direction * Math.PI / 8, Math.Tau)) > Math.PI / 15)
                direction = ((int)Math.Round(angle * 8 / Math.PI) + 16) % 16;
        }

        if (now >= blinkAt)
        {
            int frame = (int)((now - blinkAt) / 0.072);
            if (frame < 4 && !dragging)
                return new PetFrame(new Pose(0, frame + 1));
            blinkAt = now + Random.Shared.NextDouble() * 4 + 5.5;
        }

        if (farGaze) return new PetFrame(SpriteSheet.Look(direction));
        return new PetFrame(distance < Scale(11) ? new Pose(0, 0) : new Pose(0, 0, direction));
    }

    private Point IdleLook(Point face, double now)
    {
        if (now < nextLookAt) return idleTarget;
        var area = Screen.FromPoint(face).WorkingArea;
        nextLookAt = now + 1.2 + Random.Shared.NextDouble() * 1.5;
        // Pick a spot on the current screen distinct from the last fixation and the parked cursor.
        Point best = face;
        var bestScore = double.NegativeInfinity;
        double angleToCursor = Math.Atan2(lastCursor.X - face.X, face.Y - lastCursor.Y);
        int radius = Scale(190);
        for (int i = 0; i < 8; i++)
        {
            var heading = i * Math.PI / 4;
            var candidate = new Point(
                Math.Clamp(face.X + (int)(radius * Math.Sin(heading)), area.Left, area.Right - 1),
                Math.Clamp(face.Y - (int)(radius * Math.Cos(heading)), area.Top, area.Bottom - 1));
            var distance = Math.Abs(candidate.X - face.X) + Math.Abs(candidate.Y - face.Y);
            if (distance < Scale(55)) continue;
            double angleToSpot = Math.Atan2(candidate.X - face.X, face.Y - candidate.Y);
            double cursorSeparation = Math.Abs(Math.IEEERemainder(angleToSpot - angleToCursor, Math.Tau));
            double gazeSeparation = Math.Abs(Math.IEEERemainder(angleToSpot - angle, Math.Tau));
            var score = Math.Min(1, cursorSeparation * 0.65) + Math.Min(1, gazeSeparation) + Random.Shared.NextDouble();
            if (cursorSeparation < Math.PI / 5 || score <= bestScore) continue;
            bestScore = score;
            best = candidate;
        }
        return idleTarget = best;
    }

    private void Redraw(PetFrame frame)
    {
        if (drawnPosition == position && drawnFrame == frame) return;
        var padding = Scale(Padding);
        pet.Paint(new Point(position.X - padding, position.Y - padding), ScaleSize(PetCanvas, SizePercent), graphics =>
        {
            graphics.TranslateTransform(padding, padding);
            graphics.ScaleTransform(SizePercent / 100f, SizePercent / 100f);
            graphics.TranslateTransform(frame.X, frame.Y);
            sprites.Draw(graphics, frame);
            Performance.DrawBeak(graphics, frame.Facing, frame.Beak);
        });
        drawnPosition = position;
        drawnFrame = frame;
    }

    private void Grab()
    {
        if (dragging) return;
        grabCursor = Cursor.Position;
        grabOffset = new Point(grabCursor.X - position.X, grabCursor.Y - position.Y);
        dragging = true;
        StopAction();
        Native.SetCapture(pet.Handle);
    }

    private void MoveWithMouse(Point cursor) =>
        position = new Point(cursor.X - grabOffset.X, cursor.Y - grabOffset.Y);

    private void Release()
    {
        if (!dragging) return;
        var cursor = Cursor.Position;
        if (Native.GetCapture() != pet.Handle && (Native.GetAsyncKeyState(0x01) & 0x8000) != 0)
            return;
        dragging = false;
        if (Native.GetCapture() == pet.Handle) Native.ReleaseCapture();
        MoveWithMouse(cursor);
        position = FitOnScreen(position);
        ScheduleFlight(Time);
        Save();
        if (Math.Abs(cursor.X - grabCursor.X) + Math.Abs(cursor.Y - grabCursor.Y) > 5)
            Start(Act.Landing, Time);
    }

    private Point InitialPosition()
    {
        var area = (Screen.PrimaryScreen ?? Screen.FromPoint(Point.Empty)).WorkingArea;
        var footprint = SpriteFootprint;
        return new Point(area.Right - footprint.Width - 38, area.Bottom - footprint.Height - 26);
    }

    private Point FitOnScreen(Point position)
    {
        var bounds = Rectangle.FromLTRB(Scale(VisibleBird.Left), Scale(VisibleBird.Top),
            Scale(VisibleBird.Right), Scale(VisibleBird.Bottom));
        var bird = bounds;
        bird.Offset(position);
        // Keep a saved position across multiple monitors as long as it is still reachable.
        foreach (var screen in Screen.AllScreens)
        {
            var visible = Rectangle.Intersect(screen.WorkingArea, bird);
            if (visible.Width >= Scale(42) && visible.Height >= Scale(56))
                return position;
        }

        var area = Screen.FromRectangle(bird).WorkingArea;
        return new Point(
            Math.Clamp(position.X, area.Left - bounds.Left, Math.Max(area.Left - bounds.Left, area.Right - bounds.Right)),
            Math.Clamp(position.Y, area.Top - bounds.Top, Math.Max(area.Top - bounds.Top, area.Bottom - bounds.Bottom)));
    }

    private void AddSizeOption(PetSize size, string label) =>
        sizeItem.DropDownItems.Add(new ToolStripMenuItem(label, null, (_, _) => ChangeSize(size)) { Tag = size });

    private void ChangeSize(PetSize size)
    {
        if (size == petSize || dragging) return;
        var feet = position + new Size(Scale(SpriteSheet.Feet));
        StopAction();
        petSize = size;
        position = FitOnScreen(feet - new Size(Scale(SpriteSheet.Feet)));
        drawnFrame = null;
        nextLookAt = 0;
        ScheduleFlight(Time);
        UpdateMenu();
        Save();
    }

    private void ToggleQuiet()
    {
        quiet = !quiet;
        StopAction();
        position = FitOnScreen(position);
        reading.Reset(Time);
        nextActAt = Time + 14;
        nextFireflyAt = Time + 9;
        ScheduleFlight(Time);
        UpdateMenu();
        Save();
    }

    private void UpdateMenu()
    {
        quietItem.Checked = quiet;
        actionsItem.Enabled = !quiet;
        foreach (ToolStripMenuItem option in sizeItem.DropDownItems)
            option.Checked = Equals(option.Tag, petSize);
    }

    private void Save() => new PetSettings(flight?.Origin ?? position, quiet, petSize).Save();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !this.disposing)
        {
            this.disposing = true;
            timer.Dispose();
            Save();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            sound.Dispose();
            flame.Dispose();
            effects.Dispose();
            pet.Dispose();
            sprites.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal enum PetSize { Medium, Small, Large }

internal sealed record PetSettings(Point? Position, bool Quiet, PetSize Size = PetSize.Medium)
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KrasDesktopPet", "settings.json");

    public static PetSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<PetSettings>(File.ReadAllText(FilePath)) ?? new(null, false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(null, false);
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var pending = FilePath + ".tmp";
            File.WriteAllText(pending, JsonSerializer.Serialize(this));
            File.Move(pending, FilePath, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The pet can still run when the current profile does not allow saving.
        }
    }
}

internal sealed class ReadingWatcher
{
    private static readonly HashSet<string> BrowserNames = new(StringComparer.OrdinalIgnoreCase)
        { "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "browser", "arc", "zen", "waterfox", "librewolf", "chromium" };

    private IntPtr foreground;
    private uint foregroundProcess;
    private double since, nextKnock;
    private bool browser;

    public void Sample(double now, double idle)
    {
        var active = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(active, out uint pid);
        if (active != foreground || pid != foregroundProcess)
        {
            foreground = active;
            foregroundProcess = pid;
            since = now;
            browser = IsBrowser(pid);
        }
        if (idle > 95) since = now;
    }

    public bool Ready(double now) => browser && now >= nextKnock && now - since >= 180;

    public void MarkKnock(double now) => nextKnock = now + 8 * 60;

    public void Reset(double now)
    {
        foreground = IntPtr.Zero;
        foregroundProcess = 0;
        since = now;
        browser = false;
    }

    public static double InputIdleSeconds()
    {
        var info = new Native.LastInputInfo { Size = 8 };
        return Native.GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Tick) / 1000.0 : 0;
    }

    private static bool IsBrowser(uint pid)
    {
        if (pid == 0) return false;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return BrowserNames.Contains(process.ProcessName);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
