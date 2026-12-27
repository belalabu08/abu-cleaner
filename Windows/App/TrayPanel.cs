using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AbuCleaner.App;

/// <summary>Fenster am Symbol neben der Uhr: oben RAM, darunter Werte und vier schnelle Aktionen.</summary>
public sealed class TrayPanel : Window
{
    private static AppModel Model => AppModel.Shared;
    private enum Area { Home, Apps, Network }
    private readonly State<Area> area = new(Area.Home);
    /// <summary>Jedes Öffnen lässt den Inhalt neu einsteigen.</summary>
    private readonly State<int> visit = new(0);
    private readonly Action<Page, Action> show; private readonly Action quit;
    private PixelPoint place;
    public DateTime LastHidden { get; private set; }

    /// <param name="show">Öffnet das Hauptfenster in einem Bereich.</param>
    public TrayPanel(Action<Page, Action> show, Action quit)
    {
        this.show = show; this.quit = quit;
        Title = "Abu Cleaner"; Width = 352; SizeToContent = SizeToContent.Height; CanResize = false; ShowInTaskbar = false; Topmost = true; WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent; TransparencyLevelHint = [WindowTransparencyLevel.Transparent]; FontFamily = Ui.Face; WindowStartupLocation = WindowStartupLocation.Manual;
        Content = Ui.Dark(new Border
        {
            Margin = new(8), CornerRadius = new(18), ClipToBounds = true, BorderThickness = new(1), BorderBrush = new SolidColorBrush(Tone.Hex(0xAEB8FF, .3)),
            Child = Ui.Z(NightSky(), new Live(() => area.Value switch { Area.Apps => Apps(), Area.Network => new NetworkPanel(() => area.Value = Area.Home), _ => Home() }, () => (area.Value, visit.Value), new(18, 0)).Pad(16)),
        });
        Deactivated += (_, _) => Vanish();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { if (area.Peek != Area.Home) area.Value = Area.Home; else Vanish(); } };
        SizeChanged += (_, _) => { if (IsVisible) Settle(); };
    }

    /// <summary>Ein Klick auf das Symbol öffnet und schließt.</summary>
    public void Toggle(PixelPoint at)
    {
        // Der Klick hat das Fenster gerade erst geschlossen, weil es dabei den Fokus verlor.
        if (IsVisible) { Vanish(); return; }
        if ((DateTime.Now - LastHidden).TotalMilliseconds < 350) return;
        place = at; visit.Value++;
        Model.Monitor.SetOpen(true); Model.RefreshVolume(); _ = Model.LoadTrash();
        Show(); Settle(); Activate();
    }
    private void Vanish()
    {
        if (!IsVisible) return;
        LastHidden = DateTime.Now; Hide(); Model.Monitor.SetOpen(false);
        // Ein laufender Netzwerktest läuft geschlossen weiter und zeigt sich beim nächsten Öffnen wieder.
        area.Value = Model.Network.IsRunning ? Area.Network : Area.Home; Model.Memory.Forget(); Model.Network.Forget();
    }
    private void Settle()
    {
        if ((Screens.ScreenFromPoint(place) ?? Screens.Primary) is not { } screen) return;
        var room = screen.WorkingArea; var size = PixelSize.FromSize(Bounds.Size, screen.Scaling);
        var isBelow = place.Y > room.Y + room.Height / 2;
        Position = new(Math.Clamp(place.X - size.Width / 2, room.X, Math.Max(room.X, room.Right - size.Width)), isBelow ? Math.Max(room.Y, Math.Min(room.Bottom, place.Y) - size.Height) : Math.Max(room.Y, Math.Min(place.Y, room.Bottom - size.Height)));
    }

    internal static Control NightSky()
    {
        static Border Glow(uint color, double alpha, double x, double y) => new() { Background = new RadialGradientBrush { Center = new(x, y, RelativeUnit.Relative), GradientOrigin = new(x, y, RelativeUnit.Relative), RadiusX = RelativeScalar.Parse("75%"), RadiusY = RelativeScalar.Parse("75%"), GradientStops = { new(Tone.Hex(color, alpha), 0), new(Tone.Hex(color, 0), 1) } } };
        return Ui.Z(new Border { Background = Tone.Slope(new(0, 0), new(1, 1), (Tone.Hex(0x272C78), 0), (Tone.Hex(0x0D0F2C), 1)) }, Glow(0x6F7BFF, .26, 0, 0), Glow(0x36E0D0, .1, 1, 1));
    }

    private void Leave(Page page, Action prepare) { Vanish(); show(page, prepare); }

    private Control Home()
    {
        var now = Model.Page.Peek;
        return Ui.V(14, Hero().Arrives(0), new Live(Readings).Arrives(1),
            Ui.V(8,
                Ui.Even(8, Tile("stars", L("Clean Up", "Bereinigen"), null, () => Leave(Page.Guide, () => Model.Guide.Start(CleanMode.Quick))).Arrives(2),
                    new Live(() => { var bytes = (Model.Trash.Value ?? []).Sum(item => item.Bytes); return Tile("trash", L("Recycle Bin", "Papierkorb"), bytes > 0 ? bytes.Size() : null, () => Leave(Page.Care, Model.ReviewTrash)); }).Arrives(3)),
                Ui.Even(8, Tile("pageclock", L("Large files", "Große Dateien"), null, () => Leave(Page.Storage, () => { Model.StorageTab.Value = StorageTab.Large; if (Model.Storage.State.Peek == ScanState.Idle) Model.ScanStorage(Model.Places.Home); })).Arrives(4),
                    Tile("windowx", L("Quit apps", "Apps beenden"), null, () => area.Value = Area.Apps).Arrives(5)),
                new Live(() => Tile("gauge", L("Network test", "Netzwerktest"), Model.Network.Summary, OpenNetwork)).Arrives(6)),
            Ui.H(2, new Tap(Ui.H(7, new Icon("window", 16, Tone.Accent), Ui.Medium(L("Open", "Öffnen"), 13, Tone.Accent)), () => Leave(now, () => { })).Says(L("Open Abu Cleaner", "Abu Cleaner öffnen")), Ui.Spacer(),
                Buttons.Symbol("gear", L("Settings", "Einstellungen"), () => Leave(now, () => Model.ShowsSettings.Value = true), 18).Pad(6, 0), Buttons.Symbol("power", L("Quit Abu Cleaner", "Abu Cleaner beenden"), quit, 18)).Arrives(7));
    }

    /// <summary>Ein Klick startet sofort. Liegt schon ein Ergebnis vor, wird es gezeigt statt neu gemessen.</summary>
    private void OpenNetwork() { if (Model.Network.Now.Peek is not NetworkState.Done) Model.Network.Start(); area.Value = Area.Network; }

    // Belegter RAM als Ring, daneben der eine große Knopf

    private Control Hero()
    {
        var memory = Model.Memory;
        var ring = new Live(() =>
        {
            if (memory.Now.Value == MemoryModel.Phase.Running) return Ui.Z(new Sparks(false, 90) { Width = 150, Height = 150, Margin = new(-23) }, new CoreMark(Mood.Searching, 82, false));
            var isDone = memory.Now.Value == MemoryModel.Phase.Done && memory.Report is { IsNoticeable: true };
            return Ui.Z(isDone ? new Sparks(true, 104) { Width = 180, Height = 180, Margin = new(-38) } : null, new MemoryRing(Model.Monitor.Memory),
                new Live(() => Ui.V(0, Ui.Display(Model.Monitor.Memory.Value?.Share.Percent() ?? "–", 20).Centered(), Ui.Medium("RAM", 11, Tone.InkSoft).Centered()).Middle()));
        }, () => memory.Now.Value).Size(104, 104);
        return Ui.H(18, ring, new Live(() =>
        {
            var phase = memory.Now.Value; var report = memory.Report; var needsQuitting = phase == MemoryModel.Phase.Done && report is not null && (report.WasUnderPressure || !report.IsNoticeable);
            return Ui.V(10, Outcome(phase, report), needsQuitting ? Buttons.Main(L("Quit apps", "Apps beenden"), () => area.Value = Area.Apps) : Buttons.Main(L("Free up RAM", "RAM bereinigen"), memory.Clean, phase != MemoryModel.Phase.Running).Tip(L("Tidies up unused memory. Doesn’t quit any apps.", "Räumt ungenutzten Speicher zusammen. Beendet keine Apps."))).Middle();
        }, () => memory.Now.Value, new(0, 8)).Fill()).Size(height: 118);
    }

    private static Control Outcome(MemoryModel.Phase phase, MemoryReport? report)
    {
        static Control Line(string title, string text) => Ui.V(2, Ui.Bold(title, 14), Ui.Soft(text));
        return phase switch
        {
            MemoryModel.Phase.Running => Line(L("Running…", "Läuft …"), L("Your apps stay open", "Apps bleiben offen")),
            MemoryModel.Phase.Done when report!.WasUnderPressure => Line(L("RAM is running low", "RAM ist knapp"), L("Only quitting apps helps now", "Hier hilft nur Beenden")),
            MemoryModel.Phase.Done when report!.IsNoticeable => Ui.V(2, Ui.H(6, new Icon("check", 16, Tone.Good, 2.6), Parts.CountUp(report.Freed, 17, format: bytes => bytes.Memory())).Left(), Ui.Soft(L("less in use", "weniger belegt"))),
            MemoryModel.Phase.Done => Line(L("Already tidy", "Schon aufgeräumt"), L("Quit apps to free up more", "Mehr geht nur mit Beenden")),
            MemoryModel.Phase.Failed => Line(L("Can’t be measured", "Nicht messbar"), L("Please try again", "Versuch es noch mal")),
            _ => new Live(() => Model.Monitor.Memory.Value is { } now ? Line(L($"{now.Used.Memory()} used", $"{now.Used.Memory()} belegt"), L($"of {now.Total.Memory()}", $"von {now.Total.Memory()}")) : Line(L("Measuring", "Wird gemessen"), " ")),
        };
    }

    /// <summary>Kleiner Messwert mit Symbol darüber und Namen darunter.</summary>
    internal static Control Reading(string symbol, string title, string? value, string? tip = null, string? unit = null) => Ui.V(3, new Icon(symbol, 16, Tone.Accent).Center(), Ui.Text(value ?? "–", 12, value is null ? Tone.InkSoft : Tone.Ink, FontWeight.SemiBold).Centered(),
        unit is null ? null : Ui.Soft(unit, 10).Centered(), Ui.Soft(title, 10).Centered()).Tip(tip).Says($"{title}: {(value is null ? L("unknown", "unbekannt") : $"{value} {unit}".Trim())}");
    internal static Control Strip(params Control[] readings) => new Border { Background = new SolidColorBrush(Tone.Hex(0xFFFFFF, .06)), CornerRadius = new(14), Padding = new(0, 10), Child = Ui.Even(0, readings) };
    /// <summary>Kopf einer Unterseite mit dem Weg zurück.</summary>
    internal static Control Header(string title, Action back, Control? end = null) =>
        Ui.H(8, new Tap(new Border { Width = 28, Height = 28, CornerRadius = new(14), Background = new SolidColorBrush(Tone.Hex(0xFFFFFF, .08)), Child = new Icon("left", 13, Tone.Ink, 2.4).Center() }, back).Says(L("Back", "Zurück")), Ui.Display(title, 14).Fill(), end);

    private static Control Readings()
    {
        var monitor = Model.Monitor; var network = monitor.Network.Value; var volume = monitor.Volume.Value ?? Model.Volume.Value;
        List<Control> all = [Reading("cpu", "CPU", monitor.Cpu.Value?.Percent()), Reading("drive", L("Free", "Frei"), volume?.Available.ShortSize()), Reading("network", L("Network", "Netz"), network?.Down.Rate(), network is { } rate ? $"↓ {rate.Down.Rate()}   ↑ {rate.Up.Rate()}" : L("Network", "Netzwerk"))];
        if (monitor.Battery.Value is { } battery) all.Add(Reading(battery.IsCharging ? "charging" : "battery", L("Battery", "Akku"), L($"{battery.Percent}%", $"{battery.Percent} %"), BatteryText(battery)));
        return Strip([.. all]);
    }
    private static string BatteryText(BatteryReading battery)
    {
        var time = battery.MinutesLeft is { } minutes ? minutes >= 60 ? $"{minutes / 60} h {minutes % 60} min" : $"{minutes} min" : null;
        return battery.IsCharging ? time is null ? L("Charging", "Lädt") : L($"Full in {time}", $"Voll in {time}") : battery.IsPluggedIn ? L("Plugged in", "Am Netz") : time is null ? L("Battery", "Akku") : L($"{time} left", $"Noch {time}");
    }

    private static Control Tile(string symbol, string title, string? detail, Action action) => new PanelTile(symbol, title, detail, action);

    // Größte Programme zuerst. Beendet wird nur nach zwei Klicks und immer höflich.

    private Control Apps()
    {
        var memory = Model.Memory;
        var list = Ui.V(10,
            Header(L("Apps in RAM", "Apps im RAM"), () => area.Value = Area.Home, new Live(() => memory.FreedByQuitting.Value is { } freed ? Ui.Bold(freed >= 50 << 20 ? L($"{freed.Memory()} free", $"{freed.Memory()} frei") : L("Hardly any difference", "Kaum Unterschied"), 12, Tone.Good) : null)),
            new Live(() =>
            {
                var apps = memory.Apps.Value; if (apps.Count == 0) return Ui.Busy().Size(height: 120);
                var most = Math.Max(1, apps[0].Bytes); var rows = new StackPanel { Spacing = 10 };
                foreach (var app in apps) rows.Children.Add(Row(app, app.Bytes / (double)most));
                return rows;
            }),
            Ui.Soft(L("Unsaved work? The app will ask first.", "Ungesichertes? Die App fragt vorher nach."), 11));
        _ = memory.LoadApps();
        return Ui.Z(new Ticker(4, () => _ = memory.LoadApps()), list);
    }

    private static Control Row(MemoryApp app, double share)
    {
        var memory = Model.Memory;
        return Ui.H(10, Parts.FileIcon(app.Path), new Live(() =>
        {
            MemoryModel.Quitting? state = memory.Asked.Value.TryGetValue(app.Id, out var known) ? known : null; var isStillOpen = state == MemoryModel.Quitting.StillOpen;
            Control end = state switch
            {
                MemoryModel.Quitting.Asking => Ui.H(6, Buttons.Side(L("No", "Nein"), () => memory.Keep(app)), Buttons.Removal(L("Quit", "Beenden"), () => memory.Quit(app))),
                MemoryModel.Quitting.Waiting => Ui.Busy(),
                _ => new Tap(new Border { Width = 26, Height = 26, CornerRadius = new(13), Background = new SolidColorBrush(Tone.Hex(0xFFFFFF, .08)), Child = new Icon("close", 11, Tone.Ink, 2.6).Center() }, () => memory.Ask(app)).Tip(L($"Quit {app.Name}", $"{app.Name} beenden")).Says(L($"Quit {app.Name}", $"{app.Name} beenden")),
            };
            return Ui.H(10, Ui.V(4, Ui.H(6, Ui.Medium(isStillOpen ? L($"{app.Name} is waiting for you", $"{app.Name} wartet auf dich") : app.Name, 12, isStillOpen ? Tone.Caution : Tone.Ink).Fill(), state is null ? Ui.Soft(app.Bytes.Memory()) : null), state is null ? new Bar(share, brush: Tone.Orbit) : null).Middle().Fill(), end);
        }).Fill()).Size(height: 34);
    }
}

