using System.Diagnostics;
using System.Runtime.InteropServices;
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
            LogError(error);
            MessageBox.Show(error.Message, "Крас", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal static void LogError(Exception error, Act? scene = null)
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KrasDesktopPet");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "last-error.log"),
                $"{DateTimeOffset.Now:O} Kras {Application.ProductVersion} {scene}\n{error}");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // A read-only profile should not prevent recovery.
        }
    }
}

internal sealed class DesktopPet : ApplicationContext
{
    private const int Padding = 48, EffectX = 174, EffectY = 76;
    private const int LargePercent = 130;
    private const double MouseAttentionSeconds = 6, SleepAfter = 70;
    private const double TurnTime = 0.27;
    private static readonly Point Face = new(97, 77);
    private static readonly Size PetCanvas = new(SpriteSheet.Width + Padding * 2, SpriteSheet.Height + Padding * 2);
    private static readonly Size EffectsCanvas = new(540, 338);
    private static readonly Rectangle FullOverlay = new(new Point(-EffectX, -EffectY), EffectsCanvas);
    private static readonly Rectangle VisibleBird = new(34, 3, 125, 202);
    private static readonly (Act Act, string Label)[] MenuActs =
    [
        (Act.Beak, "Щёлкнуть клювом"), (Act.Flame, "Выпустить пламя"), (Act.Knock, "Постучать по экрану"),
        (Act.Wave, "Помахать крылом"), (Act.Jump, "Подпрыгнуть"), (Act.Scarf, "Поправить шарф"),
        (Act.Doze, "Вздремнуть"), (Act.Dance, "Потанцевать"), (Act.Curious, "Полюбопытствовать"),
        (Act.Ruffle, "Встряхнуть перья"), (Act.Sneeze, "Чихнуть"), (Act.Firefly, "Поймать светлячка"),
        (Act.Pet, "Погладить"), (Act.Stretch, "Потянуться"),
        (Act.Bubbles, "Пустить мыльные пузыри"), (Act.Snowflake, "Поймать снежинку")
    ];
    private static readonly Act[] Spontaneous =
        [Act.Beak, Act.Wave, Act.Scarf, Act.Jump, Act.Ruffle, Act.Curious, Act.Dance, Act.Flame, Act.Sneeze,
            Act.Stretch, Act.Bubbles, Act.Snowflake];

