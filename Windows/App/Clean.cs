using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;

namespace AbuCleaner.App;

/// <summary>„Bereinigen“ mit seinen zwei Ansichten. Kopf und zweite Zeile bleiben in jedem Schritt stehen.</summary>
public static class CleanScreen
{
    private static AppModel Model => AppModel.Shared;
    private static GuidedRun Guide => AppModel.Shared.Guide;

    /// <summary>0 Auswahl, 1 Suche, 2 Ansehen, 3 Aufräumen, 4 fertig.</summary>
    private static int Stage => Guide.Now.Value switch { GuidedRun.Step.Choose => 0, GuidedRun.Step.Search => Guide.Scan.State.Value == ScanState.Done ? 2 : 1, GuidedRun.Step.Clean => 3, _ => 4 };

    public static Control Make()
    {
        bool IsSingle() => Model.Page.Value == Page.Cleanup;
        var tab = new State<CleanTab>(Model.Page.Peek == Page.Cleanup ? CleanTab.Single : CleanTab.Guided);
        var picker = new TabPicker<CleanTab>(tab, (CleanTab.Guided, L("Guided", "Geführt")), (CleanTab.Single, L("One by one", "Einzeln")));
        tab.Changed += () => Model.Open(tab.Peek == CleanTab.Single ? Page.Cleanup : Page.Guide);
        return Ui.V(0,
            new Live(() =>
            {
                if (Model.Page.Value.Home() == Page.Guide) tab.Value = IsSingle() ? CleanTab.Single : CleanTab.Guided;
                return Parts.Header(L("Clean Up", "Bereinigen"), IsSingle() ? L("Pick every file yourself", "Jede Datei selbst wählen") : L("Clears out what your PC doesn’t need", "Räumt weg, was dein PC nicht braucht"),
                    IsSingle() && Model.Cleanup.State.Value == ScanState.Done ? Buttons.Side(L("Scan again", "Neu suchen"), Model.ScanCleanup) : null);
            }),
            Parts.SubBar(Ui.Z(new Live(() => { picker.IsVisible = IsSingle() || Stage == 0 && !Model.Settings.SimpleMode.Value; return !IsSingle() && Stage > 0 ? Ui.Bold(L($"{Guide.Mode.Title()} clean", $"{Guide.Mode.Title()} bereinigen"), 14) : null; }), picker),
                new Live(() => IsSingle() ? null : StepTrail(Stage))),
            new Live(() => IsSingle() ? Single() : Guided(), () => IsSingle(), new(0, 14)).Fill());
    }

