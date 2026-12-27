using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AbuCleaner.App;

public static class AppsScreen
{
    private enum Order { Name, Size, Used }
    private static AppModel Model => AppModel.Shared;

    public static Control Make()
    {
        var search = new State<string>(""); var order = new State<Order>(Order.Name);
        return Ui.V(0,
            new Live(() => Parts.Header(L("Apps", "Programme"), Model.AppsTab.Value == AppsTab.Installed ? L("Remove apps, leftovers included", "Samt Resten entfernen") : L("What starts on its own", "Was von selbst startet"))),
            Parts.SubBar(new TabPicker<AppsTab>(Model.AppsTab, (AppsTab.Installed, L("Installed", "Installiert")), (AppsTab.Startup, L("Startup", "Autostart"))),
                new Live(() => Model.AppsTab.Value == AppsTab.Installed && Model.Apps.Value.Count > 0 ? Ui.Soft(Model.Apps.Value.Count.Counted(L("app", "Programm"), L("apps", "Programme")), 13) : null)),
            new Live(() => Model.AppsTab.Value == AppsTab.Installed ? Installed(search, order) : Startup(), () => Model.AppsTab.Value, new(0, 14)).Fill());
    }

    // Installiert

    private static Control Installed(State<string> search, State<Order> order)
    {
        if (Model.Apps.Peek.Count == 0) Model.LoadApps();
        var field = new TextBox { Text = search.Peek, PlaceholderText = L("Search", "Suchen"), FontSize = 13, MinHeight = 30, Padding = new(4, 6), VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center }.Says(L("Search apps", "Programme suchen"));
        foreach (var part in new[] { "Background", "BorderBrush" }) foreach (var when in new[] { "", "PointerOver", "Focused" }) field.Resources[$"TextControl{part}{when}"] = Brushes.Transparent;
        field.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
        field.TextChanged += (_, _) => search.Value = field.Text ?? "";
        return Ui.H(16,
            Ui.Card(Ui.V(0,
                Ui.H(8, new Border { CornerRadius = new(16), BorderThickness = new(1), Padding = new(10, 0, 6, 0), Child = Ui.H(2, new Icon("search", 14, Tone.InkSoft), field.Fill()) }.Tint(Border.BackgroundProperty, Tone.Glass).Tint(Border.BorderBrushProperty, Tone.Rim).Fill(),
                    new Live(() => Files.ChoiceMenu(L("Sort by", "Reihenfolge"), order, null, (Order.Name, "Name"), (Order.Size, L("Size", "Größe")), (Order.Used, L("Unused", "Unbenutzt"))))).Pad(12),
                Ui.Divider(0),
                new Live(() =>
                {
                    var all = Model.Apps.Value;
                    if (all.Count == 0 && Model.IsLoadingApps.Value) return Ui.Busy();
                    var apps = all.Where(app => app.Name.Contains(search.Value, StringComparison.CurrentCultureIgnoreCase));
                    if (order.Value == Order.Size) apps = apps.OrderByDescending(app => Model.Sizes.GetValueOrDefault(app.Id));
                    if (order.Value == Order.Used) apps = apps.OrderBy(app => app.LastUsed ?? DateTime.MinValue);
                    var shown = apps.ToList();
                    return shown.Count == 0 ? Ui.Soft(search.Value.Length == 0 ? L("No apps", "Keine Programme") : L("No matches", "Nichts gefunden"), 13).Centered().Middle() : Ui.Scroll(Ui.Rows(shown, Row, false, 2).Pad(6));
                }).Fill(),
                Ui.Divider(0),
                Ui.H(8, Ui.Soft(L("Windows manages Store apps", "Store-Apps verwaltet Windows")).Fill(), Buttons.Side(L("Open", "Öffnen"), () => SystemBridge.OpenSettings("ms-settings:appsfeatures")).Says(L("Open installed apps in Windows Settings", "Installierte Apps in den Windows-Einstellungen öffnen"))).Pad(16, 9, 10, 9))).Size(330).Arrives(1),
            new Live(() => Model.SelectedApp.Value is { } app ? Ui.Card(Detail(app)) : Parts.Message(L("Choose an app", "Programm wählen"), L("Or drag one into the window", "Oder ins Fenster ziehen")), () => Model.SelectedApp.Value?.Id, new(0, 10)).Fill().Arrives(2)).Stretch().Pad(32, 0, 32, 28);
    }

