using AbuCleaner.Core;
using Avalonia.Threading;

namespace AbuCleaner.App;

public enum Page { Overview, Guide, Storage, Cleanup, Duplicates, Apps, Care, History }
public enum CleanTab { Guided, Single }
public enum StorageTab { Folders, Kinds, Large }
public enum DuplicateTab { Exact, Photos }
public enum AppsTab { Installed, Startup }
public enum HistoryTab { Cleaned, Space }

public static class Pages
{
    public static string Title(this Page page) => page switch
    {
        Page.Overview => L("Overview", "Übersicht"), Page.Guide => L("Clean Up", "Bereinigen"), Page.Storage => L("Storage", "Speicher"), Page.Cleanup => L("Clean up by hand", "Einzeln aufräumen"), Page.Duplicates => L("Duplicates", "Doppeltes"), Page.Apps => L("Apps", "Programme"), Page.Care => L("Maintenance", "Wartung"), _ => L("History", "Verlauf"),
    };
    public static string Symbol(this Page page) => page switch
    {
        Page.Overview => "home", Page.Guide => "clean", Page.Storage => "drive", Page.Cleanup => "list", Page.Duplicates => "copies", Page.Apps => "grid", Page.Care => "wrench", _ => "history",
    };
    /// <summary>Eintrag in der Seitenleiste. „Geführt“ und „Einzeln“ sind zwei Ansichten von „Bereinigen“.</summary>
    public static Page Home(this Page page) => page == Page.Cleanup ? Page.Guide : page;
}

public enum ScanState { Idle, Running, Done, Failed }

/// <summary>Ein abbrechbarer Suchlauf mit klaren Zuständen.</summary>
public sealed class Scan<T> where T : class
{
    public readonly State<ScanState> State = new(ScanState.Idle);
    public readonly State<T?> Value = new(null);
    public Phrase? Problem { get; private set; }
    public ScanMeter Meter { get; private set; } = new();
    private CancellationTokenSource? running;
    private Task task = Task.CompletedTask;

    public void Start(Func<ScanMeter, CancellationToken, T> work)
    {
        running?.Cancel();
        var mine = running = new CancellationTokenSource(); var meter = Meter = new ScanMeter();
        Value.Value = null; State.Value = ScanState.Running; State.Touch();
        task = Go();
        async Task Go()
        {
            try
            {
                var result = await Task.Run(() => work(meter, mine.Token));
                if (mine.IsCancellationRequested) return;
                Value.Value = result; State.Value = ScanState.Done;
            }
            catch (Exception) when (mine.IsCancellationRequested) { }
            catch (Exception error) { Problem = Explained.Of(error); State.Value = ScanState.Failed; }
        }
    }
    public void Cancel() { running?.Cancel(); running = null; State.Value = ScanState.Idle; }
    public void Clear() { Cancel(); Value.Value = null; }
    public Task Finish() => task;
    public bool IsRunning => State.Value == ScanState.Running;
}

public sealed record RemovalPlan(string Title, IReadOnlyList<RemovalItem> Items, string? Hint = null)
{
    public Risk Risk => Items.Count == 0 ? Risk.Low : Items.Max(item => item.Risk);
    public long Bytes => Items.Sum(item => item.Bytes);
    /// <summary>Programme entfernt ihr eigenes Deinstallationsprogramm, das geht nicht über den Papierkorb.</summary>
    public bool HasProgram => Items.Any(item => item.Scope == RemovalScope.App);
}

/// <summary>Was gerade vor der App liegt: prüfen, arbeiten, Ergebnis.</summary>
public abstract record Flow
{
    public sealed record None : Flow;
    public sealed record Review(RemovalPlan Plan) : Flow;
    public sealed record Working(ScanMeter Meter, int Total, string Title) : Flow;
    public sealed record Finished(RemovalReport Report) : Flow;
    public sealed record Trash(IReadOnlyList<TrashItem> Items) : Flow;
    public sealed record Emptied(TrashReport Report) : Flow;
}

public sealed record Question(string Title, string Text, string Button, Action Yes, bool IsRemoval = true);

public sealed class AppModel
{
    /// <summary>Es gibt genau eine App je Vorgang.</summary>
    public static AppModel Shared { get; private set; } = null!;
    public readonly string[] Arguments;
    public readonly Places Places;
    public readonly IRegistry Registry;
    public readonly AppSettings Settings;
    public readonly SafetyPolicy Policy;
    public readonly HistoryStore History;
    public readonly SpaceHistory SpaceHistory;
    public readonly TrashEmptier Emptier;
    public readonly RemovalService Service;
    public readonly SystemMonitor Monitor;
    public readonly GuidedRun Guide;
    public readonly MemoryModel Memory = new();
    public readonly NetworkModel Network;