    /// <summary>Wo im Ablauf man gerade steht.</summary>
    internal static Control StepTrail(int stage)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        for (var step = 1; step <= 3; step++)
        {
            bool isNow = stage == step, isPast = stage > step;
            if (step > 1) row.Children.Add(new Border { Width = 18, Height = 2, CornerRadius = new(1), VerticalAlignment = VerticalAlignment.Center }.Tint(Border.BackgroundProperty, stage >= step ? Tone.Accent : Tone.At(Tone.InkSoft, .3)));
            var disc = new Border { Width = 22, Height = 22, CornerRadius = new(11), BorderThickness = new(isNow ? 0 : 1), Child = isPast ? new Icon("check", 12, Tone.Accent, 3).Center() : Ui.Bold($"{step}", 11, isNow ? Tone.White : Tone.InkSoft).Center() }.Tint(Border.BorderBrushProperty, isPast ? Tone.At(Tone.Accent, .5) : Tone.Rim);
            if (isNow) disc.Background = Tone.Action; else disc.Tint(Border.BackgroundProperty, isPast ? Tone.At(Tone.Accent, .16) : Tone.Glass);
            row.Children.Add(Ui.H(7, disc, Ui.Text(new[] { L("Scan", "Suchen"), L("Review", "Ansehen"), L("Clean Up", "Bereinigen") }[step - 1], 13, isNow ? Tone.Ink : Tone.InkSoft, isNow ? FontWeight.SemiBold : FontWeight.Normal)));
        }
        return row.Says(stage == 0 ? L("Progress: scan, review, clean", "Ablauf: Suchen, ansehen, bereinigen") : stage > 3 ? L("Progress: done", "Ablauf: Fertig") : L($"Progress: step {stage} of 3", $"Ablauf: Schritt {stage} von 3"));
    }

    // Geführt

    private static Control Guided() => new Live(() => Stage switch
    {
        0 => Choose(),
        1 when Guide.Scan.State.Value == ScanState.Failed => Parts.Message(L("Scan cancelled", "Suche abgebrochen"), Guide.Scan.Problem, symbol: "warning", actions: [Buttons.Side(L("Back", "Zurück"), Guide.Reset), Buttons.Main(L("Search again", "Erneut suchen"), () => Guide.Start(Guide.Mode))]),
        1 => Parts.Progress(Guide.Scan.Meter, L("Scanning", "Suche läuft"), Guide.Reset),
        2 => Guide.Findings.Groups.Count == 0 ? Nothing() : Review(),
        3 => Cleaning(),
        _ => Result(),
    }, () => (Stage, Guide.Scan.State.Value), new(0, 14));

    private static Control Choose() => Ui.V(18, new NightStage(new Stage(Mood.Awake, 210, false, Words.None)).Fill(), Ui.Even(14, ModeCard(CleanMode.Quick), ModeCard(CleanMode.Thorough)).Arrives(1)).Pad(32, 0, 32, 28);

    /// <summary>Zwei Karten, ein Klick startet die Suche.</summary>
    private static Control ModeCard(CleanMode mode) => Parts.CardButton(Ui.Card(Ui.H(16, Ui.Disc(mode.Symbol(), 50, 26), Ui.V(5, Ui.Display(L($"{mode.Title()} clean", $"{mode.Title()} bereinigen"), 16), Ui.Soft(mode.Summary())).Fill(), new Icon("right", 13, Tone.Accent, 2.4)).Pad(18)),
        () => { Guide.Start(mode); Model.Open(Page.Guide); }).Says(L($"{mode.Title()} clean, {mode.Summary()}", $"{mode.Title()} bereinigen, {mode.Summary()}"));

    private static Control Nothing() => Ui.V(0,
        Parts.Message(Guide.Findings.IsPartial ? L("Nothing found in the short time", "In der kurzen Zeit nichts gefunden") : L("All clean", "Alles sauber"), Guide.Mode == CleanMode.Quick ? L("“Deep” takes a closer look", "„Gründlich“ sieht genauer hin") : null, Mood.Content,
            actions: [Buttons.Side(L("Done", "Fertig"), Guide.Reset), Guide.Mode == CleanMode.Quick ? Buttons.Main(L("Run a deep scan", "Gründlich suchen"), () => Guide.Start(CleanMode.Thorough)) : null]).Fill(),
        Notices().Pad(32, 0, 32, 32));

    /// <summary>Was die Suche auslassen musste, und was dagegen hilft.</summary>
    private static Control Notices()
    {
        var found = Guide.Findings; var list = new StackPanel { Spacing = 10 };
        if (found.BusyApps.Count > 0)
            list.Children.Add(Parts.Notice(L($"{string.Join(", ", found.BusyApps.Take(3))}{(found.BusyApps.Count > 3 ? $" +{found.BusyApps.Count - 3}" : "")} open: skipped {found.BusyBytes.Size()}", $"{string.Join(", ", found.BusyApps.Take(3))}{(found.BusyApps.Count > 3 ? $" +{found.BusyApps.Count - 3}" : "")} offen: {found.BusyBytes.Size()} ausgelassen"), "window", actions: Buttons.Side(L("Scan again", "Neu suchen"), () => Guide.Start(Guide.Mode))));
        if (found.IsPartial) list.Children.Add(Parts.Notice(Guide.Mode == CleanMode.Quick ? L("Not everything was checked. “Deep” finds more.", "Nicht alles geprüft. „Gründlich“ findet mehr.") : L("Not everything was checked", "Nicht alles geprüft"), "clock", Tone.Caution));
        if (!found.TrashIsReadable) list.Children.Add(Parts.Notice(L("The Recycle Bin couldn’t be read", "Der Papierkorb ließ sich nicht lesen"), "lock", Tone.Caution));
        return list;
    }

    private static Control Review()
    {
        var findings = Guide.Findings; var all = findings.Items.Sum(item => item.Bytes);
        var sure = findings.Groups.Where(group => group.Items.Any(item => item.Preselected)).ToList(); var open = findings.Groups.Except(sure).ToList();
        static IReadOnlyList<GuidedItem> Final() => Guide.Chosen.Where(item => item.Delete is not null).ToList();
        void Ask()
        {
            var final = Final();
            if (final.Count == 0) Guide.Confirm();
            else Model.Asks.Value = new(L("Permanently delete the items in the Recycle Bin?", "Papierkorb-Inhalt endgültig löschen?"), L($"{final.Count.Counted(L("item", "Objekt"), L("items", "Objekte"))} · {final.Sum(item => item.Bytes).Size()}. This can’t be undone.", $"{final.Count.Counted(L("item", "Objekt"), L("items", "Objekte"))} · {final.Sum(item => item.Bytes).Size()}. Das lässt sich nicht rückgängig machen."), L("Delete permanently", "Endgültig löschen"), Guide.Confirm);
        }
        return Ui.V(0,
            new NightStage(Ui.H(28, new Stage(Mood.Content, 92, false, Words.Beside), Ui.V(4, new Live(() => Ui.Display(Guide.Chosen.Sum(item => item.Bytes).Size(), 42)), Ui.Soft(L($"selected of {all.Size()}", $"ausgewählt von {all.Size()}"), 13)).Middle().Fill()).Size(height: 128).Pad(32, 0)).Pad(32, 0),
            Ui.Scroll(Ui.V(18, Section(L("Selected for you", "Vorausgewählt"), sure)?.Arrives(1), Section(L("Your call", "Du entscheidest"), open)?.Arrives(2), Notices().Arrives(3)).Pad(32, 18, 32, 24)).Fill(),
            new Live(() =>
            {
                var chosen = Guide.Chosen; var isFinal = Final().Count > 0;
                // Bewusst ohne Eingabetaste: Entfernen soll nie aus Versehen passieren.
                return Parts.Bottom(Ui.H(14, Buttons.Side(L("Back", "Zurück"), Guide.Reset).Escape(),
                    Ui.V(2, Ui.Medium(chosen.Count == 0 ? L("Nothing selected", "Nichts ausgewählt") : chosen.Count.Counted(L("item", "Objekt"), L("items", "Objekte"))), chosen.Count == 0 ? null : Ui.Text(isFinal ? L("Recycle Bin items will be deleted for good", "Papierkorb-Inhalt wird endgültig gelöscht") : L("Can be restored", "Lässt sich zurückholen"), 12, isFinal ? Tone.Alert : Tone.InkSoft)).Fill(),
                    Buttons.Main(L("Clean Up", "Bereinigen"), Ask, chosen.Count > 0)));
            }));
    }

    private static Control? Section(string title, List<GuidedGroup> groups)
    {
        if (groups.Count == 0) return null;
        return Ui.V(9, Parts.SectionTitle(title), Ui.Card(Ui.Rows(groups, group =>
        {
            // Ein Blick genügt, um zu sehen, worum es geht.
            var names = string.Join(", ", group.Items.Take(3).Select(item => item.Title)) + (group.Items.Count > 3 ? L($" and {(group.Items.Count - 3).Counted(L("more", "weiteres"), L("more", "weitere"))}", $" und {(group.Items.Count - 3).Counted(L("more", "weiteres"), L("more", "weitere"))}") : "");
            return Group(group.Kind.Symbol(), group.Kind.Title(), group.Kind.Text(), group.Items, item => item.Path, group.Bytes, Guide.Selection, item => new SelectRow(Guide.Selection, item.Path, item.Title, item.Bytes,
                item.Note is { } note ? $"{Model.Places.Short(item.Path)} · {note}" : item.Delete is { } old ? Model.Places.Short(old.Origin) : null, about: () => Model.About(item)), () => Explanation.Of(group.Kind), names, group.Kind == GuidedKind.Trash ? Ui.Tag(L("Permanent", "Endgültig"), Tone.Alert) : null);
        })));
    }

    /// <summary>Eine Gruppe. Aufgeklappt zeigt sie jedes Objekt mit Pfad.</summary>
    private static Control Group<T>(string symbol, string title, string text, IReadOnlyList<T> items, Func<T, string> path, long bytes, Picks picks, Func<T, Control> row, Func<Explanation>? about = null, string? hint = null, Control? tag = null) where T : notnull
    {
        var isOpen = new State<bool>(false); var paths = items.Select(path).ToHashSet(Fs.PathComparer);
        int Chosen() => paths.Count(picks.Peek.Contains);
        void Toggle() { if (Chosen() == paths.Count) picks.Remove(paths); else picks.Add(paths); }
        return Ui.V(0, new Live(() => { _ = picks.All; return Parts.GroupHead(symbol, title, text, items.Count, bytes, Chosen(), isOpen, Toggle, about, hint, tag is null ? null : Ui.Tag(L("Permanent", "Endgültig"), Tone.Alert)); }),
            new Live(() => isOpen.Value ? Ui.V(0, Ui.Divider(), Ui.Rows(items, row)).Pad(32, 0, 0, 0) : null, () => isOpen.Value, new(0, -6)));
    }

    private static Control Cleaning()
    {
        var count = Ui.Soft("", 13).Centered(); var bar = new Bar(0, 280, isLive: true).Center();
        return new NightStage(Ui.Z(new Ticker(.15, () => { var done = Math.Min(Guide.Meter.Now.Files, Guide.Total); bar.Share = done / (double)Math.Max(1, Guide.Total); count.Text = L($"{done} of {Guide.Total}", $"{done} von {Guide.Total}"); }),
            Ui.V(14, new Stage(Mood.Searching, 170, false).Pad(0, 40, 0, 28), bar, new Live(() => Ui.Display(Guide.IsStopping.Value ? L("Stopping", "Hält an") : L("Cleaning up", "Räumt auf"), 20).Centered()), count,
                new Live(() => Buttons.Side(L("Pause", "Anhalten"), Guide.Stop, !Guide.IsStopping.Value).Escape().Center())).Middle().Pad(32))).Pad(32, 0, 32, 28);
    }

    private static Control Result()
    {
        var report = Guide.Report; long moved = report.Removal.Bytes;
        Control Headline()
        {
            var waiting = Guide.Restorable; var freed = report.Trash.Bytes + (Guide.Released.Value?.Bytes ?? 0); var isFree = freed > 0 && waiting.Count == 0;
            var parts = new List<string>();
            if (report.WasStopped) parts.Add(L($"Stopped, {report.Removal.Untouched + report.Trash.Untouched} untouched", $"Angehalten, {report.Removal.Untouched + report.Trash.Untouched} unberührt"));
            if (report.Removal.Removed.Count + report.Trash.Deleted.Count is > 0 and var count) parts.Add(count.Counted(L("item", "Objekt"), L("items", "Objekte")));
            return Ui.V(5, report.DidAnything ? Parts.CountUp(isFree ? freed : moved + report.Trash.Bytes, 50) : Ui.Display(L("Nothing removed", "Nichts entfernt"), 24), report.DidAnything ? Ui.Display(isFree ? L("freed up", "frei geworden") : L("cleaned up", "bereinigt"), 16) : null, parts.Count == 0 ? null : Ui.Soft(string.Join(" · ", parts), 13));
        }
        return Ui.V(0,
            new NightStage(Ui.H(34, new Stage(report.DidAnything ? Mood.Content : Mood.Awake, 128, false, Words.Beside), new Live(Headline, () => Guide.Released.Value).Middle().Fill()).Size(height: 200).Pad(36, 0)).Pad(32, 0),
            Ui.Scroll(new Live(Details).Pad(32, 18, 32, 24)).Fill(),
            new Live(() => Buttons.Side(L("Done", "Fertig"), Guide.Reset, !Guide.IsBusy).Enter().Right()).Pad(32, 14));
    }

    private static Control Details()
    {
        var report = Guide.Report; var waiting = Guide.Restorable; var left = waiting.Sum(entry => entry.Bytes); var canRelease = !Model.TrashIsKnown.Value || Model.Trash.Value is not null;
        var list = new StackPanel { Spacing = 16 };
        void AskToRelease() => Model.Asks.Value = new(L("Delete permanently?", "Endgültig löschen?"), L($"{waiting.Count.Counted(L("item you just cleaned up", "eben bereinigtes Objekt"), L("items you just cleaned up", "eben bereinigte Objekte"))} · {left.Size()}. This can’t be undone.", $"{waiting.Count.Counted(L("item you just cleaned up", "eben bereinigtes Objekt"), L("items you just cleaned up", "eben bereinigte Objekte"))} · {left.Size()}. Das lässt sich nicht rückgängig machen."), L("Delete permanently", "Endgültig löschen"), Guide.Release);
        if (waiting.Count > 0)
            list.Children.Add(Ui.Card(Ui.H(14, Ui.V(3, Ui.Bold(L($"{left.Size()} in the Recycle Bin", $"{left.Size()} im Papierkorb"), 14), Ui.Soft(canRelease ? L("Not freed up yet", "Noch nicht frei") : L("Empty it in Explorer to free up the space", "Zum Freigeben im Explorer leeren"))).Fill(),
                Guide.IsReleasing.Value ? Ui.Busy() : Ui.H(10, Buttons.Side(L("Restore", "Zurückholen"), Guide.Undo), canRelease ? Buttons.Main(L("Free up the space", "Platz freigeben"), AskToRelease) : Buttons.Main(L("Open Recycle Bin", "Papierkorb öffnen"), () => SystemBridge.OpenTrash(Model.Places)))).Pad(18)).Arrives(2));
        if (Guide.Released.Value?.Failed is > 0 and var failed) list.Children.Add(Parts.Notice(L($"{failed.Counted(L("item", "Objekt"), L("items", "Objekte"))} not deleted", $"{failed.Counted(L("item", "Objekt"), L("items", "Objekte"))} nicht gelöscht"), "warning", Tone.Alert, Buttons.Side(L("Open Recycle Bin", "Papierkorb öffnen"), () => SystemBridge.OpenTrash(Model.Places))));
        if (report.Removal.HistoryProblem) list.Children.Add(Parts.Notice(L("History wasn’t saved. You can only restore from the Recycle Bin itself.", "Verlauf nicht gespeichert. Zurückholen geht nur im Papierkorb."), "warning", Tone.Alert));
        if (report.Trash.Failed > 0) list.Children.Add(Parts.Notice(L($"{report.Trash.Failed.Counted(L("item", "Objekt"), L("items", "Objekte"))} in the Recycle Bin protected or changed", $"{report.Trash.Failed.Counted(L("item", "Objekt"), L("items", "Objekte"))} im Papierkorb geschützt oder verändert"), "warning", Tone.Alert));
        if (report.Removal.Failed.Count > 0) list.Children.Add(Ui.Card(Failures(report.Removal.Failed).Pad(18)));
        // Was nur du entscheiden kannst, bleibt außerhalb des geführten Ablaufs.
        if (Guide.Mode == CleanMode.Thorough && !Guide.IsReleasing.Value)
            list.Children.Add(Parts.Notice(L("Need more space?", "Noch mehr Platz?"), "bulb", Tone.Accent, Buttons.Side(L("Large files", "Große Dateien"), () => { Model.StorageTab.Value = StorageTab.Large; Model.Open(Page.Storage); }), Buttons.Side(L("Apps", "Programme"), () => { Model.AppsTab.Value = AppsTab.Installed; Model.Open(Page.Apps); })));
        return list;
    }

    private static Control Failures(IReadOnlyList<RemovalFailure> failed)
    {
        var list = new StackPanel { Spacing = 10, Children = { Ui.Bold(L($"{failed.Count.Counted(L("item stayed", "Objekt blieb"), L("items stayed", "Objekte blieben"))} behind", $"{failed.Count.Counted(L("item stayed", "Objekt blieb"), L("items stayed", "Objekte blieben"))} liegen"), 14) } };
        foreach (var failure in failed.Take(20)) list.Children.Add(Ui.V(1, Ui.Medium(failure.Item.Title, 12), Ui.Soft(failure.Message, wraps: true)));
        if (failed.Count > 20) list.Children.Add(Ui.Soft(L($"and {failed.Count - 20} more", $"und {failed.Count - 20} weitere")));
        return list;
    }

    // Einzeln: dieselben Gruppen wie im geführten Ablauf, aber jede Datei von Hand gewählt.

    private static Control Single() => Parts.Results(Model.Cleanup, L("Look at temporary files", "Zwischendateien ansehen"), Model.ScanCleanup, () => Parts.Message(L("What can go?", "Was kann weg?"), actions: Buttons.Main(L("Scan", "Suchen"), Model.ScanCleanup)), _ =>
    {
        var items = Model.VisibleCleanup;
        if (items.Count == 0) return Parts.Message(L("All clean", "Alles sauber"), mood: Mood.Content, actions: Buttons.Side(L("Scan again", "Neu suchen"), Model.ScanCleanup));
        var picks = Model.CleanupSelection; var kinds = Enum.GetValues<CleanupKind>().Where(kind => items.Any(item => item.Kind == kind)).ToList();
        return Ui.V(0,
            Ui.Scroll(Ui.Card(Ui.Rows(kinds, kind =>
            {
                var mine = items.Where(item => item.Kind == kind).ToList();
                return Group(GuidedKinds.Of(kind).Symbol(), kind.Title(), kind.Text(), mine, item => item.Path, mine.Sum(item => item.Bytes), picks,
                    item => new SelectRow(picks, item.Path, item.Title, item.Bytes, about: () => Explanation.Of(item), tags: [item.InUseBy is { } user ? Ui.Tag(L($"{user} is running", $"{user} läuft"), Tone.Alert) : null, Parts.RiskBadge(item.Risk).Size(104)]));
            })).Pad(32, 0, 32, 24)).Fill(),
            new Live(() =>
            {
                var chosen = picks.All; var selected = items.Where(item => chosen.Contains(item.Path)).ToList();
                return Parts.ActionBar(selected.Count, selected.Sum(item => item.Bytes), () => Model.Review(new(L("Clean up these files?", "Diese Dateien aufräumen?"), selected.Select(item => new RemovalItem
                {
                    Path = item.Path, Title = item.Kind.Label(item.Title), Bytes = item.Bytes, Scope = RemovalScope.Cleanup, Stamp = item.Stamp, Risk = item.Risk, About = Explanation.Of(item),
                    Note = item.InUseBy is { } user ? L($"{user} is running. Better quit it first.", $"{user} läuft gerade. Besser vorher beenden.") : null,
                }).ToList())), extra: items.Any(item => item.Risk == Risk.Low) ? Buttons.Side(L("Select the safe ones", "Unbedenkliche auswählen"), () => picks.Add(items.Where(item => item.Risk == Risk.Low).Select(item => item.Path))) : null);
            }));
    });

    public static string Symbol(this GuidedKind kind) => kind switch
    {
        GuidedKind.Caches => "box", GuidedKind.Logs => "page", GuidedKind.Temporary => "hourglass", GuidedKind.Partials => "download", GuidedKind.Developer => "hammer", GuidedKind.Startup => "power", GuidedKind.Installers => "disc",
        GuidedKind.Duplicates => "copies", _ => "trash",
    };
}
