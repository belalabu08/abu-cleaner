using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AbuCleaner.App;

/// <summary>Bausteine rund um Ordner und persönliche Dateien.</summary>
public static class Files
{
    private static AppModel Model => AppModel.Shared;

    private static Pill MenuButton(string text, string? symbol, string name, params MenuItem[] items)
    {
        var pill = new Pill(Ui.H(7, symbol is null ? null : new Icon(symbol, 15, Tone.Accent), Ui.Medium(text).AtMost(190), new Icon("down", 10, Tone.InkSoft, 3)), Pill.Look.Side, null).Says($"{name}: {text}");
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var item in items) menu.Items.Add(item);
        pill.Flyout = menu;
        return pill;
    }
    private static MenuItem Item(string text, Action action, bool? isOn = null)
    {
        var item = new MenuItem { Header = text };
        if (isOn is { } on) { item.ToggleType = MenuItemToggleType.Radio; item.IsChecked = on; }
        item.Click += (_, _) => action();
        return item;
    }

    /// <summary>Ordnerwahl für alle Suchen.</summary>
    public static Control FolderMenu(string folder, Action<string> choose) =>
        MenuButton(Model.Places.Name(folder), "folder", L("Folder", "Ordner"), Item(L("Entire home folder", "Ganzer Benutzerordner"), () => choose(Model.Places.Home)), Item(L("Choose folder…", "Ordner wählen …"), () => Model.ChooseFolder(choose))).Tip(folder);
    public static Control ChoiceMenu<T>(string title, State<T> state, Action? changed, params (T Value, string Name)[] choices) =>
        MenuButton(choices.First(choice => Equals(choice.Value, state.Value)).Name, null, title, choices.Select(choice => Item(choice.Name, () => { if (Equals(state.Peek, choice.Value)) return; state.Value = choice.Value; changed?.Invoke(); }, Equals(choice.Value, state.Value))).ToArray()).Tip(title);

    public static RemovalItem Removal(FoundFile file, Risk? risk = null, string? twin = null, string? companion = null) => new()
    {
        Path = file.Path, Title = file.Name, Bytes = file.Bytes, Scope = RemovalScope.PersonalFile, Stamp = file.Stamp, Twin = twin, Companion = companion, Risk = file.IsInCloud ? Risk.High : risk ?? RiskText.OfFile(file.Path),
        Note = file.IsInCloud ? L("OneDrive: disappears from all your devices.", "OneDrive: verschwindet auf allen Geräten.") : null,
        About = Explanation.File(Model.Places, file.Path, file.IsInCloud, twin is null ? null : Fs.NameOf(twin), companion is null ? null : Fs.NameOf(companion)),
    };
    public static string? CloudHint(IEnumerable<FoundFile> files) => files.Any(file => file.IsInCloud) ? L("Files in OneDrive disappear from all your devices.", "Dateien in OneDrive verschwinden auf allen deinen Geräten.") : null;
    public static Control? CloudTag(FoundFile file) => file.IsInCloud ? Ui.Tag("OneDrive") : null;
    public static Control? Unreadable(int count) => count > 0 ? Parts.Notice(L($"{count.ToString("N0", Culture)} couldn’t be read", $"{count.ToString("N0", Culture)} nicht lesbar"), "lock", Tone.Caution) : null;

    public static Control Row(FoundFile file) => new SelectRow(Model.FileSelection, file.Path, file.Name, file.Bytes, $"{Model.Places.Short(Path.GetDirectoryName(file.Path)!)} · {file.Modified.Day()}", about: () => Explanation.File(Model.Places, file.Path, file.IsInCloud), tags: CloudTag(file));

    public static Control Bar(StorageMap map) => new Live(() =>
    {
        var chosen = Model.FileSelection.All; var selected = map.LargeFiles.Concat(map.Kinds.SelectMany(kind => kind.Largest)).Where(file => chosen.Contains(file.Path)).DistinctBy(file => file.Path, Fs.PathComparer).ToList();
        return Parts.ActionBar(selected.Count, selected.Sum(file => file.Bytes), () => Model.Review(new(L("Remove these files?", "Diese Dateien entfernen?"), selected.Select(file => Removal(file)).ToList(), CloudHint(selected))));
    });
}

