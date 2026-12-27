using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AbuCleaner.App;

/// <summary>Ruhende Fassung des Lichtraums für Blätter: dieselben Farben, ohne Bewegung.</summary>
public sealed class Backdrop : Control
{
    public Backdrop() { IsHitTestVisible = false; ActualThemeVariantChanged += (_, _) => InvalidateVisual(); }
    public override void Render(DrawingContext context)
    {
        var isDark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark; var area = new Rect(Bounds.Size); var strength = isDark ? .32 : .5; var reach = Math.Max(area.Width, area.Height);
        context.FillRectangle(new SolidColorBrush(Tone.Of(Tone.Canvas, isDark)), area);
        void Glow(uint color, double alpha, double x, double y, double size) => context.FillRectangle(new RadialGradientBrush
        {
            Center = new(x, y, RelativeUnit.Relative), GradientOrigin = new(x, y, RelativeUnit.Relative), RadiusX = new(reach * size, RelativeUnit.Absolute), RadiusY = new(reach * size, RelativeUnit.Absolute),
            GradientStops = { new(Tone.Hex(color, alpha), 0), new(Tone.Hex(color, 0), 1) },
        }, area);
        Glow(isDark ? 0x4C54F0u : 0xB4BBFFu, strength, 0, 0, .85); Glow(isDark ? 0x0FA59Eu : 0xA4ECE6u, strength * .8, 1, 1, .75); Glow(isDark ? 0x8A35D8u : 0xFFD2B8u, strength * .75, 1, 0, .6);
    }
}

/// <summary>Eine Fläche vor allem anderen. Dahinter ist nichts bedienbar, bis sie geschlossen ist.</summary>
public sealed class Overlay : Panel
{
    /// <summary>Was Escape tut, wenn kein Knopf dafür da ist.</summary>
    public Action? Dismiss { get; }
    private IInputElement? before;
    public Overlay(Control content, Action? dismiss = null, double radius = 22)
    {
        Dismiss = dismiss; Focusable = true; FocusAdorner = null; KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        var scrim = new Border { Background = new SolidColorBrush(Tone.Hex(0x05061A, .5)) };
        if (dismiss is not null) scrim.PointerPressed += (_, _) => dismiss();
        var card = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new(radius), Margin = new(24), BoxShadow = new(new BoxShadow { OffsetY = 18, Blur = 60, Color = Tone.Hex(0x02030F, .5) }),
            Child = new Border { ClipToBounds = true, CornerRadius = new(radius), Child = Ui.Z(new Backdrop(), content) },
        };
        Children.Add(scrim); Children.Add(card);
        if (Motion.IsStill || Motion.IsReduced) return;
        scrim.Opacity = 0; card.Opacity = 0;
        AttachedToVisualTree += (_, _) => Motion.Run(this, .28, x => { scrim.Opacity = x; card.Opacity = x; card.RenderTransform = new TranslateTransform(0, 22 * (1 - x)); });
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        before = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (!IsKeyboardFocusWithin) Focus(); }, Avalonia.Threading.DispatcherPriority.Loaded);
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); before?.Focus(); before = null; }
}

public static class Sheets
{
    private static AppModel Model => AppModel.Shared;

    // Rückfragen

    public static Control Ask(Question question)
    {
        void Close() => Model.Asks.Value = null;
        void Yes() { Close(); question.Yes(); }
        return Ui.V(10, Ui.Text(question.Title, 17, weight: FontWeight.SemiBold, wraps: true), Ui.Soft(question.Text, 13, true),
            // Bewusst ohne Eingabetaste: Entfernen soll nie aus Versehen passieren.
            Ui.H(10, Buttons.Side(L("Cancel", "Abbrechen"), Close).Escape(), question.IsRemoval ? Buttons.Removal(question.Button, Yes) : Buttons.Main(question.Button, Yes)).Right().Pad(0, 12, 0, 0)).Size(400).Pad(24);
    }
    public static Control Alert(string text) => Ui.V(10, Ui.Display("Abu Cleaner", 17), Ui.Soft(text, 13, true), Buttons.Main("OK", () => Model.Alert.Value = null).Enter().Escape().Right().Pad(0, 12, 0, 0)).Size(400).Pad(24);

    // Entfernen