    public readonly State<Page> Page = new(App.Page.Overview);
    public readonly State<StorageTab> StorageTab = new(App.StorageTab.Folders);
    public readonly State<DuplicateTab> DuplicateTab = new(App.DuplicateTab.Exact);
    public readonly State<AppsTab> AppsTab = new(App.AppsTab.Installed);
    public readonly State<HistoryTab> HistoryTab = new(App.HistoryTab.Cleaned);
    public readonly State<bool> ShowsSettings = new(false);
    /// <summary>Datei, die gerade in der Vorschau liegt.</summary>
    public readonly State<string?> Preview = new(null);
    /// <summary>Von außen hereingegebene Dateien und Ordner, etwa mit der Maus hereingezogen oder aus dem Explorer.</summary>
    public readonly State<IReadOnlyList<string>> Inspected = new([]);
    public readonly State<VolumeInfo?> Volume = new(null);
    public readonly State<IReadOnlyList<HistoryEntry>> Entries = new([]);
    public readonly State<IReadOnlyList<SpaceSample>> SpaceSamples = new([]);
    public readonly State<Flow> Flow = new(new App.Flow.None());
    public readonly State<string?> Alert = new(null);
    /// <summary>Rückfrage vor einem Schritt, der sich nicht zurücknehmen lässt.</summary>
    public readonly State<Question?> Asks = new(null);

    // Untersuchung des ganzen PCs
    public readonly State<bool> IsAnalyzing = new(false);
    public readonly State<DateTime?> LastAnalysis = new(null);
    public readonly State<StorageMap?> HomeMap = new(null);
    public readonly State<IReadOnlyList<TrashItem>?> Trash = new(null);
    public readonly State<bool> TrashIsKnown = new(false);
    private int analysis;

    // Speicherkarte eines Ordners
    public readonly Scan<StorageMap> Storage = new();
    public string StorageRoot { get; private set; }
    public readonly State<IReadOnlyList<string>> FolderPath = new([]);
    public readonly Picks FileSelection = new();

    // Suchläufe
    public readonly Scan<List<CleanupItem>> Cleanup = new();
    public readonly Picks CleanupSelection = new();
    public readonly Scan<DuplicateResult> Duplicates = new();
    public readonly Picks DuplicateSelection = new();
    public readonly State<string> DuplicateFolder;
    public readonly State<long> DuplicateMinimum = new(1L << 20);
    public readonly Scan<PhotoResult> Photos = new();
    public readonly Picks PhotoSelection = new();

    // Programme
    public readonly State<IReadOnlyList<InstalledApp>> Apps = new([]);
    public readonly State<bool> IsLoadingApps = new(false);
    public readonly State<InstalledApp?> SelectedApp = new(null);
    public readonly Scan<List<Leftover>> Leftovers = new();
    public readonly Picks LeftoverSelection = new();
    public readonly State<IReadOnlyList<StartupItem>?> Startup = new(null);
    private readonly Dictionary<string, long> sizes = [];
    /// <summary>Meldet, dass eine Programmgröße dazugekommen ist.</summary>
    public readonly State<int> SizesKnown = new(0);
    private Task sizing = Task.CompletedTask, loading = Task.CompletedTask;
    private CancellationTokenSource? sizingStop;

    /// <summary>Die Untersuchung ist fertig, für die Mitteilung.</summary>
    public event Action? Analyzed;

    public AppModel(string[] arguments)
    {
        Shared = this;
        Arguments = arguments;
        Places = Places.FromArguments(arguments);
        // Im Demo-Modus gibt es eine eigene kleine Registrierung und einen eigenen Papierkorb.
        var demo = Places.IsDemo ? new DemoRegistry(Path.Combine(Path.GetDirectoryName(Places.Home)!, "registrierung.json")) : null;
        Registry = demo ?? (IRegistry)new WindowsRegistry();
        Settings = new(Places, arguments);
        Policy = new(Places); Monitor = new(Places); Network = new(Places.IsDemo); History = new(Places); SpaceHistory = new(Places);
        var bin = new RecycleBin(Places);
        Emptier = new(bin);
        Service = new(Policy, Places.IsDemo ? new FolderTrasher(Places.DemoBin!) : new SystemTrasher(bin), History, Registry, demo is not null ? new DemoUninstaller(demo, Places) : new WindowsUninstaller(Registry));
        StorageRoot = Places.Home; DuplicateFolder = new(Places.Home);
        Guide = new(this);
        RefreshVolume();
        Entries.Value = History.Entries;
        RecordSpace();
    }