public static class StorageScreen
{
    private static AppModel Model => AppModel.Shared;
    private static void Again() => Model.ScanStorage(Model.StorageRoot);

    public static Control Make()
    {
        var oldest = new State<bool>(false);
        return Ui.V(0,
            new Live(() => Parts.Header(L("Storage", "Speicher"), L("What takes up how much space", "Was wie viel Platz braucht"), Model.Storage.State.Value != ScanState.Done ? [] : [Files.FolderMenu(Model.StorageRoot, Model.ScanStorage), Buttons.Side(L("Measure again", "Neu messen"), Again)])),
            Parts.Results(Model.Storage, L("Measuring folders", "Ordner messen"), Again, () => Parts.Message(L("Where’s all the space?", "Wo steckt der Platz?"), actions: [Files.FolderMenu(Model.StorageRoot, Model.ScanStorage), Buttons.Main(L("Measure", "Messen"), Again)]), map => Ui.V(0,
                Parts.SubBar(new TabPicker<StorageTab>(Model.StorageTab, (StorageTab.Folders, L("Folders", "Ordner")), (StorageTab.Kinds, L("File types", "Dateitypen")), (StorageTab.Large, L("Large files", "Große Dateien"))),
                    new Live(() => Model.StorageTab.Value != StorageTab.Large || map.LargeFiles.Count == 0 ? null : Ui.H(14, Ui.Soft($"{map.LargeFiles.Count.Counted(L("file", "Datei"), L("files", "Dateien"))} · {map.LargeFiles.Sum(file => file.Bytes).Size()}", 13),
                        Files.ChoiceMenu(L("Sort by", "Reihenfolge"), oldest, null, (false, L("Largest first", "Größte zuerst")), (true, L("Oldest first", "Älteste zuerst")))))),
                new Live(() => Model.StorageTab.Value switch { StorageTab.Folders => new FolderView(map), StorageTab.Kinds => Kinds(map), _ => Large(map, oldest.Value) }, () => Model.StorageTab.Value, new(0, 14)).Fill())).Fill());
    }

    private static Control Large(StorageMap map, bool oldestFirst)
    {
        if (map.LargeFiles.Count == 0) return Parts.Message(L($"Nothing of {StorageMapper.LargeLimit.Size()} or more", $"Nichts ab {StorageMapper.LargeLimit.Size()}"), mood: Mood.Content);
        var files = oldestFirst ? map.LargeFiles.OrderBy(file => file.Modified).ToList() : map.LargeFiles;
        return Ui.V(0, Ui.Scroll(Ui.Card(Ui.Rows(files, Files.Row)).Pad(32, 0, 32, 24)).Fill(), Files.Bar(map));
    }

    /// <summary>Dateitypen als Schichten. Unter dem Zeiger nennt die Zahl daneben den einzelnen Typ.</summary>
    private static Control Kinds(StorageMap map)
    {
        var kinds = map.Kinds.Where(usage => usage.Bytes > 0).OrderByDescending(usage => usage.Bytes).ToList(); var total = Math.Max(1, kinds.Sum(usage => usage.Bytes));
        if (kinds.Count == 0) return Parts.Message(L("No files", "Keine Dateien"));
        var highlighted = new State<string?>(null); var isOpen = kinds.ToDictionary(usage => usage.Kind, _ => new State<bool>(false));
        void Toggle(FileKind kind) { foreach (var (other, state) in isOpen) state.Value = other == kind && !state.Peek; }
        return Ui.V(0,
            new NightStage(Ui.H(28, new VesselView("typen", kinds.Select(usage => new Stratum(usage.Kind.ToString(), usage.Kind.Title(), usage.Bytes, Tone.Kind(usage.Kind))).ToList(), highlighted, showsNames: true, key: "typen", select: id => Toggle(Enum.Parse<FileKind>(id))).Size(300, 156),
                new Live(() =>
                {
                    var shown = kinds.FirstOrDefault(usage => usage.Kind.ToString() == highlighted.Value);
                    return Ui.V(3, Ui.Display((shown?.Bytes ?? kinds.Sum(usage => usage.Bytes)).Size(), 36), Ui.Soft(shown?.Kind.Title() ?? $"in {kinds.Sum(usage => usage.Files).Counted(L("file", "Datei"), L("files", "Dateien"))}", 13));
                }).Middle().Fill()).Pad(16)).Pad(32, 0, 32, 16),
            Ui.Scroll(Ui.Card(Ui.Rows(kinds, usage => Ui.V(0,
                new Tap(new LegendRow(highlighted, usage.Kind.ToString(), Ui.H(12, Ui.Swatch(Tone.Kind(usage.Kind)), Ui.Medium(usage.Kind.Title()), Ui.Soft(usage.Files.Counted(L("file", "Datei"), L("files", "Dateien"))), Ui.Spacer(), Ui.Soft((usage.Bytes / (double)total).Share()), Ui.Bold(usage.Bytes.Size()).Size(88).AlignEnd(),
                    new OpenArrow(isOpen[usage.Kind])).Pad(8), radius: 0), () => Toggle(usage.Kind), false).Says($"{usage.Kind.Title()}, {usage.Bytes.Size()}"),
                new Live(() => !isOpen[usage.Kind].Value ? null : new Border { Child = usage.Largest.Count == 0 ? Ui.Soft(L("Only small files or media libraries", "Nur kleine Dateien oder Mediatheken")).Pad(14) : Ui.Rows(usage.Largest, Files.Row) }.Tint(Border.BackgroundProperty, Tone.At(Tone.Canvas, .6)), () => isOpen[usage.Kind].Value, new(0, -6))))).Pad(32, 0, 32, 24)).Fill(),
            Files.Bar(map));
    }
}