    public static Control Removal() => new Live(() => Model.Flow.Value switch
    {
        Flow.Review review => Review(review.Plan),
        Flow.Working working => Working(working),
        Flow.Finished finished => Finished(finished.Report),
        Flow.Trash trash => Emptying(trash.Items),
        Flow.Emptied emptied => Emptied(emptied.Report),
        _ => null,
    }, () => Model.Flow.Value.GetType(), new(0, 14)).Size(600, 560);

    private static Control Heading(string title, string text) => Ui.V(6, Ui.Text(title, 18, weight: FontWeight.SemiBold, wraps: true), Ui.Soft(text, 13, true)).Pad(24, 24, 24, 14);
    private static Control Look(string path, string title) => Buttons.Symbol("eye", L($"Preview {title}", $"Vorschau von {title}"), () => Model.Preview.Value = path);

    private static Control Review(RemovalPlan plan)
    {
        var risks = plan.Items.Select(item => item.Risk).ToList();
        // Programme verschwinden sofort, alles andere kommt zuerst in den Papierkorb.
        var how = !plan.HasProgram ? L("The space is freed once you empty the Recycle Bin.", "Frei wird der Platz erst beim Leeren des Papierkorbs.") : plan.Items.Count == 1 ? L("The app uninstalls itself.", "Das Programm deinstalliert sich selbst.") : L("The app uninstalls itself and its leftovers go to the Recycle Bin.", "Das Programm deinstalliert sich selbst, die Reste kommen in den Papierkorb.");
        return Ui.V(0,
            Heading(plan.Title, $"{plan.Items.Count.Counted(L("item", "Objekt"), L("items", "Objekte"))} · {plan.Bytes.Size()}. {how}"),
            Ui.V(6, Enum.GetValues<Risk>().Where(risks.Contains).Select(risk => (Control)Ui.H(8, Parts.RiskBadge(risk), Ui.Text($"{risks.Count(other => other == risk)}×", 12), Ui.Soft(risk.Text(), wraps: true).Fill())).ToArray()).Pad(24, 0, 24, 14),
            Ui.Card(Ui.Scroll(Ui.Rows(plan.Items, item => Ui.H(12,
                Ui.V(2, Ui.Text(item.Title, 13, weight: FontWeight.Medium, wraps: true), item.Program is { } app ? Ui.Soft(app.Folder is { } folder ? Model.Places.Short(folder) : app.Publisher, 11, true) : item.Startup is not null ? Ui.Soft(L("Startup entry", "Eintrag im Autostart"), 11) : Ui.Soft(Model.Places.Short(item.Path), 11, true).Tip(item.Path),
                    item.Note is null ? null : Ui.Text(item.Note, 11, item.Twin is null && item.Companion is null ? Tone.Alert : Tone.Accent, wraps: true)).Fill(),
                Parts.RiskBadge(item.Risk, true), Ui.Text(item.Bytes.Size(), 12), item.About is { } about ? new AboutButton(item.Title, item.Program is null && item.Startup is null ? item.Path : null, () => about) : null,
                item.Program is null && item.Startup is null ? Look(item.Path, item.Title) : null).Pad(16, 8)))).Pad(24, 0).Fill(),
            plan.Hint is null ? null : Parts.Notice(plan.Hint, "warning", Tone.Alert).Pad(24, 12, 24, 0),
            Ui.H(10, Buttons.Side(L("Cancel", "Abbrechen"), Model.CloseFlow).Escape(), Buttons.Removal(plan.HasProgram ? L("Uninstall", "Deinstallieren") : L("Move to Recycle Bin", "In den Papierkorb"), Model.ConfirmRemoval)).Right().Pad(24));
    }

    private static Control Working(Flow.Working work)
    {
        var bar = new Bar(0, 260, isLive: true).Center(); var count = Ui.Soft("", 13).Centered();
        return Ui.Z(new Ticker(.1, () => { var done = Math.Min(work.Meter.Now.Files, work.Total); bar.Share = done / (double)Math.Max(1, work.Total); count.Text = L($"{done} of {work.Total}", $"{done} von {work.Total}"); }),
            Ui.V(14, new Stage(Mood.Searching).Pad(0, 0, 0, 14), bar, Ui.Display(work.Title, 14).Centered(), count).Middle());
    }

