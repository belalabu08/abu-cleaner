namespace AbuCleaner.Core;

/// <summary>Die beiden Varianten der geführten Bereinigung.</summary>
public enum CleanMode { Quick, Thorough }

/// <summary>Entweder ein Schritt in den Papierkorb, der sich zurückholen lässt, oder ein Objekt, das schon dort liegt und endgültig gelöscht wird.</summary>
public sealed record GuidedItem(RemovalItem? Move, TrashItem? Delete, Phrase Title, Phrase? Note, bool Preselected)
{
    public string Path => Move?.Path ?? Delete!.Path;
    public long Bytes => Move?.Bytes ?? Delete!.Bytes;
}

public enum GuidedKind { Caches, Logs, Temporary, Partials, Developer, Startup, Installers, Duplicates, Trash }

public static class GuidedKinds
{
    public static string Title(this GuidedKind kind) => kind switch
    {
        GuidedKind.Caches => L("Caches", "Zwischenspeicher"), GuidedKind.Logs => L("Logs", "Protokolle"), GuidedKind.Temporary => L("Temporary files", "Temporäre Dateien"), GuidedKind.Partials => L("Unfinished downloads", "Abgebrochene Downloads"),
        GuidedKind.Developer => L("Developer files", "Entwicklerdaten"), GuidedKind.Startup => L("Startup leftovers", "Autostart-Reste"), GuidedKind.Installers => L("Old installers", "Alte Installer"), GuidedKind.Duplicates => L("Duplicate files", "Doppelte Dateien"), _ => L("Recycle Bin", "Papierkorb"),
    };
    public static string Text(this GuidedKind kind) => kind switch
    {
        GuidedKind.Caches => L("Apps recreate these themselves", "Legen Programme selbst neu an"), GuidedKind.Logs => L("Old records", "Alte Aufzeichnungen"), GuidedKind.Temporary => L("Untouched for a week", "Seit einer Woche unberührt"),
        GuidedKind.Partials => L("Unfinished for a week", "Seit einer Woche unfertig"), GuidedKind.Developer => L("Will be downloaded again, which can take a while", "Werden neu geladen, das kann dauern"), GuidedKind.Startup => L("Their app is gone", "Das Programm dazu fehlt"),
        GuidedKind.Installers => L("In “Downloads”, older than two weeks", "In „Downloads“, älter als zwei Wochen"), GuidedKind.Duplicates => L("One copy always stays", "Eine Fassung bleibt immer"), _ => L("Can’t be restored afterwards", "Lässt sich danach nicht zurückholen"),
    };
    public static GuidedKind Of(CleanupKind kind) => kind switch
    {
        CleanupKind.Caches => GuidedKind.Caches, CleanupKind.Logs => GuidedKind.Logs, CleanupKind.Temporary => GuidedKind.Temporary,
        CleanupKind.Partials => GuidedKind.Partials, CleanupKind.Installers => GuidedKind.Installers, _ => GuidedKind.Developer,
    };
}

public sealed record GuidedGroup(GuidedKind Kind, IReadOnlyList<GuidedItem> Items) { public long Bytes => Items.Sum(item => item.Bytes); }

public sealed class GuidedFindings
{
    public List<GuidedGroup> Groups { get; set; } = [];
    /// <summary>Programme, deren Daten außen vor bleiben, weil sie gerade laufen.</summary>
    public List<string> BusyApps { get; } = [];
    public long BusyBytes { get; set; }
    /// <summary>Die Zeit war um, oder ein Teil der Suche hat nicht geklappt.</summary>
    public bool IsPartial { get; set; }
    public bool TrashIsReadable { get; set; } = true;
    public IEnumerable<GuidedItem> Items => Groups.SelectMany(group => group.Items);
    public HashSet<string> Preselection => Items.Where(item => item.Preselected).Select(item => item.Path).ToHashSet(Fs.PathComparer);
}