/// <summary>Ein Ordner, ein Paket oder eine Datei in der Speicheransicht. Nur Ordner lassen sich öffnen, alles andere zeigt die Vorschau.</summary>
public sealed record MapEntry(string Path, string Title, long Bytes, bool Opens, Color Color);

/// <summary>Eine Ordnerebene, fertig für Lichtspeicher und Liste.</summary>
internal sealed class MapLevel
{
    public const string RestId = "rest";
    public readonly string Path; public readonly long Bytes; public readonly int Files;
    public readonly IReadOnlyList<MapEntry> Entries;
    /// <summary>Was keinem Eintrag gehört: viele kleine Dateien.</summary>
    public readonly long Rest;
    public readonly IReadOnlyList<Stratum> Strata;

    public MapLevel(FolderNode folder, IReadOnlyList<FoundFile> files, Places places)
    {
        Path = folder.Path; Bytes = folder.Bytes; Files = folder.Files;
        var used = new Dictionary<string, int>();
        Entries = folder.Children.Select(child => (child.Path, child.Bytes, Opens: !child.IsPackage)).Concat(files.Select(file => (file.Path, file.Bytes, Opens: false))).Where(item => item.Bytes > 0).OrderByDescending(item => item.Bytes).Select(item =>
        {
            // Jeder Bereich behält seine Farbe aus der Übersicht, egal wie tief man hineingeht.
            StorageCategory? category = Enum.GetValues<StorageCategory>().Cast<StorageCategory?>().FirstOrDefault(known => known!.Value.Folders(places).Any(place => Fs.Same(item.Path, place) || Fs.Relative(item.Path, place) is not null));
            var isHidden = item.Path.Contains(System.IO.Path.DirectorySeparatorChar + "."); var group = category?.ToString() ?? (isHidden ? "versteckt" : "eigene"); var step = used.GetValueOrDefault(group);
            used[group] = step + 1;
            return new MapEntry(item.Path, places.Name(item.Path), item.Bytes, item.Opens, Tone.Folder(category, isHidden, step));
        }).ToList();
        Rest = Math.Max(0, folder.Bytes - Entries.Sum(entry => entry.Bytes));
        // Was nur ein Strich wäre, wird eine gemeinsame Schicht. In der Liste steht trotzdem alles.
        var shown = Entries.Take(9).TakeWhile(entry => entry.Bytes >= folder.Bytes * .012).ToList(); var small = Entries.Skip(shown.Count).ToList(); var others = Rest + small.Sum(entry => entry.Bytes);
        Strata = [.. shown.Select(entry => new Stratum(entry.Path, entry.Title, entry.Bytes, entry.Color)), .. others > 0 ? [new Stratum(RestId, small.Count == 0 ? L("Small files", "Kleine Dateien") : L("Everything smaller", "Alles Kleinere"), others, Tone.Hex(0x474D80))] : Array.Empty<Stratum>()];
    }
}

