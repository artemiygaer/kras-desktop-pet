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
    private const int Padding = 25, EffectX = 174, EffectY = 76;
    private static readonly Point Face = new(97, 77);
    private static readonly Size PetSize = new(SpriteSheet.Width + Padding * 2, SpriteSheet.Height + Padding * 2);
    private static readonly Rectangle VisibleBird = new(34, 3, 125, 202);
    private static readonly (Act Act, string Label)[] MenuActs =
    [
        (Act.Beak, "Щёлкнуть клювом"), (Act.Flame, "Выпустить пламя"), (Act.Knock, "Постучать по экрану"),
        (Act.Wave, "Помахать крылом"), (Act.Jump, "Подпрыгнуть"), (Act.Scarf, "Поправить шарф"),
        (Act.Doze, "Вздремнуть"), (Act.Dance, "Потанцевать"), (Act.Curious, "Полюбопытствовать")
    ];
    private static readonly Act[] Spontaneous =
        [Act.Beak, Act.Wave, Act.Scarf, Act.Jump, Act.Beak, Act.Curious, Act.Dance, Act.Flame, Act.Beak];

    private readonly SpriteSheet sprites = new();
    private readonly LayeredWindow pet = new("Крас — питомец рабочего стола", PetSize);
    private readonly LayeredWindow effects = new("Крас — эффекты", new Size(540, 338), passThrough: true);
    private readonly ReadingWatcher reading = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 25 };
    private readonly ContextMenuStrip menu = new();
    private readonly NotifyIcon tray = new();
    private readonly ToolStripMenuItem quietItem = new("Тихий режим");
    private readonly ToolStripMenuItem actionsItem = new("Показать анимацию");
    private readonly ClickSound sound = new();
    private readonly Icon icon;

    private Point position, grabOffset, grabCursor;
    private Point? drawnPosition;
    private PetFrame? drawnFrame;
    private Performance? performance;
    private Act? lastAutomatic;
    private bool quiet, dragging, farGaze, dozed, playedFirst, playedSecond;
    private bool disposing;
    private int direction;
    private double angle, blinkAt, nextActAt, nextReadingSample, idleSeconds, lastTick;

    public DesktopPet()
    {
        using var iconStream = SpriteSheet.Resource("Kras.Icon");
        using var embeddedIcon = new Icon(iconStream, 32, 32);
        icon = (Icon)embeddedIcon.Clone();

        var settings = PetSettings.Load();
        position = FitOnScreen(settings.Position ?? InitialPosition());
        quiet = settings.Quiet;

        quietItem.Click += (_, _) => ToggleQuiet();
        foreach (var (act, label) in MenuActs)
            actionsItem.DropDownItems.Add(label, null, (_, _) => Start(act, Time));
        menu.Items.Add(quietItem);
        menu.Items.Add(actionsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Вернуть в правый угол", null, (_, _) =>
        {
            position = InitialPosition();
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
        timer.Tick += (_, _) => Tick();
        blinkAt = 3.2;
        nextActAt = 14;
        Redraw(new PetFrame(new Pose(0, 0)));
        timer.Start();
    }

    private double Time => clock.Elapsed.TotalSeconds;

    private void Tick()
    {
        var now = Time;
        var dt = Math.Clamp(now - lastTick, 0.002, 0.1);
        lastTick = now;
        var cursor = Cursor.Position;

        if (dragging)
        {
            MoveWithMouse(cursor);
            if ((Native.GetAsyncKeyState(0x01) & 0x8000) == 0) Release();
        }

        if (now >= nextReadingSample)
        {
            nextReadingSample = now + 0.9;
            idleSeconds = ReadingWatcher.InputIdleSeconds();
            if (idleSeconds < 6) dozed = false;
            if (!dragging) position = FitOnScreen(position);
            if (!quiet) reading.Sample(now, idleSeconds);
        }

        if (performance is { } finished && now - finished.Started >= finished.Duration)
        {
            performance = null;
            effects.Hide();
        }

        if (!quiet && !dragging && performance is null && !menu.Visible)
            PickAction(now);

        var gaze = TrackMouse(cursor, dt, now);
        if (performance is not { } act)
        {
            Redraw(gaze);
            return;
        }

        double elapsed = now - act.Started;
        Redraw(act.Frame(elapsed));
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

        if (act.Act is Act.Beak or Act.Wave or Act.Scarf)
            return;

        effects.Paint(new Point(position.X - EffectX, position.Y - EffectY), graphics =>
        {
            graphics.TranslateTransform(EffectX, EffectY);
            act.DrawEffect(graphics, elapsed);
        });
    }

    private void PickAction(double now)
    {
        if (reading.Ready(now))
        {
            reading.MarkKnock(now);
            Start(Act.Knock, now);
        }
        else if (idleSeconds >= 70 && !dozed)
        {
            dozed = true;
            Start(Act.Doze, now);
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

    private void Start(Act act, double now)
    {
        if (quiet || dragging) return;
        effects.Hide();
        sound.Stop();
        playedFirst = playedSecond = false;
        performance = new Performance(act, now, DirectionForEffect());
        nextActAt = now + Random.Shared.Next(29, 59);
    }

    private int DirectionForEffect()
    {
        var anchor = position.X + Face.X;
        var area = Screen.FromPoint(new Point(anchor, position.Y + Face.Y)).Bounds;
        var mouse = Cursor.Position.X;
        if (area.Right - anchor < 155) return -1;
        if (anchor - area.Left < 155) return 1;
        return mouse < anchor ? -1 : 1;
    }

    private PetFrame TrackMouse(Point cursor, double dt, double now)
    {
        var dx = cursor.X - position.X - Face.X;
        var dy = cursor.Y - position.Y - Face.Y;
        var distance = Math.Sqrt((double)dx * dx + (double)dy * dy);
        farGaze = distance >= (farGaze ? 114 : 150);

        if (distance > 10)
        {
            var target = Math.Atan2(dx, -dy);
            var difference = Math.IEEERemainder(target - angle, Math.Tau);
            angle = Math.IEEERemainder(angle + difference * (1 - Math.Exp(-dt * 19)), Math.Tau);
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
        return new PetFrame(distance < 11 ? new Pose(0, 0) : new Pose(0, 0, direction));
    }

    private void Redraw(PetFrame frame)
    {
        if (drawnPosition == position && drawnFrame == frame) return;
        pet.Paint(new Point(position.X - Padding, position.Y - Padding), graphics =>
        {
            graphics.TranslateTransform(Padding + frame.X, Padding + frame.Y);
            graphics.DrawImageUnscaled(sprites.Frame(frame.Pose), Point.Empty);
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
        performance = null;
        sound.Stop();
        effects.Hide();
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
        Save();
        if (Math.Abs(cursor.X - grabCursor.X) + Math.Abs(cursor.Y - grabCursor.Y) > 5)
            Start(Act.Landing, Time);
    }

    private static Point InitialPosition()
    {
        var area = (Screen.PrimaryScreen ?? Screen.FromPoint(Point.Empty)).WorkingArea;
        return new Point(area.Right - SpriteSheet.Width - 38, area.Bottom - SpriteSheet.Height - 26);
    }

    private static Point FitOnScreen(Point position)
    {
        var bird = new Rectangle(position.X + VisibleBird.X, position.Y + VisibleBird.Y,
            VisibleBird.Width, VisibleBird.Height);
        // Keep a saved position across multiple monitors as long as it is still reachable.
        foreach (var screen in Screen.AllScreens)
        {
            var visible = Rectangle.Intersect(screen.WorkingArea, bird);
            if (visible.Width >= 42 && visible.Height >= 56)
                return position;
        }

        var area = Screen.FromRectangle(bird).WorkingArea;
        return new Point(
            Math.Clamp(position.X, area.Left - VisibleBird.X, Math.Max(area.Left - VisibleBird.X, area.Right - VisibleBird.Right)),
            Math.Clamp(position.Y, area.Top - VisibleBird.Y, Math.Max(area.Top - VisibleBird.Y, area.Bottom - VisibleBird.Bottom)));
    }

    private void ToggleQuiet()
    {
        quiet = !quiet;
        performance = null;
        effects.Hide();
        sound.Stop();
        reading.Reset(Time);
        nextActAt = Time + 14;
        UpdateMenu();
        Save();
    }

    private void UpdateMenu()
    {
        quietItem.Checked = quiet;
        actionsItem.Enabled = !quiet;
    }

    private void Save() => new PetSettings(position, quiet).Save();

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
            effects.Dispose();
            pet.Dispose();
            sprites.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed record PetSettings(Point? Position, bool Quiet)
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