    private static string IconPath(InstalledApp app) => app.Executable ?? app.Folder ?? "";
    private static Control Row(InstalledApp app)
    {
        var frame = new Border { CornerRadius = new(8), Padding = new(8, 6), Child = Ui.H(10, Parts.FileIcon(IconPath(app), 30), Ui.V(1, Ui.Medium(app.Name), Ui.Soft(app.LastUsed?.Day() ?? L("Usage unknown", "Nutzung unbekannt"), 11)).Fill(), new Live(() => Ui.Soft(Model.Sizes.TryGetValue(app.Id, out var size) ? size.Size() : app.DeclaredBytes?.Size() ?? "…"))) };
        return Ui.Z(new Live(() => { frame.Tint(Border.BackgroundProperty, Tone.At(Tone.Accent, Model.SelectedApp.Value?.Id == app.Id ? .14 : 0)); return null; }), new Tap(frame, () => Model.Select(app), false).Says(app.Name));
    }

    private static Control Detail(InstalledApp app)
    {
        long Bytes() => Model.Sizes.TryGetValue(app.Id, out var size) ? size : app.DeclaredBytes ?? 0;
        var isRunning = new State<bool>(Model.IsRunning(app));
        return Ui.V(0,
            new Ticker(1, () => isRunning.Value = Model.IsRunning(app)).Size(0, 0),
            Ui.H(14, Parts.FileIcon(IconPath(app), 44),
                Ui.V(3, Ui.Display(app.Name, 17), new Live(() => Ui.Soft(string.Join(" · ", new[] { app.Version.Length == 0 ? null : $"Version {app.Version}", Bytes() is > 0 and var bytes ? bytes.Size() : null }.OfType<string>())).Tip(app.Publisher))).Fill(),
                new AboutButton(app.Name, app.Folder, () => Explanation.App(app.Name)),
                (app.Folder ?? app.Executable) is { } place ? Buttons.Symbol("folder", L($"Show {app.Name} in Explorer", $"{app.Name} im Explorer zeigen"), () => SystemBridge.Reveal(place)) : null).Pad(20),
            new Live(() => isRunning.Value ? Parts.Notice(L("Running now", "Läuft gerade"), "play", Tone.Alert, Buttons.Side(L("Quit", "Beenden"), () => Model.AskToClose(app), !Model.Places.IsDemo)).Pad(20, 0, 20, 14) : null),
            Ui.Divider(0),
            new Live(() => Model.Leftovers.State.Value switch
            {
                ScanState.Failed => Parts.Message(L("Couldn’t search", "Suche nicht möglich"), Model.Leftovers.Problem, symbol: "warning", actions: Buttons.Side(L("Search again", "Erneut suchen"), () => Model.Select(app))),
                ScanState.Done => Leftovers(app, Bytes),
                _ => Ui.V(12, Ui.Busy(22), Ui.Soft(L("Looking for files", "Dateien suchen"), 13).Centered()).Middle(),
            }, () => Model.Leftovers.State.Value).Fill());
    }

    private static Control Leftovers(InstalledApp app, Func<long> bytes)
    {
        var rest = Model.VisibleLeftovers; var picks = Model.LeftoverSelection;
        // Vorausgewählt ist nur, was sicher zugeordnet ist und nichts Persönliches enthält.
        picks.Replace(rest.Where(item => item.IsSafeDefault).Select(item => item.Path));
        Control? Group(string title, string? text, List<Leftover> items) => items.Count == 0 ? null : Ui.V(0, Ui.V(2, Ui.Bold(title), text is null ? null : Ui.Soft(text, 11)).Pad(16, 16, 16, 4),
            Ui.Rows(items, item => new SelectRow(picks, item.Path, item.Title, item.Bytes, about: () => Explanation.Of(item, app.Name), tags: Parts.RiskBadge(item.Risk, true)), false));
        void Review() => Model.Review(new(L($"Uninstall “{app.Name}”?", $"„{app.Name}“ deinstallieren?"),
        [
            new RemovalItem { Path = app.Id, Title = app.Name, Bytes = bytes(), Scope = RemovalScope.App, Program = app, About = Explanation.App(app.Name), Risk = Risk.Medium },
            .. rest.Where(item => picks.Has(item.Path)).Select(item => new RemovalItem { Path = item.Path, Title = Leftover.Label(app.Name, item.Area), Bytes = item.Bytes, Scope = RemovalScope.Leftover, Stamp = item.Stamp, Risk = item.Risk, About = Explanation.Of(item, app.Name), Note = item.MayHoldUserData ? L("May contain your own content.", "Kann eigene Inhalte enthalten.") : null }),
        ], L("The app can’t be restored, only reinstalled.", "Das Programm lässt sich nicht zurückholen, nur neu installieren.") + (app.NeedsAdmin ? L(" Windows will ask for your permission in a moment.", " Windows fragt gleich nach deiner Erlaubnis.") : "")));
        return Ui.V(0,
            Ui.Scroll(Ui.V(0,
                rest.Count == 0 ? Ui.Soft(L("No other files", "Keine weiteren Dateien"), 13).Pad(20) : null,
                Group(L("Clearly matched", "Eindeutig zugeordnet"), null, rest.Where(item => item.IsSafeDefault).ToList()), Group(L("Check carefully", "Genau prüfen"), L("Matched by name only, may contain your own files", "Nur am Namen erkannt, kann Eigenes enthalten"), rest.Where(item => !item.IsSafeDefault).ToList()),
                Model.Settings.SimpleMode.Value && (Model.Leftovers.Value.Value?.Count ?? 0) > rest.Count ? Ui.Soft(L("Files that may contain your own content will stay.", "Dateien mit möglichen eigenen Inhalten bleiben.")).Pad(16) : null)).Fill(),
            Ui.Divider(0),
            Ui.H(14, new Live(() => { _ = picks.All; var count = rest.Count(item => picks.Has(item.Path)); return Ui.Soft(count == 0 ? L("App only", "Nur das Programm") : L($"App + {count.Counted(L("item", "Objekt"), L("items", "Objekte"))}", $"Programm + {count.Counted(L("item", "Objekt"), L("items", "Objekte"))}"), 13); }).Fill(), Buttons.Main(L("Uninstall…", "Deinstallieren …"), Review)).Pad(20, 14));
    }