    public void RefreshVolume() => Volume.Value = Core.VolumeInfo.Read(Places);
    private void RecordSpace() { if (Volume.Peek is { } volume) SpaceHistory.Record(volume); SpaceSamples.Value = SpaceHistory.Samples; }
    public void Open(Page page) => Page.Value = page;

    // Untersuchung

    /// <summary>Liest nur: Speicherkarte, Aufräum-Kandidaten, Programme und Papierkorb in einem Durchgang.</summary>
    public async void Analyze()
    {
        if (IsAnalyzing.Peek) return;
        var mine = ++analysis;
        IsAnalyzing.Value = true;
        RefreshVolume();
        ScanStorage(Places.Home); ScanCleanup(); LoadApps(); LoadStartup();
        var trash = LoadTrash();
        await Task.WhenAll(Storage.Finish(), Cleanup.Finish(), loading, trash);
        await sizing;
        if (mine != analysis) return;
        if (Fs.Same(StorageRoot, Places.Home) && Storage.Value.Peek is { } map) HomeMap.Value = map;
        LastAnalysis.Value = DateTime.Now;
        IsAnalyzing.Value = false;
        RecordSpace();
        Analyzed?.Invoke();
    }
    public void CancelAnalysis() { analysis++; Storage.Cancel(); Cleanup.Cancel(); IsAnalyzing.Value = false; }

    public IReadOnlyList<Suggestion> Suggestions => LastAnalysis.Value is null ? [] :
        Advisor.Suggestions(VisibleCleanup, HomeMap.Value, Trash.Value, Apps.Value, Sizes, (Startup.Value ?? []).Select(item => item.Program).OfType<string>().ToList());

    public void Follow(Suggestion suggestion)
    {
        switch (suggestion.Kind)
        {
            case SuggestionKind.Rebuildable: CleanupSelection.Replace(VisibleCleanup.Where(item => item.Risk == Risk.Low).Select(item => item.Path)); Open(App.Page.Cleanup); break;
            case SuggestionKind.Installers: Open(App.Page.Cleanup); break;
            case SuggestionKind.Trash: Open(App.Page.Care); break;
            case SuggestionKind.OldFiles:
                if (!Fs.Same(StorageRoot, Places.Home)) ScanStorage(Places.Home);
                StorageTab.Value = App.StorageTab.Large; Open(App.Page.Storage); break;
            default: AppsTab.Value = App.AppsTab.Installed; Open(App.Page.Apps); break;
        }
    }

    public async void ScanStorage(string root)
    {
        StorageRoot = root; FolderPath.Value = []; FileSelection.Clear();
        var mapper = new StorageMapper(Places);
        Storage.Start((meter, cancel) => mapper.Scan(root, meter, cancel));
        if (!Fs.Same(root, Places.Home)) return;
        HomeMap.Value = null;
        await Storage.Finish();
        if (Fs.Same(StorageRoot, Places.Home) && Storage.Value.Peek is { } map) HomeMap.Value = map;
    }
    public long Usage(StorageCategory category) => HomeMap.Value?.Usage(category, Places) ?? 0;

    // Suchläufe

    public IReadOnlyList<RunningApp> Running() => Places.IsDemo ? [new RunningApp("Ripple Radio", "Ripple Radio")] : SystemReader.Running();

    /// <summary>Im einfachen Modus fehlt, was Fachwissen braucht.</summary>
    public IReadOnlyList<CleanupItem> VisibleCleanup => (Cleanup.Value.Value ?? []).Where(item => !Settings.SimpleMode.Value || item.Kind != CleanupKind.Developer).ToList();
    /// <summary>Unsicher zugeordnete oder persönliche Reste zeigt der einfache Modus nicht an.</summary>
    public IReadOnlyList<Leftover> VisibleLeftovers => (Leftovers.Value.Value ?? []).Where(item => !Settings.SimpleMode.Value || item.Risk != Risk.High).ToList();

    public void ScanCleanup() { CleanupSelection.Clear(); var scanner = new CleanupScanner(Places); Cleanup.Start((meter, cancel) => scanner.Scan(Running(), meter, cancel)); }
    public void ScanDuplicates()
    {
        DuplicateSelection.Clear();
        var scanner = new DuplicateScanner(Places); string root = DuplicateFolder.Peek; var minimum = DuplicateMinimum.Peek;
        Duplicates.Start((meter, cancel) => scanner.Scan(root, minimum, meter, cancel));
    }
    public void ScanPhotos() { PhotoSelection.Clear(); var scanner = new SimilarPhotoScanner(Places); var root = DuplicateFolder.Peek; Photos.Start((meter, cancel) => scanner.Scan(root, meter, cancel)); }