public sealed record GuidedReport(RemovalReport Removal, TrashReport Trash)
{
    public bool WasStopped => Removal.Untouched + Trash.Untouched > 0;
    public bool DidAnything => Removal.Removed.Count > 0 || Trash.Deleted.Count > 0;
}

/// <summary>Stellt aus den vorhandenen Suchläufen zusammen, was eine Variante anbietet. Liest nur.</summary>
public sealed class GuidedScanner(Places places, IRegistry registry)
{
    /// <summary>So lange darf „Schnell“ neue Ordner beginnen.</summary>
    public TimeSpan QuickLimit { get; init; } = TimeSpan.FromSeconds(20);

    public GuidedFindings Scan(CleanMode mode, IReadOnlyList<RunningApp> running, bool includesDeveloper, ScanMeter meter, CancellationToken cancel = default)
    {
        var result = new GuidedFindings();
        var lists = new Dictionary<GuidedKind, List<GuidedItem>>();
        void Put(GuidedKind kind, GuidedItem item) { if (!lists.TryGetValue(kind, out var list)) lists[kind] = list = []; list.Add(item); }

        meter.Phase(P("Looking for unneeded files", "Überflüssige Dateien suchen"));
        var quick = mode == CleanMode.Quick;
        var scanner = new CleanupScanner(places)
        {
            IncludesDeveloper = !quick && includesDeveloper, OnlyQuickCaches = quick, Deadline = quick ? DateTime.Now + QuickLimit : null, Minimum = quick ? 1_000_000 : 100_000,
        };
        foreach (var item in scanner.Scan(running, meter, cancel))
        {
            if (item.InUseBy is { } app)
            {
                if (!result.BusyApps.Contains(app)) result.BusyApps.Add(app);
                result.BusyBytes += item.Bytes;
                continue;
            }
            var removal = new RemovalItem { Path = item.Path, Title = item.Kind.Label(item.Title), Bytes = item.Bytes, Scope = RemovalScope.Cleanup, Stamp = item.Stamp, Risk = item.Risk, About = Explanation.Of(item) };
            // Die Testbrowser kämen nicht von selbst zurück.
            var isDelicate = item.RuleId == "ms-playwright";
            Put(GuidedKinds.Of(item.Kind), new(removal, null, item.Title, isDelicate ? P("Only comes back after “npx playwright install”.", "Kommt erst nach „npx playwright install“ zurück.") : null, item.Kind != CleanupKind.Installers && !isDelicate));
        }

        if (scanner.IsLate) result.IsPartial = true;
        else
        {
            meter.Phase(P("Checking the Recycle Bin", "Papierkorb ansehen"));
            var trash = new RecycleBin(places).Contents(cancel);
            result.TrashIsReadable = trash is not null;
            foreach (var item in trash ?? []) Put(GuidedKind.Trash, new(null, item, item.Name, null, false));
        }

        if (!quick)
        {
            foreach (var item in new StartupScanner(places, registry).Scan())
                if (item.CanRemove && Orphan(item) is { } removal) Put(GuidedKind.Startup, new(removal, null, item.Owner, null, true));
            var listed = lists.Values.SelectMany(list => list).Select(item => item.Path).ToHashSet(Fs.PathComparer);
            try
            {
                foreach (var group in new DuplicateScanner(places).Scan(places.Home, 1_000_000, meter, cancel).Groups)
                    foreach (var copy in Copies(group, listed)) Put(GuidedKind.Duplicates, copy);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or RefusalException) { result.IsPartial = true; }
        }
        cancel.ThrowIfCancellationRequested();
        result.Groups = Enum.GetValues<GuidedKind>().Where(lists.ContainsKey).Select(kind => new GuidedGroup(kind, lists[kind].OrderByDescending(item => item.Bytes).ToList())).ToList();
        return result;
    }