    private static Control Finished(RemovalReport report)
    {
        var binned = report.Removed.Where(entry => entry.Kind == HistoryKind.File).ToList(); var hasProgram = report.Removed.Any(entry => entry.Kind == HistoryKind.Program); var restorable = report.Removed.Where(entry => entry.CanRestore).ToList();
        var size = binned.Sum(entry => entry.Bytes).Size();
        var title = report.Removed.Count == 0 ? L("Nothing removed", "Nichts entfernt") : hasProgram ? L("App uninstalled", "Programm deinstalliert") : binned.Count == 0 ? L("Entry removed", "Eintrag entfernt") : L($"{size} in the Recycle Bin", $"{size} im Papierkorb");
        return Ui.V(14, Ui.Spacer(), new Stage(report.Removed.Count > 0 ? Mood.Content : Mood.Awake), Ui.Display(title, 18).Centered().Pad(0, 8, 0, 0),
            binned.Count == 0 ? null : Ui.Soft(hasProgram ? L($"{size} of leftovers in the Recycle Bin. The space is freed when you empty it.", $"{size} an Resten im Papierkorb. Frei werden sie beim Leeren.") : L("The space is freed once you empty it.", "Frei wird der Platz erst beim Leeren."), 13, true).Centered().AtMost(400),
            report.HistoryProblem ? Parts.Notice(L("History wasn’t saved. You can only restore from the Recycle Bin itself.", "Verlauf nicht gespeichert. Zurückholen geht nur im Papierkorb."), "warning", Tone.Alert) : null,
            report.Failed.Count > 0 ? Failures(report) : null, Ui.Spacer(),
            Ui.H(10, restorable.Count > 0 ? Buttons.Side(L("Undo", "Rückgängig"), () => { Model.CloseFlow(); Model.Restore(restorable); }) : null, binned.Count > 0 ? Buttons.Side(L("Open Recycle Bin", "Papierkorb öffnen"), () => SystemBridge.OpenTrash(Model.Places)) : null, Ui.Spacer(), Buttons.Main(L("Done", "Fertig"), Model.CloseFlow).Enter().Escape())).Pad(24);
    }

    private static Control Failures(RemovalReport report) => Ui.Card(Ui.V(10, Ui.Bold(L($"{report.Failed.Count.Counted(L("item stayed", "Objekt blieb"), L("items stayed", "Objekte blieben"))} behind", $"{report.Failed.Count.Counted(L("item stayed", "Objekt blieb"), L("items stayed", "Objekte blieben"))} liegen")),
        Ui.Scroll(Ui.Rows(report.Failed, failure => Ui.H(8, Ui.V(1, Ui.Medium(failure.Item.Title, 12), Ui.Soft(failure.Message, wraps: true)).Fill(),
            failure.NeedsPermission && failure.Item.Program is null ? Buttons.Side(L("Show in Explorer", "Im Explorer zeigen"), () => SystemBridge.Reveal(failure.Item.Path)) : null), false, 8)).AtMost(height: 130)).Pad(14));

    private static Control Emptying(IReadOnlyList<TrashItem> items)
    {
        var understood = new State<bool>(false); var check = new Check(false, L("I don’t need any of this anymore", "Ich brauche nichts davon mehr"), on => understood.Value = on);
        return Ui.V(0,
            Heading(L("Empty the Recycle Bin for good?", "Papierkorb endgültig leeren?"), L($"{items.Count.Counted(L("item", "Objekt"), L("items", "Objekte"))} · {items.Sum(item => item.Bytes).Size()}. This can’t be undone.", $"{items.Count.Counted(L("item", "Objekt"), L("items", "Objekte"))} · {items.Sum(item => item.Bytes).Size()}. Das lässt sich nicht rückgängig machen.")),
            Ui.Card(Ui.Scroll(Ui.Rows(items, item => Ui.H(12, Ui.V(2, Ui.Medium(item.Name), Ui.Soft(L($"Was in {Model.Places.Short(Path.GetDirectoryName(item.Origin) ?? item.Origin)}", $"Früher in {Model.Places.Short(Path.GetDirectoryName(item.Origin) ?? item.Origin)}"), 11).Tip(item.Origin)).Fill(), Ui.Text(item.Bytes.Size(), 12),
                new AboutButton(item.Name, item.Path, () => Explanation.Trash(Model.Places, item)), Look(item.Path, item.Name)).Pad(16, 8)))).Pad(24, 0).Fill(),
            Ui.H(8, check, new Tap(Ui.Text(L("I don’t need any of this anymore", "Ich brauche nichts davon mehr")), () => check.IsChecked = check.IsChecked != true, false)).Left().Pad(24, 14, 24, 0),
            Ui.H(10, Buttons.Side(L("View in Explorer", "Im Explorer ansehen"), () => SystemBridge.OpenTrash(Model.Places)), Ui.Spacer(), Buttons.Side(L("Cancel", "Abbrechen"), Model.CloseFlow).Escape(), new Live(() => Buttons.Removal(L("Delete permanently", "Endgültig löschen"), Model.ConfirmEmptying, understood.Value))).Pad(24));
    }