    /// <summary>Fragt nach einem Ordner und lehnt geschützte Orte mit einer Erklärung ab.</summary>
    public async void ChooseFolder(Action<string> apply) { if (await SystemBridge.PickFolder(Places.Home) is { } folder && IsSearchable(folder)) apply(folder); }
    public bool IsSearchable(string folder)
    {
        try { Policy.CheckSearchFolder(folder); return true; }
        catch (RefusalException) { Alert.Value = L($"“{Fs.NameOf(folder)}” can’t be scanned. Choose a folder in your user folder or on another drive.", $"„{Fs.NameOf(folder)}“ kann nicht untersucht werden. Wähle einen Ordner in deinem Benutzerordner oder auf einem anderen Laufwerk."); return false; }
    }

    // Papierkorb

    public async Task LoadTrash()
    {
        var items = await Task.Run(() => Emptier.Contents());
        Trash.Value = items; TrashIsKnown.Value = true;
    }
    /// <summary>Liest den Inhalt neu ein und zeigt ihn, bevor irgendetwas gelöscht werden kann.</summary>
    public async void ReviewTrash()
    {
        await LoadTrash();
        if (Trash.Peek is { Count: > 0 } items && Flow.Peek is App.Flow.None) Flow.Value = new App.Flow.Trash(items);
    }
    public async void ConfirmEmptying()
    {
        if (Flow.Peek is not App.Flow.Trash { Items: var items }) return;
        var meter = new ScanMeter();
        Flow.Value = new App.Flow.Working(meter, items.Count, L("Emptying Recycle Bin", "Papierkorb wird geleert"));
        var report = await Task.Run(() => Emptier.Delete(items, meter));
        MarkEmptied(report);
        TrashChanged();
        Flow.Value = new App.Flow.Emptied(report);
    }
    private void MarkEmptied(TrashReport report) { try { History.MarkEmptied(report.Deleted, DateTime.Now); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } }
    /// <summary>Nach jedem endgültigen Löschen: Verlauf, freier Platz und Papierkorb neu einlesen.</summary>
    public void TrashChanged() { Entries.Value = History.Entries; RefreshVolume(); RecordSpace(); _ = LoadTrash(); }

    // Autostart

    public async void LoadStartup()
    {
        var items = await Task.Run(() => new StartupScanner(Places, Registry).Scan(new AppScanner(Places, Registry).Installed()));
        Startup.Value = items;
    }
    public async void SetPaused(StartupItem item, bool pause)
    {
        if (!item.CanPause) return;
        try
        {
            await Task.Run(() => new StartupScanner(Places, Registry).Pause(item, pause));
            Startup.Value = (Startup.Peek ?? []).Select(other => other.Id == item.Id ? other with { IsPaused = pause } : other).ToList();
        }
        catch (Exception error) { Alert.Value = L($"That didn’t work: {error.Message}", $"Das hat nicht geklappt: {error.Message}"); Startup.Touch(); }
    }
    public void ReviewOrphan(StartupItem item) { if (GuidedScanner.Orphan(item) is { } removal) Review(new(L("Remove this leftover entry?", "Verwaisten Eintrag entfernen?"), [removal])); }

    // Von außen geöffnet

    public void Inspect(IEnumerable<string> paths)
    {
        var files = paths.Where(path => Fs.Exists(path)).ToList();
        if (files.Count == 0) return;
        if (Flow.Peek is not App.Flow.None) { Alert.Value = L("Close the open window first.", "Schließe zuerst das offene Fenster."); return; }
        Settings.IntroDone.Value = true; ShowsSettings.Value = false; Inspected.Value = files;
    }
    /// <summary>Zeigt das Programm, zu dem eine Datei gehört, zum Deinstallieren.</summary>
    public async void OpenApp(string path)
    {
        AppsTab.Value = App.AppsTab.Installed; Open(App.Page.Apps);
        LoadApps();
        await loading;
        if (AppAt(path) is { } app) Select(app); else Alert.Value = L($"“{Fs.NameOf(path)}” isn’t in the list of apps, or it’s part of Windows.", $"„{Fs.NameOf(path)}“ steht nicht in der Liste der Programme oder gehört zu Windows.");
    }
    public InstalledApp? AppAt(string path) => Apps.Peek.FirstOrDefault(app => Fs.Same(app.Executable, path)) ?? Apps.Peek.FirstOrDefault(app => app.Folder is { } folder && Fs.Relative(path, folder) is not null);