/// <summary>Links der Lichtspeicher, rechts dieselben Einträge der Größe nach. Beides öffnet mit einem Klick die nächste Ebene.</summary>
public sealed class FolderView : Decorator
{
    private const double Column = 68, Gap = 38;
    private static AppModel Model => AppModel.Shared;
    // Bleibt beim Neuaufbau der Seite erhalten, damit nach dem Aufräumen nichts neu einfliegt.
    private static StorageMap? shownMap; private static MapLevel? kept; private static (double, double)? keptOrigin;

    private readonly StorageMap map;
    private readonly State<MapLevel?> level = new(null); private readonly State<VolumeInfo?> volume = new(null);
    private readonly State<string?> hovered = new(null), lit = new(null);
    /// <summary>Aus welchem Bereich der vorigen Ebene die jetzige hervorgeht.</summary>
    private (double, double)? origin;
    private (string, long) asked;

    public FolderView(StorageMap map)
    {
        this.map = map;
        if (shownMap == map && kept is not null) { level.Value = kept; origin = keptOrigin; }
        shownMap = map;
        // Kleine Einträge haben keine eigene Schicht, dann leuchtet die gemeinsame.
        string? Layer() => hovered.Peek is not { } id ? null : level.Peek?.Strata.Any(stratum => stratum.Id == id) == true ? id : MapLevel.RestId;
        hovered.Changed += () => lit.Value = Layer();
        lit.Changed += () => { if (lit.Peek != Layer()) hovered.Value = lit.Peek; };
        volume.Value = VolumeInfo.Read(Model.Places, map.Root.Path);
        Child = new Live(Make);
    }

    private List<FolderNode> Trail()
    {
        var nodes = new List<FolderNode> { map.Root };
        foreach (var path in Model.FolderPath.Value) { if (nodes[^1].Children.FirstOrDefault(child => Fs.Same(child.Path, path)) is not { } next) break; nodes.Add(next); }
        return nodes;
    }

    private async void Load(FolderNode folder)
    {
        if (asked == (folder.Path, folder.Bytes)) return;
        var mine = asked = (folder.Path, folder.Bytes);
        var files = await Task.Run(() => new StorageMapper(Model.Places).FilesIn(folder.Path).Where(file => file.Bytes >= 1_000_000).ToList());
        if (mine != asked) return;
        hovered.Value = null;
        var next = new MapLevel(folder, files, Model.Places);
        volume.Value = VolumeInfo.Read(Model.Places, map.Root.Path);
        if (level.Peek is { } old && !Fs.Same(old.Path, next.Path)) origin = Origin(next, old);
        kept = next; keptOrigin = origin;
        level.Value = next;
    }

    /// <summary>Hinein wächst der Ordner aus seiner Schicht, zurück schrumpft er wieder auf sie.</summary>
    private static (double, double)? Origin(MapLevel next, MapLevel old)
    {
        static (double From, double To)? Span(string folder, MapLevel level) => VesselView.Spans(level.Strata, null).Where(span => Fs.Same(span.Stratum.Id, folder)).Select(span => ((double, double)?)(span.From, Math.Max(span.To, span.From + .01))).FirstOrDefault();
        if (Span(next.Path, old) is { } inside) return inside;
        return Span(old.Path, next) is { } outside ? (-outside.From / (outside.To - outside.From), (1 - outside.From) / (outside.To - outside.From)) : null;
    }

    private void Open(string id)
    {
        if (level.Peek?.Entries.FirstOrDefault(entry => entry.Path == id) is not { } entry) return;
        if (entry.Opens) Model.FolderPath.Value = [.. Model.FolderPath.Peek, entry.Path]; else Model.Preview.Value = entry.Path;
    }
    private static void Up(int index) => Model.FolderPath.Value = Model.FolderPath.Peek.Take(index).ToList();

    private Control Make()
    {
        var trail = Trail(); var folder = trail[^1]; var isInside = Fs.Same(folder.Path, Model.Places.AppData) || Fs.Relative(folder.Path, Model.Places.AppData) is not null;
        Load(folder);
        return Ui.V(14, Ui.H(16, new Live(() => Stage(trail)).Fill(), new Live(List, () => level.Value?.Path, new(0, 10)).Size(312)).Stretch().Fill(), isInside ? Parts.Notice(L("Apps keep their data here. Please don’t delete anything by hand.", "Hier liegen App-Daten. Bitte nichts von Hand löschen.")) : null).Pad(32, 0, 32, 28);
    }