    private static Control Emptied(TrashReport report) => Ui.V(14, Ui.Spacer(), new Stage(report.Failed == 0 ? Mood.Content : Mood.Awake), Ui.Display(report.Deleted.Count == 0 ? L("Nothing deleted", "Nichts gelöscht") : L($"{report.Bytes.Size()} deleted", $"{report.Bytes.Size()} gelöscht"), 18).Centered().Pad(0, 8, 0, 0),
        Ui.Soft(report.Failed == 0 ? L("The space is free again.", "Der Platz ist frei.") : L($"{report.Failed.Counted(L("item stayed", "Objekt blieb"), L("items stayed", "Objekte blieben"))} behind. Empty the rest in Explorer.", $"{report.Failed.Counted(L("item stayed", "Objekt blieb"), L("items stayed", "Objekte blieben"))} liegen. Leere den Rest im Explorer."), 13, true).Centered().AtMost(400), Ui.Spacer(),
        Buttons.Main(L("Done", "Fertig"), Model.CloseFlow).Enter().Escape().Right()).Pad(24);

    // Einstellungen

    public static Control Settings()
    {
        void Close() => Model.ShowsSettings.Value = false;
        return Ui.V(0, Ui.V(18, Ui.Display(L("Settings", "Einstellungen"), 18), LanguagePicker(), LookPicker(), Preferences(), Ui.Soft(L("Your data stays on your PC. Only the network test uses the internet.", "Deine Daten bleiben auf dem PC. Nur der Netzwerktest nutzt das Internet."))).Pad(24, 24, 24, 0),
            Ui.H(10, Buttons.Side(L("Introduction", "Einführung"), () => { Close(); Model.Settings.IntroStep.Value = 0; Model.Settings.IntroDone.Value = false; }), Ui.Spacer(), Buttons.Main(L("Done", "Fertig"), Close).Enter().Escape()).Pad(24)).Size(640);
    }

    /// <summary>Die Namen stehen immer in ihrer eigenen Sprache, damit jeder zurückfindet.</summary>
    private static Control LanguagePicker() => Ui.Card(Ui.H(16, new Icon("globe", 17, Tone.Accent).Size(24), Ui.Medium(L("Language", "Sprache")).Fill(), new TabPicker<Language>(Model.Settings.Language, (Language.English, "English"), (Language.German, "Deutsch"))).Pad(16, 11));

    /// <summary>Gilt nur für Abu Cleaner.</summary>
    private static Control LookPicker() => Ui.Card(Ui.H(16, new Icon("contrast", 17, Tone.Accent).Size(24), Ui.Medium(L("Appearance", "Aussehen")).Fill(), new TabPicker<Look>(Model.Settings.Look, (App.Look.System, L("Same as Windows", "Wie Windows")), (App.Look.Light, L("Light", "Hell")), (App.Look.Dark, L("Dark", "Dunkel")))).Pad(16, 11));

    /// <summary>Die drei Wünsche, in der Einführung und in den Einstellungen gleich.</summary>
    public static Control Preferences()
    {
        static Control Row(string symbol, string title, string? text, State<bool> state) => Ui.H(16, new Icon(symbol, 17, Tone.Accent).Size(24), Ui.V(2, Ui.Medium(title), text is null ? null : Ui.Soft(text)).Fill(), new Live(() => new Switch(state.Value, on => state.Value = on).Says(title))).Pad(16, 11);
        return Ui.Card(Ui.V(0, Row("tray", L("Icon next to the clock", "Symbol neben der Uhr"), null, Model.Settings.ShowsTray), Ui.Divider(), Row("bell", L("Notify me when done", "Mitteilung, wenn fertig"), null, Model.Settings.Notifies), Ui.Divider(), Row("star", L("Simple mode", "Einfacher Modus"), L("Just the essentials", "Nur das Wichtigste"), Model.Settings.SimpleMode)));
    }