    // Programme

    public IReadOnlyDictionary<string, long> Sizes { get { _ = SizesKnown.Value; return sizes; } }
    public void LoadApps() { if (!IsLoadingApps.Peek) loading = Load(); }
    private async Task Load()
    {
        IsLoadingApps.Value = true;
        var scanner = new AppScanner(Places, Registry);
        var found = await Task.Run(scanner.Installed);
        Apps.Value = found; IsLoadingApps.Value = false;
        if (SelectedApp.Peek is { } selected && found.All(app => app.Id != selected.Id)) Select(null);
        sizingStop?.Cancel();
        var stop = sizingStop = new CancellationTokenSource();
        sizing = Measure(found.Where(app => !sizes.ContainsKey(app.Id)).ToList(), stop.Token);
    }
    private async Task Measure(List<InstalledApp> pending, CancellationToken cancel)
    {
        foreach (var app in pending)
        {
            long? size = null;
            try { size = await Task.Run(() => app.Folder is { } folder ? Walker.Size(folder, null, cancel).Bytes : app.DeclaredBytes, cancel); } catch (OperationCanceledException) { return; }
            if (cancel.IsCancellationRequested) return;
            if (size is not { } bytes) continue;
            sizes[app.Id] = bytes; SizesKnown.Value++;
        }
    }
    public void Select(InstalledApp? app)
    {
        SelectedApp.Value = app; LeftoverSelection.Clear(); Leftovers.Clear();
        if (app is null) return;
        var scanner = new AppScanner(Places, Registry); var all = Apps.Peek;
        Leftovers.Start((meter, cancel) => scanner.Leftovers(app, all, meter, cancel));
    }
    public bool IsRunning(InstalledApp app) => Running().Any(running => Places.IsDemo ? running.Name == app.Name : running.Path is { } path && (app.Folder is { } folder ? Fs.Relative(path, folder) is not null : Fs.Same(path, app.Executable)));

    private static bool Belongs(InstalledApp app, string path) => app.Folder is { } folder ? Fs.Relative(path, folder) is not null : app.Executable is { } program && Fs.Same(path, program);
    /// <summary>Wie über das Kreuz im Fenster. Bei Ungesichertem fragt das Programm selbst nach.</summary>
    public async void AskToClose(InstalledApp app)
    {
        if (Places.IsDemo) return;
        var hasAsked = await Task.Run(() => SystemReader.AppsInMemory(200).Where(running => Belongs(app, running.Path)).Count(SystemReader.AskToClose) > 0);
        if (!hasAsked) Alert.Value = L($"“{app.Name}” is running without a window. Quit it using its icon next to the clock.", $"„{app.Name}“ läuft ohne Fenster. Beende es über sein Symbol neben der Uhr.");
    }

    // Entfernen

    public void Review(RemovalPlan plan) { if (plan.Items.Count > 0 && !IsBlocked(plan)) Flow.Value = new App.Flow.Review(plan); }
    private bool IsBlocked(RemovalPlan plan)
    {
        if (plan.Items.FirstOrDefault(item => item.Program is not null)?.Program is not { } app || !IsRunning(app)) return false;
        Alert.Value = L($"“{app.Name}” is still running. Quit it, then try again.", $"„{app.Name}“ läuft noch. Beende das Programm und versuche es dann erneut.");
        return true;
    }
    public void CloseFlow() => Flow.Value = new App.Flow.None();

    public async void ConfirmRemoval()
    {
        if (Flow.Peek is not App.Flow.Review { Plan: var plan }) return;
        // Das Programm könnte inzwischen gestartet worden sein.
        if (IsBlocked(plan)) { CloseFlow(); return; }
        var meter = new ScanMeter();
        Flow.Value = new App.Flow.Working(meter, plan.Items.Count, plan.HasProgram ? L("Uninstalling", "Wird deinstalliert") : L("Moving to the Recycle Bin", "Wird in den Papierkorb gelegt"));
        var report = await Task.Run(() => Service.Remove(plan.Items, done => meter.Update(now => now with { Files = done })));
        Absorb(report);
        Flow.Value = new App.Flow.Finished(report);
    }