    // Autostart in einfachen Worten

    private static Control Startup()
    {
        Model.LoadStartup();
        return Ui.Scroll(Ui.V(24,
            Ui.Card(Ui.H(14, new Icon("power", 18, Tone.Accent).Size(24), Ui.V(3, Ui.Bold(L("Startup apps", "Autostart-Apps")), Ui.Soft(L("Windows’ own list", "Die Liste von Windows selbst"))).Fill(), Buttons.Side(L("Open", "Öffnen"), () => SystemBridge.OpenSettings("ms-settings:startupapps"))).Pad(16)),
            new Live(() =>
            {
                if (Model.Startup.Value is not { } items) return Ui.Busy();
                return Ui.V(24, items.Count == 0 ? Ui.Soft(L("Nothing starts on its own", "Nichts startet von selbst"), 13) : null,
                    Section(L("Left behind", "Übrig geblieben"), L("Their app is gone", "Das Programm dazu fehlt"), items.Where(item => item.ProgramMissing)),
                    Section(L("Starts when you sign in", "Startet mit dir"), L("Pausing takes effect at your next login", "Anhalten wirkt ab der nächsten Anmeldung"), items.Where(item => !item.ProgramMissing && item.Scope == StartupScope.User)),
                    Section(L("For the whole PC", "Für den ganzen PC"), L("View only", "Nur zur Ansicht"), items.Where(item => !item.ProgramMissing && item.Scope != StartupScope.User)));
            })).Pad(32, 0, 32, 32));
    }

    private static Control? Section(string title, string text, IEnumerable<StartupItem> some)
    {
        var items = some.ToList();
        return items.Count == 0 ? null : Ui.V(10, Ui.V(3, Ui.Bold(title, 15), Ui.Soft(text)), Ui.Card(Ui.Rows(items, Row)));
    }

    private static Control Row(StartupItem item)
    {
        void Pause() => Model.Asks.Value = new(L($"Pause “{item.Owner}”?", $"„{item.Owner}“ anhalten?"), L($"Takes effect at your next login. Some features of “{item.Owner}” may stop working. You can allow it again at any time.", $"Gilt ab der nächsten Anmeldung. Funktionen von „{item.Owner}“ können fehlen. Du kannst es jederzeit wieder erlauben."), L("Pause", "Anhalten"), () => Model.SetPaused(item, true), false);
        return Ui.H(12,
            Ui.V(3, Ui.H(8, Ui.Medium(item.Owner), item.IsPaused ? Ui.Tag(L("Paused", "Angehalten"), Tone.Caution) : null, item.ProgramMissing ? Ui.Tag(L("App missing", "Programm fehlt"), Tone.Alert) : null).Left(),
                Ui.Soft(item.ProgramMissing ? L("Leads nowhere", "Läuft ins Leere") : $"{item.Timing} {item.Purpose}", wraps: true), Model.Settings.SimpleMode.Value ? null : Ui.Soft(item.Label, 11).Tip(item.Program ?? item.File)).Fill(),
            item.CanRemove ? new AboutButton(item.Owner, null, () => Explanation.Orphan(item.Owner, item.Program)) : null,
            item.CanRemove ? Buttons.Side(L("Remove…", "Entfernen …"), () => Model.ReviewOrphan(item)) : item.IsPaused && item.CanPause ? Buttons.Side(L("Allow", "Erlauben"), () => Model.SetPaused(item, false)) : item.CanPause ? Buttons.Side(L("Pause", "Anhalten"), Pause) : null,
            (item.File ?? (item.ProgramMissing ? null : item.Program)) is { } place ? Buttons.Symbol("folder", L($"Show {item.Owner} in Explorer", $"{item.Owner} im Explorer zeigen"), () => SystemBridge.Reveal(place)) : null).Pad(16, 10);
    }
}