    /// <summary>Links der ganze Speicher mit Pegel, rechts der offene Ordner in Schichten. Dazwischen zeigt ein Lichtkegel, welcher Ausschnitt gerade offen ist.</summary>
    private Control Stage(List<FolderNode> trail)
    {
        static Control Figure(long bytes, string title) => Ui.V(0, Ui.Bold(bytes.Size()), Ui.Soft(title, 11)).Size(Column + 24).Pad(0, 0, -24, 0);
        var space = volume.Value;
        return new NightStage(Ui.V(10,
            Ui.H(Gap, space is null ? null : Figure(space.Available, L("free", "frei")), Path(trail).Fill()),
            Ui.H(Gap, space is null ? null : new VesselView("ganz", Whole(trail, space), new State<string?>(null), space.Total, key: "ganz").Size(Column).Tip(L($"{space.Used.Size()} of {space.Total.Size()} used", $"{space.Used.Size()} von {space.Total.Size()} belegt")),
                new Live(() => level.Value is { } now ? new VesselView("ordner", now.Strata, lit, showsNames: true, key: now.Path, origin: origin, select: Open) : null, () => level.Value?.Path).Fill()).Stretch().Fill(),
            Ui.H(Gap, space is null ? null : Figure(space.Used, L("used", "belegt")), new Live(() => level.Value is { } now ? Reading(now) : null).Fill()).Size(height: 50)).Pad(20, 14, 20, 16));
    }

    /// <summary>Alles Belegte, darin hell der offene Ordner. Er liegt so tief wie im Ordner darüber.</summary>
    private static List<Stratum> Whole(List<FolderNode> trail, VolumeInfo volume)
    {
        var above = trail.Zip(trail.Skip(1)).Sum(step => step.First.Children.Where(child => child.Bytes > step.Second.Bytes).Sum(child => child.Bytes));
        // Mehrfach Verknüpftes zählt beim Messen mehrfach, der Ausschnitt darf nicht über das Belegte hinausragen.
        var open = Math.Min(volume.Used, trail[^1].Bytes); var before = Math.Min(above, volume.Used - open); var bar = Tone.Hex(0x6B78EE);
        return [new(L("above", "darüber"), "", before, bar, LayerStyle.Sea), new("offen", Model.Places.Name(trail[^1].Path), open, Tone.Hex(0xFFC98A), LayerStyle.Beam), new("darunter", L("Other", "Übriges"), volume.Used - open - before, bar, LayerStyle.Sea)];
    }

    /// <summary>Der ganze Ordner oder das, worauf der Zeiger steht.</summary>
    private Control Reading(MapLevel now)
    {
        (long, string) Named(string title, long bytes) => (bytes, $"{title} · {(bytes / (double)Math.Max(1, now.Bytes)).Share()}");
        var (bytes, text) = now.Entries.FirstOrDefault(entry => entry.Path == hovered.Value) is { } entry ? Named(entry.Title, entry.Bytes) : now.Strata.FirstOrDefault(stratum => stratum.Id == hovered.Value) is { } rest ? Named(rest.Title, rest.Bytes)
            : (now.Bytes, now.Bytes == 0 ? L("This folder is empty", "Dieser Ordner ist leer") : $"in {now.Files.Counted(L("file", "Datei"), L("files", "Dateien"))}");
        return Ui.V(1, Ui.Display(bytes.Size(), 26), Ui.Soft(text, 13));
    }

    /// <summary>Der ganze Weg, solange er passt. Sonst wird der Anfang zum Symbol und die Mitte fällt weg; beide Enden bleiben erreichbar.</summary>
    private static Control Path(List<FolderNode> trail) => new FirstFitting(Crumbs(trail, 0), trail.Count > 1 ? Crumbs(trail, 1) : null, trail.Count > 3 ? Crumbs(trail, trail.Count - 2) : null, Crumbs(trail, trail.Count - 1)).Size(height: 28).Left();