    /// <summary>Nimmt Entferntes aus allen angezeigten Ergebnissen.</summary>
    public void Absorb(RemovalReport report)
    {
        var files = report.Removed.Where(entry => entry.Kind == HistoryKind.File).ToList();
        var gone = files.Select(entry => entry.OriginalPath).ToHashSet(Fs.PathComparer);
        var bytes = files.GroupBy(entry => entry.OriginalPath, Fs.PathComparer).ToDictionary(group => group.Key, group => group.Max(entry => entry.Bytes), Fs.PathComparer);
        if (gone.Count > 0)
        {
            if (Cleanup.Value.Peek is { } items) Cleanup.Value.Value = items.Where(item => !gone.Contains(item.Path)).ToList();
            var shown = Storage.Value.Peek; var home = HomeMap.Peek;
            shown?.Remove(gone, bytes); if (home != shown) home?.Remove(gone, bytes);
            Storage.Value.Touch(); HomeMap.Touch();
            if (Photos.Value.Peek is { } photos)
                Photos.Value.Value = photos with { Groups = photos.Groups.Select(group => group with { Photos = group.Photos.Where(photo => !gone.Contains(photo.Path)).ToList() }).Where(group => group.Photos.Count > 1)
                    .Select(group => gone.Contains(group.Best) ? group with { Best = group.Photos[0].Path } : group).ToList() };
            if (Duplicates.Value.Peek is { } same)
                Duplicates.Value.Value = same with { Groups = same.Groups.Select(group => group with { Files = group.Files.Where(file => !gone.Contains(file.Path)).ToList() }).Where(group => group.Files.Count > 1)
                    .Select(group => gone.Contains(group.Keeper) ? group with { Keeper = group.Files[0].Path } : group).ToList() };
            if (Leftovers.Value.Peek is { } rest) Leftovers.Value.Value = rest.Where(item => !gone.Contains(item.Path)).ToList();
            foreach (var picks in new[] { CleanupSelection, FileSelection, PhotoSelection, DuplicateSelection, LeftoverSelection }) picks.Remove(gone);
        }
        if (report.Removed.Any(entry => entry.Kind == HistoryKind.Program)) { SelectedApp.Value = null; LoadApps(); }
        Entries.Value = History.Entries;
        if (Startup.Peek is not null) LoadStartup();
        _ = LoadTrash();
        RefreshVolume();
    }

    public async void Restore(IReadOnlyList<HistoryEntry> entries)
    {
        var problems = await Task.Run(() =>
        {
            var list = new List<string>();
            foreach (var entry in entries) try { Service.Restore(entry); } catch (Exception error) { list.Add($"{entry.Name}: {error.Message}"); }
            return list;
        });
        Entries.Value = History.Entries;
        if (problems.Count > 0) Alert.Value = string.Join("\n\n", problems.Take(4));
        // Alte Ergebnisse stimmen nach dem Zurücklegen nicht mehr.
        if (entries.Count > problems.Count)
        {
            Cleanup.Clear(); Storage.Clear(); Duplicates.Clear(); Photos.Clear();
            _ = LoadTrash();
            if (Startup.Peek is not null) LoadStartup();
            if (Apps.Peek.Count > 0) LoadApps();
        }
        RefreshVolume();
        Restored?.Invoke();
    }
    public event Action? Restored;

    public Explanation About(GuidedItem item) => item.Move is { } move ? move.About ?? Explanation.File(Places, move.Path, false) : Explanation.Trash(Places, item.Delete!);

    /// <summary>Bericht der laufenden Sitzung, sofern schon etwas entfernt wurde.</summary>
    public SessionReport? CurrentReport => SessionReport.Group(Entries.Value.Where(entry => entry.Session == Service.Session)).FirstOrDefault();
}

public static class GuidedModes
{
    public static string Title(this CleanMode mode) => mode == CleanMode.Quick ? L("Quick", "Schnell") : L("Deep", "Gründlich");
    public static string Symbol(this CleanMode mode) => mode == CleanMode.Quick ? "bolt" : "wand";
    public static string Summary(this CleanMode mode) => mode == CleanMode.Quick ? L("Usually under 30 seconds", "Meist unter 30 Sekunden") : L("Finds more, takes a few minutes", "Findet mehr, dauert Minuten");
}

/// <summary>Ablauf der geführten Bereinigung: wählen, suchen, ansehen und bestätigen, Ergebnis.</summary>
public sealed class GuidedRun(AppModel model)
{
    public enum Step { Choose, Search, Clean, Done }
    public readonly State<Step> Now = new(Step.Choose);
    public CleanMode Mode { get; private set; }
    public readonly Scan<GuidedFindings> Scan = new();
    public readonly Picks Selection = new();
    public GuidedReport Report { get; private set; } = Empty;
    /// <summary>Ergebnis von „Platz freigeben“.</summary>
    public readonly State<TrashReport?> Released = new(null);
    public readonly State<bool> IsStopping = new(false), IsReleasing = new(false);
    public ScanMeter Meter { get; private set; } = new();
    public int Total { get; private set; }
    private CancellationTokenSource? stop;
    private static GuidedReport Empty => new(new RemovalReport(), new TrashReport());