    private readonly SpriteSheet sprites = new();
    private readonly LayeredWindow shadow = new("Крас — тень", ScaleSize(SpriteSheet.ShadowSize, LargePercent), passThrough: true);
    private readonly LayeredWindow pet = new("Крас — питомец рабочего стола", ScaleSize(PetCanvas, LargePercent));
    private readonly LayeredWindow effects = new("Крас — эффекты", ScaleSize(EffectsCanvas, LargePercent), passThrough: true);
    private readonly ReadingWatcher reading = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 30 };
    private readonly ContextMenuStrip menu = new();
    private readonly NotifyIcon tray = new();
    private readonly ToolStripMenuItem quietItem = new("Тихий режим");
    private readonly ToolStripMenuItem stayItem = new("Оставаться на месте");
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
    private GroundWalk? walk;
    private Act? lastAutomatic;
    private PetSize petSize;
    private bool quiet, stay, dragging, lifted, farGaze, physicalMouseMotion;
    private float swing;
    private Point previousDrag;
    private bool disposing, overlayFailed;
    private int direction, nextSound;
    private double angle, blinkAt, nextActAt, nextReadingSample, idleSeconds, lastTick;
    private double mouseMovedAt, nextLookAt, lookStartedAt, nextFireflyAt, nextFlightAt;

    public DesktopPet()
    {
        using var iconStream = SpriteSheet.Resource("Kras.Icon");
        using var embeddedIcon = new Icon(iconStream, 32, 32);
        icon = (Icon)embeddedIcon.Clone();

        var settings = PetSettings.Load();
        petSize = Enum.IsDefined(settings.Size) ? settings.Size : PetSize.Medium;
        position = FitOnScreen(settings.Position ?? InitialPosition());
        quiet = settings.Quiet;
        stay = settings.Stay;

        quietItem.Click += (_, _) => ToggleQuiet();
        stayItem.Click += (_, _) =>
        {
            stay = !stay;
            if (stay && Moving)
            {
                StopAction();
                position = FitOnScreen(position);
            }
            ScheduleFlight(Time);
            UpdateMenu();
            Save();
        };
        foreach (var (act, label) in MenuActs)
            actionsItem.DropDownItems.Add(label, null, (_, _) => Start(act, Time));
        actionsItem.DropDownItems.Add("Перелететь на новое место", null, (_, _) => StartFlight(Time));
        actionsItem.DropDownItems.Add("Перелететь с кувырком", null, (_, _) => StartFlight(Time, FlightStyle.Somersault));
        actionsItem.DropDownItems.Add("Перелететь с нырком", null, (_, _) => StartFlight(Time, FlightStyle.Swoop));
        actionsItem.DropDownItems.Add("Прогуляться", null, (_, _) => StartWalk(Time, forage: false));
        actionsItem.DropDownItems.Add("Поискать зёрнышки", null, (_, _) => StartWalk(Time, forage: true));
        actionsItem.DropDownItems.Add("Достать червячка", null, (_, _) => Start(Act.Worm, Time));
        actionsItem.DropDownItems.Add("Взмахнуть сияющими крыльями", null, (_, _) => Start(Act.WingGlow, Time));
        AddSizeOption(PetSize.Small, "Маленький (70%)");
        AddSizeOption(PetSize.Medium, "Средний (100%)");
        AddSizeOption(PetSize.Large, "Большой (130%)");
        menu.Items.Add(quietItem);
        menu.Items.Add(stayItem);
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
    private bool Moving => flight is not null || walk is not null;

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
        // Moving the layered window can generate synthetic cursor updates. Raw motion keeps real input during travel.
        if (cursor != lastCursor && (!Moving || physicalMouseMotion))
        {
            lastCursor = cursor;
            mouseMovedAt = now;
            nextLookAt = 0;
            nextFireflyAt = now + 9;
        }
        physicalMouseMotion = false;
        var mouseIdleFor = now - mouseMovedAt;
        var mouseIdle = mouseIdleFor >= MouseAttentionSeconds;
        // Raw input is only needed to disambiguate cursor updates generated by travel.
        pet.ObserveMouseMotion(Moving);
        timer.Interval = NextInterval(now, mouseIdleFor);

        if (dragging)
        {
            MoveWithMouse(cursor);
            float speed = Math.Clamp((cursor.X - previousDrag.X) / (float)(dt * Scale(1050)), -1, 1);
            swing += (speed - swing) * (float)(1 - Math.Exp(-dt * 10));
            previousDrag = cursor;
            if ((Native.GetAsyncKeyState(0x01) & 0x8000) == 0) Release();
        }

        if (now >= nextReadingSample)
        {
            nextReadingSample = now + 0.9;
            idleSeconds = ReadingWatcher.InputIdleSeconds();
            if (!dragging && !Moving) position = FitOnScreen(position);
            if (!quiet) reading.Sample(now, idleSeconds);
        }

        if (flight is { } activeFlight)
        {
            var flightElapsed = now - activeFlight.Started;
            if (flightElapsed < 0)
            {
                TurnTo(Math.Sign(activeFlight.Destination.X - position.X), dt, now);
                return;
            }
            if (flightElapsed < activeFlight.Duration)
            {
                position = activeFlight.Position(flightElapsed);
                Redraw(activeFlight.Frame(flightElapsed));
                return;
            }

            flight = null;
            FinishMove(activeFlight.Destination, now);
        }

        if (walk is { } activeWalk)
        {
            double elapsedWalk = now - activeWalk.Started;
            if (elapsedWalk < 0)
            {
                TurnTo(Math.Sign(activeWalk.Destination.X - position.X), dt, now);
                return;
            }
            if (elapsedWalk < activeWalk.Duration)
            {
                position = activeWalk.Position(elapsedWalk);
                Redraw(activeWalk.Frame(elapsedWalk));
                if (activeWalk.Forage && elapsedWalk >= activeWalk.TravelTime - 0.65)
                    PaintEffect(g => activeWalk.DrawEffect(g, elapsedWalk, position, SizePercent / 100.0));
                return;
            }

            walk = null;
            FinishMove(activeWalk.Destination, now);
        }

        if (performance is { } finished && now - finished.Started >= finished.Duration)
        {
            if (drawnFrame is { Pose.Row: 9 or 10 } last)
            {
                direction = (last.Pose.Row - 9) * 8 + last.Pose.Column;
                angle = direction * Math.PI / 8;
            }
            blinkAt = Math.Max(blinkAt, now + 0.55);
            StopAction();
        }
        if (mouseIdleFor >= SleepAfter && !dragging && performance is null)
            performance = new Performance(Act.Doze, now, 1, automatic: true);
        else if (mouseIdleFor < SleepAfter && performance is { Act: Act.Doze, Automatic: true } nap)
        {
            StopAction();
            performance = Performance.WakeFrom(nap, now);
            ScheduleFlight(now);
            nextActAt = now + 14;
        }

        if (!quiet && !dragging && performance is null && !menu.Visible)
            PickAction(now, mouseIdle, cursor);

        if (Moving) return;

        if (performance is not { } act)
        {
            if (dragging && lifted && !quiet)
            {
                Redraw(Performance.LandingFrame(0, swing));
                return;
            }
            var gaze = TrackGaze(cursor, mouseIdle && !dragging, dt, now);
            if (!quiet && !dragging)
            {
                double breath = Math.Cos(now * Math.Tau / 3.2);
                gaze = gaze with { Lean = (float)Math.Round(Math.Sin(angle) * (4.5 + breath)),
                    Compression = (float)(Math.Round(3 * (1 - breath)) * 0.004) };
            }
            Redraw(gaze);
            return;
        }

        if (now < act.Started && Performance.StartsInProfile(act.Act))
        {
            TurnTo(act.Facing, dt, now);
            return;
        }
        double elapsed = Math.Max(0, now - act.Started);
        var frame = act.Frame(elapsed);
        if (quiet && act.Act == Act.Wake) frame = frame with { Front = null };
        Redraw(frame);
        var cues = act.SoundCues;
        if (nextSound < cues.Length && elapsed >= cues[nextSound])
        {
            nextSound++;
            sound.Play(act.Act != Act.Beak);
        }

        if (quiet || overlayFailed || !act.HasOverlay(elapsed))
        {
            effects.Hide();
            return;
        }

        try
        {
            PaintEffect(graphics => act.DrawEffect(graphics, elapsed, flame), act.OverlayBounds);
        }
        catch (ExternalException error) when (error.ErrorCode == unchecked((int)0x8000FFFF))
        {
            // GDI+ rejected an effect. Suppress only this overlay, not the pet or future scenes.
            Program.LogError(error, act.Act);
            effects.Hide();
            overlayFailed = true;
        }
    }

    private int NextInterval(double now, double mouseIdleFor)
    {
        if (Moving || dragging) return 15;
        if (performance is { } scene)
        {
            if (scene.IsSleeping(now - scene.Started))
                return quiet ? 140 : 90;
            return 15;
        }
        if (mouseIdleFor < 0.35 || Math.Abs(now - blinkAt) < 0.27) return 30;
        if (!quiet && (now - lookStartedAt < 0.45 || Math.Abs(now - nextLookAt) < 0.08)) return 30;
        return quiet ? 120 : 65;
    }

    private void PaintEffect(Action<Graphics> draw, Rectangle? bounds = null)
    {
        var area = bounds ?? FullOverlay;
        var offset = Scale(area.Location);
        effects.Paint(position + new Size(offset), ScaleSize(area.Size, SizePercent), graphics =>
        {
            graphics.TranslateTransform(-offset.X, -offset.Y);
            graphics.ScaleTransform(SizePercent / 100f, SizePercent / 100f);
            draw(graphics);
        });
    }

    private void PickAction(double now, bool mouseIdle, Point cursor)
    {
        bool canMove = !stay && !new Rectangle(position, SpriteFootprint).Contains(cursor);
        if (reading.Ready(now))
        {
            reading.MarkKnock(now);
            Start(Act.Knock, now);
        }
        else if (canMove && now >= nextFlightAt)
        {
            StartFlight(now, automatic: true);
        }
        else if (mouseIdle && now >= nextFireflyAt)
        {
            nextFireflyAt = now + Random.Shared.Next(22, 38);
            Start(Act.Firefly, now, automatic: true);
        }
        else if (now >= nextActAt && idleSeconds < 60)
        {
            int choice = Random.Shared.Next(6);
            if (canMove && choice < 2 && StartWalk(now, forage: choice == 1)) return;
            if (choice == 2)
            {
                Start(Random.Shared.Next(2) == 0 ? Act.WingGlow : Act.Worm, now);
                return;
            }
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
        var interruptedMove = Moving;
        StopAction();
        if (interruptedMove) FinishMove(position, now);
        nextSound = 0;
        int facing = DirectionForEffect(act, now - mouseMovedAt < MouseAttentionSeconds);
        bool turn = Performance.StartsInProfile(act) && drawnFrame?.Pose != SpriteSheet.FlightPose(facing);
        performance = new Performance(act, turn ? now + TurnTime : now, facing, automatic) { ReleaseSwing = swing };
        nextActAt = now + Random.Shared.Next(29, 59);
    }

    private void StartFlight(double now, FlightStyle? style = null, bool automatic = false)
    {
        if (quiet || dragging || Moving) return;
        var footprint = SpriteFootprint;
        var area = Screen.FromRectangle(new Rectangle(position, footprint)).WorkingArea;
        var route = Flight.TryCreate(position, area, footprint, now + TurnTime, style, automatic ? Cursor.Position : null);
        ScheduleFlight(now);
        if (route is null || route.Started - mouseMovedAt + route.Duration >= SleepAfter) return;
        StopAction();
        flight = route;
    }

    private bool StartWalk(double now, bool forage)
    {
        if (quiet || dragging || Moving) return false;
        var footprint = SpriteFootprint;
        var area = Screen.FromRectangle(new Rectangle(position, footprint)).WorkingArea;
        var route = GroundWalk.TryCreate(position, area, footprint, now + TurnTime, forage);
        if (route is null || route.Started - mouseMovedAt + route.Duration >= SleepAfter) return false;
        StopAction();
        walk = route;
        nextActAt = now + Random.Shared.Next(24, 43);
        return true;
    }

    private void TurnTo(int facing, double dt, double now)
    {
        var target = position + new Size(Scale(Face));
        target.X += Scale(250) * facing;
        blinkAt = Math.Max(blinkAt, now + 0.5);
        Redraw(TrackGaze(target, false, dt, now));
    }

    private void FinishMove(Point destination, double now)
    {
        position = FitOnScreen(destination);
        effects.Hide();
        nextLookAt = 0;
        blinkAt = Math.Max(blinkAt, now + 0.65);
        ScheduleFlight(now);
        nextActAt = Math.Max(nextActAt, now + 2);
        Save();
    }

    private void ScheduleFlight(double now) => nextFlightAt = now + Random.Shared.Next(45, 66);

    private void StopAction()
    {
        performance = null;
        overlayFailed = false;
        flight = null;
        walk = null;
        effects.Hide();
        sound.Stop();
    }

    private int DirectionForEffect(Act act, bool mouseAttention)
    {
        var face = position + new Size(Scale(Face));
        var anchor = face.X;
        var area = Screen.FromPoint(face).Bounds;
        int left = anchor - area.Left, right = area.Right - anchor;
        int room = Scale(act is Act.Flame or Act.Bubbles ? 245 : 155);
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
            double turn = difference * (1 - Math.Exp(-dt * (mouseIdle ? 8 : 15)));
            angle = Math.IEEERemainder(angle + Math.Clamp(turn, -dt * 13, dt * 13), Math.Tau);
            if (Math.Abs(Math.IEEERemainder(angle - direction * Math.PI / 8, Math.Tau)) > Math.PI / 15)
                direction = ((int)Math.Round(angle * 8 / Math.PI) + 16) % 16;
        }

        if (now >= blinkAt)
        {
            int frame = (int)((now - blinkAt) / 0.056);
            if (frame < 4 && !dragging)
            {
                if (farGaze)
                    return new PetFrame(SpriteSheet.Look(direction), Blink: frame switch { 0 => 0.48f, 3 => 0.36f, _ => 1 });
                return new PetFrame(new Pose(0, frame + 1));
            }
            blinkAt = now + Random.Shared.NextDouble() * 4 + 5.5;
        }

        if (farGaze) return new PetFrame(SpriteSheet.Look(direction));
        return new PetFrame(distance < Scale(11) ? new Pose(0, 0) : new Pose(0, 0, direction));
    }

    private Point IdleLook(Point face, double now)
    {
        if (now < nextLookAt) return idleTarget;
        lookStartedAt = now;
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
        if (frame.Shadow <= 0.01f)
            shadow.Hide();
        else if (drawnPosition != position || drawnFrame?.Shadow != frame.Shadow || drawnFrame?.X != frame.X)
        {
            var ground = position;
            if (flight is { } route)
                ground.Y = Math.Abs(position.X - route.Origin.X) < Math.Abs(position.X - route.Destination.X)
                    ? route.Origin.Y : route.Destination.Y;
            var origin = ground + new Size(Scale(new Point(frame.X + SpriteSheet.Feet.X - SpriteSheet.ShadowSize.Width / 2,
                SpriteSheet.Feet.Y - SpriteSheet.ShadowSize.Height / 2)));
            shadow.Paint(origin, ScaleSize(SpriteSheet.ShadowSize, SizePercent), graphics =>
            {
                graphics.ScaleTransform(SizePercent / 100f, SizePercent / 100f);
                SpriteSheet.DrawShadow(graphics, frame.Shadow);
            });
        }
        var padding = Scale(Padding);
        pet.Paint(new Point(position.X - padding, position.Y - padding), ScaleSize(PetCanvas, SizePercent), graphics =>
        {
            graphics.InterpolationMode = SizePercent switch
            {
                > 100 => System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic,
                100 => System.Drawing.Drawing2D.InterpolationMode.Bilinear,
                _ => System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear
            };
            graphics.TranslateTransform(padding, padding);
            graphics.ScaleTransform(SizePercent / 100f, SizePercent / 100f);
            sprites.Draw(graphics, frame);
        });
        drawnPosition = position;
        drawnFrame = frame;
    }

    private void Grab()
    {
        if (dragging) return;
        grabCursor = Cursor.Position;
        previousDrag = grabCursor;
        swing = 0;
        lifted = false;
        grabOffset = new Point(grabCursor.X - position.X, grabCursor.Y - position.Y);
        dragging = true;
        StopAction();
        Native.SetCapture(pet.Handle);
    }

    private void MoveWithMouse(Point cursor)
    {
        lifted |= Math.Abs(cursor.X - grabCursor.X) + Math.Abs(cursor.Y - grabCursor.Y) > Scale(5);
        if (!lifted) return;
        position = new Point(cursor.X - grabOffset.X, cursor.Y - grabOffset.Y);
    }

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
        var now = Time;
        mouseMovedAt = now;
        ScheduleFlight(now);
        Save();
        Start(lifted ? Act.Landing : Act.Pet, now);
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
        stayItem.Checked = stay;
        actionsItem.Enabled = !quiet;
        foreach (ToolStripMenuItem option in sizeItem.DropDownItems)
            option.Checked = Equals(option.Tag, petSize);
    }

    private void Save() => new PetSettings(flight?.Origin ?? walk?.Origin ?? position, quiet, petSize, stay).Save();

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
            shadow.Dispose();
            pet.Dispose();
            sprites.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal enum PetSize { Medium, Small, Large }

internal sealed record PetSettings(Point? Position, bool Quiet, PetSize Size = PetSize.Medium, bool Stay = false)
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