    private static Control Crumbs(List<FolderNode> trail, int start)
    {
        var parts = new List<Control>();
        if (trail.Count > 1) parts.Add(new Tap(new Border { Width = 28, Height = 28, CornerRadius = new(14), Child = new Icon("left", 13, Tone.Ink, 2.4).Center() }.Tint(Border.BackgroundProperty, Tone.Glass), () => Up(trail.Count - 2)).Tip(L("Up one level", "Eine Ebene zurück")).Says(L("Up one level", "Eine Ebene zurück")).Pad(0, 0, 4, 0));
        if (start > 0)
        {
            var name = Model.Places.Name(trail[0].Path);
            parts.Add(new Tap(new Border { Background = Brushes.Transparent, Width = 22, Height = 28, Child = new Icon(Fs.Same(trail[0].Path, Model.Places.Home) ? "home" : "folder", 16, Tone.Ink).Center() }, () => Up(0)).Tip(name).Says(name));
            parts.Add(new Icon(start > 1 ? "more" : "right", 11, Tone.InkSoft, 2.4));
        }
        for (var index = start; index < trail.Count; index++)
        {
            var isLast = index == trail.Count - 1; var target = index; var name = Model.Places.Name(trail[index].Path);
            if (index > start) parts.Add(new Icon("right", 11, Tone.InkSoft, 2.4));
            if (isLast) parts.Add(Ui.Bold(name).Tip(trail[index].Path).Fill()); else parts.Add(new Tap(Ui.Text(name, 13, Tone.At(Tone.Ink, .86)), () => Up(target)) { VerticalAlignment = VerticalAlignment.Center }.Tip(trail[index].Path).Says(name));
        }
        return Ui.H(6, [.. parts]);
    }

    private Control? List()
    {
        if (level.Value is not { } now || now.Entries.Count == 0 && now.Rest <= 0) return null;
        var rows = new StackPanel { Children = { Ui.Rows(now.Entries, entry => new FolderRow(entry, entry.Bytes / (double)Math.Max(1, now.Bytes), hovered, () => Open(entry.Path))) } };
        if (now.Rest >= 1000)
        {
            if (now.Entries.Count > 0) rows.Children.Add(Ui.Divider());
            rows.Children.Add(Ui.H(8, Ui.Soft(now.Entries.Count == 0 ? L("Only small files", "Nur kleine Dateien") : L("Small files", "Kleine Dateien")).Fill(), Ui.Soft(now.Rest.Size())).Pad(16, 11));
        }
        return Ui.Card(Ui.Scroll(rows)).Top();
    }
}

public sealed class FolderRow : HoverRow
{
    private readonly State<string?> hovered; private readonly string id; private readonly Control buttons;
    public FolderRow(MapEntry entry, double share, State<string?> hovered, Action open) : base(new Panel())
    {
        this.hovered = hovered; id = entry.Path; Padding = new(16, 7); Focusable = true;
        buttons = Parts.FileButtons(entry.Path, entry.Title); buttons.Soft(OpacityProperty);
        Child = Ui.H(11, Ui.Swatch(entry.Color), Ui.V(1, Ui.Medium(entry.Title).Tip(entry.Title), Ui.Soft(share.Share(), 11)).Fill(), buttons, Ui.Bold(entry.Bytes.Size()), entry.Opens ? new Icon("right", 12, Tone.InkSoft, 2.4) : new Panel { Width = 12 });
        Cursor = new Cursor(StandardCursorType.Hand);
        PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && !(e.Source as Visual).IsInside<Button>()) { e.Handled = true; open(); } };
        KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space && e.Source == this) { e.Handled = true; open(); } };
        this.Says($"{entry.Title}, {entry.Bytes.Size()}, {share.Share()}");
        Look();
    }
    private void Look() { IsMarked = hovered.Peek == id; buttons.Opacity = IsMarked || IsFocused || IsKeyboardFocusWithin ? 1 : 0; Shade(); }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); hovered.Changed += Look; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); hovered.Changed -= Look; }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (hovered is null) return;
        if (change.Property == IsPointerOverProperty) { if (IsPointerOver) hovered.Value = id; else if (hovered.Peek == id) hovered.Value = null; }
        if (change.Property == IsKeyboardFocusWithinProperty && buttons is not null) Look();
    }
}