    public bool IsCleaning => Now.Value == Step.Clean || IsReleasing.Value;
    public bool IsBusy => IsCleaning || Scan.IsRunning;
    public GuidedFindings Findings => Scan.Value.Value ?? new GuidedFindings();
    public IReadOnlyList<GuidedItem> Chosen { get { var chosen = Selection.All; return Findings.Items.Where(item => chosen.Contains(item.Path)).ToList(); } }
    /// <summary>Aufgeräumtes, das noch im Papierkorb liegt.</summary>
    public IReadOnlyList<HistoryEntry> Restorable { get { var ids = Report.Removal.Removed.Select(entry => entry.Id).ToHashSet(); return model.Entries.Value.Where(entry => ids.Contains(entry.Id) && entry.CanRestore).ToList(); } }

    public async void Start(CleanMode mode)
    {
        if (IsBusy) return;
        Mode = mode; Report = Empty; Released.Value = null; Selection.Clear();
        var scanner = new GuidedScanner(model.Places, model.Registry); var developer = !model.Settings.SimpleMode.Peek;
        Scan.Start((meter, cancel) => scanner.Scan(mode, model.Running(), developer, meter, cancel));
        Now.Value = Step.Search;
        await Scan.Finish();
        if (Scan.State.Peek == ScanState.Done && Scan.Value.Peek is { } found) Selection.Replace(found.Preselection);
    }
    /// <summary>Zurück zur Auswahl der Variante. Bricht eine laufende Suche ab.</summary>
    public void Reset() { if (IsCleaning) return; Scan.Clear(); Selection.Clear(); Now.Value = Step.Choose; }

    /// <summary>Einziger Weg zum Entfernen, nur über den Knopf unter der Liste.</summary>
    public async void Confirm()
    {
        var items = Chosen;
        if (Now.Peek != Step.Search || Scan.State.Peek != ScanState.Done || items.Count == 0) return;
        var cleaner = new GuidedCleaner(model.Places, model.Service, model.Emptier); var meter = Meter = new ScanMeter(); var token = (stop = new CancellationTokenSource()).Token;
        Total = items.Count; IsStopping.Value = false; Now.Value = Step.Clean;
        Report = await Task.Run(() => cleaner.Run(items, model.Running(), meter, token));
        model.Absorb(Report.Removal);
        if (Report.Trash.Deleted.Count > 0) model.TrashChanged();
        Scan.Clear(); Selection.Clear();
        Now.Value = Step.Done;
    }
    /// <summary>Hält nach dem laufenden Objekt an. Was schon erledigt ist, steht im Ergebnis.</summary>
    public void Stop() { IsStopping.Value = true; stop?.Cancel(); }

    public void Undo()
    {
        if (IsBusy) return;
        void Once() { model.Restored -= Once; if (Restorable.Count == 0) Reset(); }
        model.Restored += Once;
        model.Restore(Restorable);
    }
    /// <summary>Löscht das eben Aufgeräumte endgültig, nach eigener Bestätigung.</summary>
    public async void Release()
    {
        var entries = Restorable;
        if (IsBusy || entries.Count == 0) return;
        var cleaner = new GuidedCleaner(model.Places, model.Service, model.Emptier);
        IsReleasing.Value = true;
        var report = await Task.Run(() => cleaner.Release(entries, new ScanMeter()));
        IsReleasing.Value = false; Released.Value = report;
        model.TrashChanged();
    }
}

/// <summary>RAM-Bereinigung und die Liste der größten Programme für das Fenster im Infobereich.</summary>
public sealed class MemoryModel
{
    public enum Phase { Idle, Running, Done, Failed }
    public enum Quitting { Asking, Waiting, StillOpen }
    public readonly State<Phase> Now = new(Phase.Idle);
    public MemoryReport? Report { get; private set; }
    public readonly State<IReadOnlyList<MemoryApp>> Apps = new([]);
    public readonly State<IReadOnlyDictionary<int, Quitting>> Asked = new(new Dictionary<int, Quitting>());
    /// <summary>Gemessener Unterschied nach dem letzten beendeten Programm.</summary>
    public readonly State<long?> FreedByQuitting = new(null);
    public MemoryRelief Relief = new();