/// <summary>Schnelle Aktion im kleinen Fenster.</summary>
internal sealed class PanelTile : Tap
{
    private readonly Border box, disc; private readonly Icon icon;
    public PanelTile(string symbol, string title, string? detail, Action action) : base(new Panel(), action)
    {
        icon = (Icon)new Icon(symbol, 18, Tone.Accent).Center(); disc = new() { Width = 32, Height = 32, CornerRadius = new(16), Child = icon };
        box = new() { CornerRadius = new(14), Padding = new(8), MinHeight = 48, Child = Ui.H(9, disc, Ui.V(1, Ui.Bold(title, 12), detail is null ? null : Ui.Soft(detail, 11)).Middle().Fill()) };
        Content = box; this.Says(detail is null ? title : $"{title}, {detail}");
        Update();
    }
    protected override void Update()
    {
        if (box is null) return;
        base.Update();
        box.Background = new SolidColorBrush(Tone.Hex(0xFFFFFF, IsPointerOver ? .12 : .06)); disc.Background = IsPointerOver ? Tone.Action : new SolidColorBrush(Tone.Hex(0xFFFFFF, .08));
        icon.Tint(Icon.BrushProperty, IsPointerOver ? Tone.White : Tone.Accent);
    }
}

/// <summary>Belegter Anteil als Ring. Kleine Schwankungen kosten keine Bewegung.</summary>
internal sealed class MemoryRing : Control
{
    private readonly State<MemoryReading?> memory; private double shown;
    public MemoryRing(State<MemoryReading?> memory) { this.memory = memory; if (Motion.IsStill) shown = memory.Peek?.Share ?? 0; }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); memory.Changed += Follow; Follow(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); memory.Changed -= Follow; }
    private void Follow()
    {
        double from = shown, to = memory.Peek?.Share ?? 0;
        if (Math.Abs(to - from) < .01 || Motion.IsReduced || Motion.IsStill) { shown = to; InvalidateVisual(); return; }
        Motion.Run(this, .7, x => { shown = from + (to - from) * x; InvalidateVisual(); }, Motion.Springy);
    }
    public override void Render(DrawingContext context)
    {
        var radius = Math.Min(Bounds.Width, Bounds.Height) / 2 - 9; var center = new Rect(Bounds.Size).Center;
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Tone.Hex(0xFFFFFF, .13)), 9), center, radius, radius);
        var share = Math.Clamp(shown, .01, .9999); var angle = 2 * Math.PI * share; var arc = new StreamGeometry();
        using (var draw = arc.Open()) { draw.BeginFigure(new(center.X, center.Y - radius), false); draw.ArcTo(new(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle)), new(radius, radius), 0, share > .5, SweepDirection.Clockwise); draw.EndFigure(false); }
        context.DrawGeometry(null, new Pen(share > .9 ? new SolidColorBrush(Tone.Of(Tone.Alert, true)) : Tone.Orbit, 9, lineCap: PenLineCap.Round), arc);
    }
}