    // Von außen geöffnet: ins Fenster gezogen oder über das Kontextmenü im Explorer

    public static Control Inspect(IReadOnlyList<string> paths)
    {
        var sizes = new State<IReadOnlyDictionary<string, long>>(new Dictionary<string, long>()); var stop = new CancellationTokenSource();
        void Go(Action? next = null) { Model.Inspected.Value = []; next?.Invoke(); }
        void Search(string folder, Action next) => Go(() => { if (Model.IsSearchable(folder)) next(); });
        var folder = paths.Count == 1 && Fs.IsFolder(paths[0]) ? paths[0] : null; var program = paths.Count == 1 && SafetyPolicy.Extension(paths[0]).ToLowerInvariant() is "exe" or "lnk" ? paths[0] : null;
        var files = paths.Where(path => Fs.Stat(path) is { IsDirectory: false }).ToList();
        static Control Action(string symbol, string title, Action action) => new Tap(new HoverRow(Ui.H(14, new Icon(symbol, 18, Tone.Accent).Size(24), Ui.Medium(title).Fill(), new Icon("right", 12, Tone.InkSoft, 2.4))) { Padding = new(16, 11) }, action, false).Says(title);
        var actions = new List<Control>();
        if (folder is not null)
        {
            actions.Add(Action("drive", L("What’s taking up space?", "Was braucht Platz?"), () => Search(folder, () => { Model.StorageTab.Value = StorageTab.Folders; Model.Open(Page.Storage); Model.ScanStorage(folder); })));
            actions.Add(Action("copies", L("Identical files", "Gleiche Dateien"), () => Search(folder, () => { Model.DuplicateFolder.Value = folder; Model.DuplicateTab.Value = DuplicateTab.Exact; Model.Open(Page.Duplicates); Model.ScanDuplicates(); })));
            actions.Add(Action("photo", L("Similar photos", "Ähnliche Fotos"), () => Search(folder, () => { Model.DuplicateFolder.Value = folder; Model.DuplicateTab.Value = DuplicateTab.Photos; Model.Open(Page.Duplicates); Model.ScanPhotos(); })));
        }
        else
        {
            if (program is not null) actions.Add(Action("grid", L("Uninstall app…", "Programm deinstallieren …"), () => Go(() => Model.OpenApp(SafetyPolicy.Extension(program).Equals("lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget.Read(program) ?? program : program))));
            if (files.Count > 0)
                actions.Add(Action("trash", files.Count == 1 ? L("Remove file…", "Datei entfernen …") : L($"Remove {files.Count} files…", $"{files.Count} Dateien entfernen …"), () => Go(() =>
                {
                    var found = files.Select(path => Fs.Stat(path) is { } facts ? FoundFile.Of(path, facts) : null).OfType<FoundFile>().ToList();
                    Model.Review(new(L("Remove these files?", "Diese Dateien entfernen?"), found.Select(file => Files.Removal(file)).ToList(), Files.CloudHint(found)));
                })));
            if (actions.Count == 0) actions.Add(Ui.Soft(L("One folder at a time, please.", "Bitte nur einen Ordner auf einmal."), 13).Pad(16));
        }
        async void Measure()
        {
            foreach (var path in paths)
            {
                try { var size = await Task.Run(() => Walker.Size(path, null, stop.Token).Bytes); sizes.Value = new Dictionary<string, long>(sizes.Peek) { [path] = size }; }
                catch (OperationCanceledException) { return; }
            }
        }
        var sheet = Ui.V(16,
            Ui.H(14, new CoreMark(Mood.Searching, 54), Ui.V(3, Ui.Display(paths.Count == 1 ? Fs.NameOf(paths[0]) : paths.Count.Counted(L("item", "Objekt"), L("items", "Objekte")), 18), new Live(() => Ui.Soft(sizes.Value.Count < paths.Count ? L("Measuring…", "Wird gemessen …") : L($"Takes up {sizes.Value.Values.Sum().Size()}", $"Belegt {sizes.Value.Values.Sum().Size()}"), 13))).Middle().Fill()),
            Ui.Card(Ui.Scroll(Ui.Rows(paths, path => Ui.H(12, Parts.FileIcon(path), Ui.V(2, Ui.Medium(Fs.NameOf(path)), Ui.Soft(Model.Places.Short(Path.GetDirectoryName(path) ?? path), 11).Tip(path)).Fill(),
                new Live(() => Ui.Text(sizes.Value.TryGetValue(path, out var size) ? size.Size() : "…")), Parts.FileButtons(path, Fs.NameOf(path))).Pad(16, 9))).AtMost(height: 190)),
            Ui.Card(Ui.Rows(actions, action => action)), Buttons.Side(L("Close", "Schließen"), () => Go()).Escape().Right()).Size(512).Pad(24);
        sheet.AttachedToVisualTree += (_, _) => Measure(); sheet.DetachedFromVisualTree += (_, _) => stop.Cancel();
        return sheet;
    }

    // Vorschau: zeigt eine Datei, ohne sie je zu öffnen oder auszuführen

    private static readonly HashSet<string> TextKinds = ["txt", "md", "log", "csv", "json", "xml", "ini", "cfg", "conf", "yml", "yaml", "htm", "html", "css", "js", "ts", "cs", "py", "bat", "cmd", "ps1", "reg", "srt", "tex"];
    private const int TextLimit = 64 << 10;

    public static Control Preview(string path)
    {
        var name = Fs.NameOf(path); var facts = Fs.Stat(path); var view = new Border { CornerRadius = new(12), ClipToBounds = true, MinWidth = 420, MinHeight = 220, Child = Ui.Busy(24) }.Tint(Border.BackgroundProperty, Tone.At(Tone.Canvas, .7)); var size = Ui.Soft(facts?.Size.Size() ?? L("No longer there", "Nicht mehr da"));
        async void Load(object? sender, VisualTreeAttachmentEventArgs e)
        {
            view.AttachedToVisualTree -= Load;
            var extension = SafetyPolicy.Extension(path).ToLowerInvariant(); var canRead = facts is { IsDirectory: false, IsCloudOnly: false };
            if (facts is { IsDirectory: true }) { size.Text = L("Measuring…", "Wird gemessen …"); size.Text = (await Task.Run(() => Walker.Size(path).Bytes)).Size(); }
            if (canRead && TextKinds.Contains(extension) && await Task.Run(() => Lines(path)) is { } text)
            {
                view.Child = new ScrollViewer { MaxHeight = 460, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = Ui.Text(text, 12).Pad(16) };
                ((TextBlock)((ScrollViewer)view.Child).Content!).FontFamily = Ui.Mono; ((TextBlock)((ScrollViewer)view.Child).Content!).TextTrimming = TextTrimming.None; view.Width = 680;
                return;
            }
            if (canRead && await Task.Run(() => Images.Read(path, 1400)) is { } picture) { view.Child = new Image { Source = picture, MaxWidth = 820, MaxHeight = 500, StretchDirection = StretchDirection.DownOnly }; return; }
            view.Child = Ui.V(12, Parts.FileIcon(path, 56).Center(), facts is { IsCloudOnly: true } ? Ui.Soft(L("Only in OneDrive", "Liegt nur in OneDrive"), 13).Centered() : null).Middle();
        }
        view.AttachedToVisualTree += Load;
        return Ui.V(14, Ui.H(24, Ui.V(3, Ui.Display(name, 16).AtMost(520).Tip(name).Left(), size).Fill(), Buttons.Symbol("close", L("Close", "Schließen"), () => Model.Preview.Value = null).Escape()), view,
            Ui.H(10, facts is null ? null : Ui.Soft(L($"Modified {facts.Value.ModifiedTime.Day()}", $"Geändert am {facts.Value.ModifiedTime.Day()}")), Ui.Spacer(), Buttons.Side(L("Show in Explorer", "Im Explorer zeigen"), () => SystemBridge.Reveal(path)))).Pad(20);
    }
    private static string? Lines(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var bytes = new byte[TextLimit]; var count = file.ReadAtLeast(bytes, TextLimit, false);
            using var reader = new StreamReader(new MemoryStream(bytes, 0, count), true); var text = reader.ReadToEnd();
            return text.Contains('\0') ? null : string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Take(400));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