    public async void Clean()
    {
        if (Now.Peek == Phase.Running) return;
        Now.Value = Phase.Running;
        try { Report = await Task.Run(() => Relief.Run()); } catch (Exception) { Report = null; }
        Now.Value = Report is null ? Phase.Failed : Phase.Done;
    }
    /// <summary>Beim nächsten Öffnen beginnt alles frisch. Eine laufende Bereinigung endet zuerst.</summary>
    public void Forget()
    {
        if (Now.Peek != Phase.Running) Now.Value = Phase.Idle;
        Asked.Value = Asked.Peek.Where(pair => pair.Value == Quitting.Waiting).ToDictionary(); FreedByQuitting.Value = null;
    }
    public async Task LoadApps() { try { Apps.Value = await Task.Run(() => SystemReader.AppsInMemory()); } catch (Exception) { Apps.Value = []; } }

    private void Mark(MemoryApp app, Quitting? value)
    {
        var next = Asked.Peek.Where(pair => pair.Key != app.Id && (value != Quitting.Asking || pair.Value != Quitting.Asking)).ToDictionary();
        if (value is { } state) next[app.Id] = state;
        Asked.Value = next;
    }
    public void Ask(MemoryApp app) => Mark(app, Quitting.Asking);
    public void Keep(MemoryApp app) => Mark(app, null);

    /// <summary>Schließt wie über das Kreuz im Fenster. Bei Ungesichertem fragt das Programm selbst nach.</summary>
    public async void Quit(MemoryApp app)
    {
        if (Asked.Peek.GetValueOrDefault(app.Id, Quitting.Waiting) != Quitting.Asking || !SystemReader.IsRunning(app)) return;
        var before = SystemReader.Memory()?.Used;
        Mark(app, Quitting.Waiting); FreedByQuitting.Value = null;
        SystemReader.AskToClose(app);
        for (var step = 0; step < 40 && SystemReader.IsRunning(app); step++)
        {
            await Task.Delay(250);
            // Vermutlich wartet eine Rückfrage zum Sichern. Sie soll zu sehen sein.
            if (step == 10 && SystemReader.IsRunning(app)) SystemReader.BringToFront(app);
        }
        if (SystemReader.IsRunning(app)) { Mark(app, Quitting.StillOpen); return; }
        Mark(app, null);
        Apps.Value = Apps.Peek.Where(other => other.Id != app.Id).ToList();
        await Task.Delay(1500);
        if (before is { } old && SystemReader.Memory()?.Used is { } now) FreedByQuitting.Value = Math.Max(0, old - now);
        await LoadApps();
    }
}

/// <summary>Misst nur, solange das Fenster im Infobereich offen ist.</summary>
public sealed class SystemMonitor(Places places)
{
    public readonly State<double?> Cpu = new(null);
    public readonly State<MemoryReading?> Memory = new(null);
    public readonly State<NetworkRate?> Network = new(null);
    public readonly State<BatteryReading?> Battery = new(null);
    public readonly State<VolumeInfo?> Volume = new(null);
    private DispatcherTimer? timer;
    private CpuTicks? lastCpu; private NetworkCounters? lastNetwork; private double lastAt; private double? lastVolume;

    public void SetOpen(bool open)
    {
        timer?.Stop(); timer = null;
        // Nach einer Pause wäre der Unterschied zum alten Stand ein Mittelwert über die ganze Pause.
        lastCpu = null; lastNetwork = null;
        if (!open) return;
        Measure();
        // CPU und Netzwerk brauchen zwei Stände, deshalb folgt der zweite schnell.
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        timer.Tick += (sender, _) => { ((DispatcherTimer)sender!).Interval = TimeSpan.FromSeconds(2); Measure(); };
        timer.Start();
    }
    private void Measure()
    {
        var now = LightState.Now;
        var ticks = SystemReader.Cpu();
        if (ticks is { } fresh && lastCpu is { } old) Cpu.Value = fresh.ShareSince(old); else if (ticks is null) Cpu.Value = null;
        lastCpu = ticks;
        Memory.Value = SystemReader.Memory();
        var counters = SystemReader.Network();
        if (counters is not null && lastNetwork is not null) Network.Value = counters.RateSince(lastNetwork, now - lastAt); else if (counters is null) Network.Value = null;
        lastNetwork = counters; lastAt = now;
        Battery.Value = SystemReader.Battery();
        if (lastVolume is null || now - lastVolume > 55) { Volume.Value = VolumeInfo.Read(places); lastVolume = now; }
    }
}