    public static Phrase LoginItem(string owner) => P($"Login item: {owner}", $"Autostart: {owner}");
    public static RemovalItem? Orphan(StartupItem item)
    {
        var stamp = item.File is { } file ? FileStamp.Of(file) : null;
        if (item.File is not null && stamp is null) return null;
        return new RemovalItem
        {
            Path = item.Id, Title = LoginItem(item.Owner), Bytes = stamp?.Size ?? 0, Scope = RemovalScope.Startup, Stamp = stamp, Risk = Risk.Low, Startup = item,
            About = Explanation.Orphan(item.Owner, item.Program),
        };
    }

    /// <summary>Kopien, deren Entfernen wirklich Platz bringt. Das vorgeschlagene Original wird nie angeboten.</summary>
    private IEnumerable<GuidedItem> Copies(DuplicateGroup group, HashSet<string> listed)
    {
        // Steht eine Fassung schon in einem anderen Bereich, könnte sonst auch die letzte verschwinden.
        if (group.Files.Any(file => listed.Contains(file.Path))) yield break;
        foreach (var file in group.Files)
        {
            if (Fs.Same(file.Path, group.Keeper) || file.IsInCloud) continue;
            yield return new(new RemovalItem
            {
                Path = file.Path, Title = file.Name, Bytes = file.Bytes, Scope = RemovalScope.PersonalFile, Stamp = file.Stamp, Twin = group.Keeper, Risk = Risk.Low,
                About = Explanation.File(places, file.Path, false, Path.GetFileName(group.Keeper)),
            }, null, file.Name, Both(() => L($"Stays: {places.Short(group.Keeper)}", $"Bleibt erhalten: {places.Short(group.Keeper)}")), false);
        }
    }
}

/// <summary>Führt genau das aus, was bestätigt wurde: erst verschieben, dann Papierkorb-Objekte löschen.</summary>
public sealed class GuidedCleaner(Places places, RemovalService service, TrashEmptier emptier)
{
    public GuidedReport Run(IReadOnlyList<GuidedItem> items, IReadOnlyList<RunningApp> running, ScanMeter meter, CancellationToken cancel = default)
    {
        var moves = new List<RemovalItem>();
        var started = new List<RemovalFailure>();
        foreach (var item in items)
        {
            if (item.Move is not { } removal) continue;
            // Zwischen Suche und Bestätigung kann ein Programm gestartet worden sein.
            if (removal.Scope == RemovalScope.Cleanup && CleanupScanner.UserNow(removal.Path, places, running) is { } app)
                started.Add(new(removal, P($"{app} has started running and may be using this data.", $"{app} läuft inzwischen und benutzt diese Daten vielleicht."), false));
            else moves.Add(removal);
        }
        var report = service.Remove(moves, done => meter.Update(now => now with { Files = done }), cancel);
        report.Failed.AddRange(started);
        meter.Update(now => now with { Files = moves.Count });
        var trash = emptier.Delete(items.Where(item => item.Delete is not null).Select(item => item.Delete!).ToList(), null, cancel);
        Mark(trash);
        return new(report, trash);
    }

    /// <summary>Löscht das eben Aufgeräumte endgültig. Alles andere im Papierkorb bleibt unberührt.</summary>
    public TrashReport Release(IReadOnlyList<HistoryEntry> entries, ScanMeter meter, CancellationToken cancel = default)
    {
        var restorable = service.History.Entries.Where(entry => entry.CanRestore).Select(entry => entry.Id).ToHashSet();
        var items = entries.Where(entry => entry.Kind == HistoryKind.File && entry.Stamp is not null && restorable.Contains(entry.Id))
            .Select(entry => new TrashItem(entry.TrashPath, Path.GetFileName(entry.OriginalPath), entry.OriginalPath, entry.Bytes, entry.Stamp!)).ToList();
        var report = emptier.Delete(items, meter, cancel);
        Mark(report);
        return report;
    }

    private void Mark(TrashReport report)
    {
        if (report.Deleted.Count == 0) return;
        try { service.History.MarkEmptied(report.Deleted, DateTime.Now); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
