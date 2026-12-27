namespace AbuCleaner.Core;

/// <param name="Process">Name der Programmdatei ohne „.exe“</param>
public sealed record RunningApp(string Process, string Name, string? Path = null);

public static class CleanupKinds
{
    public static string Title(this CleanupKind kind) => kind switch
    {
        CleanupKind.Caches => L("Caches", "Zwischenspeicher"), CleanupKind.Logs => L("Logs", "Protokolle"), CleanupKind.Temporary => L("Temporary files", "Temporäre Dateien"),
        CleanupKind.Installers => L("Installers", "Installationsdateien"), CleanupKind.Partials => L("Unfinished downloads", "Abgebrochene Downloads"), _ => L("Developer files", "Entwicklerdaten"),
    };
    public static string Text(this CleanupKind kind) => kind switch
    {
        CleanupKind.Caches => L("Apps recreate these themselves", "Legen Programme selbst neu an"), CleanupKind.Logs => L("Old records", "Alte Aufzeichnungen"), CleanupKind.Temporary => L("Untouched for a week", "Seit einer Woche unberührt"),
        CleanupKind.Installers => L("In “Downloads”, older than two weeks", "In „Downloads“, älter als zwei Wochen"), CleanupKind.Partials => L("Unfinished for a week", "Seit einer Woche unfertig"), _ => L("Will be downloaded again, which can take a while", "Werden neu geladen, das kann dauern"),
    };
    /// <summary>Eindeutiger Name für Bestätigung und Verlauf.</summary>
    public static Phrase Label(this CleanupKind kind, Phrase title) => kind switch
    {
        CleanupKind.Caches => P($"{title.English}: cache", $"{title.German}: Zwischenspeicher"), CleanupKind.Logs => P($"{title.English}: logs", $"{title.German}: Protokolle"), CleanupKind.Temporary => P($"{title.English}: temporary", $"{title.German}: temporär"),
        CleanupKind.Developer => P($"{title.English}: developer files", $"{title.German}: Entwicklerdaten"), _ => title,
    };
}

/// <param name="Recommended">Unbedenklich genug für „Empfohlene auswählen“.</param>
/// <param name="InUseBy">Name des laufenden Programms, das diese Daten vermutlich gerade benutzt.</param>
public sealed record CleanupItem(string Path, CleanupKind Kind, Phrase Title, string RuleId, long Bytes, bool Recommended, string? InUseBy, FileStamp Stamp)
{
    public Risk Risk => InUseBy is not null ? Risk.Medium : Kind switch
    {
        CleanupKind.Caches => Recommended ? Risk.Low : Risk.Medium, CleanupKind.Logs or CleanupKind.Temporary => Risk.Low, _ => Risk.Medium,
    };
}

public sealed class CleanupScanner(Places places)
{
    public long Minimum { get; init; } = 1_000_000;
    public DateTime Now { get; init; } = DateTime.Now;
    public bool IncludesDeveloper { get; init; } = true;
    /// <summary>Danach wird nichts Neues mehr angefangen. Was schon gefunden ist, bleibt gültig.</summary>
    public DateTime? Deadline { get; init; }
    public bool IsLate => Deadline is { } end && DateTime.Now >= end;
    /// <summary>„Schnell“ nimmt nur Browser und Programme mit eingebautem Browser.</summary>
    public bool OnlyQuickCaches { get; init; }

    private readonly SafetyPolicy policy = new(places);

    public List<CleanupItem> Scan(IReadOnlyList<RunningApp> running, ScanMeter meter, CancellationToken cancel = default)
    {
        var items = new List<CleanupItem>();
        Downloads(items, meter, cancel);
        Known(items, running, meter, cancel);
        Programs(items, running, meter, cancel);
        Reports(items, meter, cancel);
        Temporary(items, running, meter, cancel);
        return items.OrderByDescending(item => item.Bytes).ToList();
    }

    private void Known(List<CleanupItem> items, IReadOnlyList<RunningApp> running, ScanMeter meter, CancellationToken cancel)
    {
        foreach (var rule in CacheRules.All)
        {
            cancel.ThrowIfCancellationRequested();
            if (rule.Kind == CleanupKind.Developer ? !IncludesDeveloper : IsLate || OnlyQuickCaches && rule.Kind == CleanupKind.Caches && !rule.IsQuick) continue;
            var user = running.FirstOrDefault(app => rule.Processes.Contains(app.Process, StringComparer.OrdinalIgnoreCase))?.Name;
            foreach (var path in rule.Find(places))
                Add(items, path, rule.Kind, rule.Title, rule.Id, user is null && rule.Kind != CleanupKind.Developer && rule.Id != "ms-playwright", user, meter, cancel);
        }
    }

    /// <summary>Programme mit eingebautem Browser und Ordner, die „logs“ heißen und nur Protokolle enthalten.</summary>
    private void Programs(List<CleanupItem> items, IReadOnlyList<RunningApp> running, ScanMeter meter, CancellationToken cancel)
    {
        foreach (var data in new[] { places.Roaming, places.Local })
            foreach (var (name, facts) in Fs.List(data) ?? [])
            {
                cancel.ThrowIfCancellationRequested();
                if (IsLate) return;
                if (!facts.IsDirectory || facts.IsLink || CacheRules.Shared.Contains(name)) continue;
                var folder = Path.Combine(data, name);
                var user = User(name, folder, running);
                var isChromium = CacheRules.IsChromiumFolder(folder);
                foreach (var (inner, inside) in Fs.List(folder) ?? [])
                {
                    if (!inside.IsDirectory || inside.IsLink) continue;
                    var path = Path.Combine(folder, inner);
                    if (isChromium && CacheRules.ChromiumPieces.Contains(inner)) Add(items, path, CleanupKind.Caches, name, "chromium", user is null, user, meter, cancel);
                    else if (CacheRules.LogFolders.Contains(inner) && HoldsOnlyLogs(path, cancel)) Add(items, path, CleanupKind.Logs, name, "log", user is null, user, meter, cancel);
                }
            }
    }

    private static readonly HashSet<string> LogEndings = new(StringComparer.OrdinalIgnoreCase) { "log", "txt", "gz", "zip", "old", "etl", "dmp", "trace", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10" };
    private static bool HoldsOnlyLogs(string folder, CancellationToken cancel)
    {
        bool only = true, any = false;
        Walker.Walk(folder, entry =>
        {
            if (entry.IsDirectory) return only ? Step.Proceed : Step.Skip;
            any = true;
            only &= LogEndings.Contains(SafetyPolicy.Extension(entry.Name)) || entry.Name.Contains("log", StringComparison.OrdinalIgnoreCase) && SafetyPolicy.Extension(entry.Name).Length is 0 or > 6;
            return Step.Proceed;
        }, cancel: cancel);
        return only && any;
    }

    private void Reports(List<CleanupItem> items, ScanMeter meter, CancellationToken cancel)
    {
        foreach (var folder in SafetyPolicy.ReportFolders)
            foreach (var path in Fs.Children(Path.Combine(places.Local, folder)))
            {
                if (IsLate) return;
                // „AppCrash_programm.exe_…“ und „programm.exe.1234.dmp“
                var name = Path.GetFileName(path);
                var title = name.StartsWith("AppCrash_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("AppHang_", StringComparison.OrdinalIgnoreCase) ? name.Split('_')[1] : name.Split(".exe")[0];
                Add(items, path, CleanupKind.Logs, title, "absturz", true, null, meter, cancel);
            }
    }

    /// <summary>Temporäres, an dem seit einer Woche nichts geschrieben wurde.</summary>
    private void Temporary(List<CleanupItem> items, IReadOnlyList<RunningApp> running, ScanMeter meter, CancellationToken cancel)
    {
        var limit = Now.AddDays(-7).ToFileTimeUtc();
        foreach (var path in Fs.Children(places.Temporary))
        {
            cancel.ThrowIfCancellationRequested();
            if (IsLate) return;
            long newest = 0;
            Walker.Walk(path, entry => { newest = Math.Max(newest, entry.Facts.Modified); return newest > limit ? Step.Skip : Step.Proceed; }, cancel: cancel);
            if (newest <= 0 || newest > limit) continue;
            var name = Path.GetFileName(path);
            var user = User(name, path, running);
            Add(items, path, CleanupKind.Temporary, name, "", user is null, user, meter, cancel);
        }
    }

    private void Downloads(List<CleanupItem> items, ScanMeter meter, CancellationToken cancel)
    {
        foreach (var (name, facts) in Fs.List(places.Downloads) ?? [])
        {
            cancel.ThrowIfCancellationRequested();
            var ending = SafetyPolicy.Extension(name);
            var (kind, days) = SafetyPolicy.InstallerExtensions.Contains(ending) ? (CleanupKind.Installers, 14) : SafetyPolicy.PartialExtensions.Contains(ending) ? (CleanupKind.Partials, 7) : ((CleanupKind?)null, 0);
            if (kind is not { } found || facts.IsDirectory || facts.IsLink || facts.IsCloudOnly || (Now - facts.ModifiedTime).TotalDays <= days) continue;
            Add(items, Path.Combine(places.Downloads, name), found, name, "", false, null, meter, cancel);
        }
    }

    private void Add(List<CleanupItem> items, string path, CleanupKind kind, Phrase title, string id, bool recommended, string? user, ScanMeter meter, CancellationToken cancel)
    {
        // Was die Sicherheitsprüfung ablehnen würde, wird gar nicht erst angeboten.
        if (FileStamp.Of(path) is not { } stamp || !policy.Allows(path, RemovalScope.Cleanup)) return;
        var bytes = Walker.Size(path, meter, cancel).Bytes;
        if (bytes >= Minimum) items.Add(new(path, kind, title, id, bytes, recommended, user, stamp));
    }

    /// <summary>Welches laufende Programm benutzt diesen Ordner vermutlich? Verglichen werden Programmname und Programmordner.</summary>
    public static string? User(string folder, string path, IReadOnlyList<RunningApp> running)
    {
        static string Simple(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        var name = Simple(folder);
        if (name.Length < 3) return null;
        return running.FirstOrDefault(app => Simple(app.Process) == name || Simple(app.Name) == name
            || app.Path is { } program && (Fs.Relative(program, path) is not null || Fs.Parts(program).Any(part => Simple(part) == name)))?.Name;
    }

    /// <summary>Läuft inzwischen ein Programm, zu dem dieser Eintrag gehört?</summary>
    public static string? UserNow(string path, Places places, IReadOnlyList<RunningApp> running)
    {
        if (CacheRules.For(path, places) is { } rule) return running.FirstOrDefault(app => rule.Processes.Contains(app.Process, StringComparer.OrdinalIgnoreCase))?.Name;
        foreach (var data in new[] { places.Local, places.Roaming })
            if (Fs.Relative(path, places.Temporary) is null && Fs.Relative(path, data) is { } relative && Fs.Parts(relative) is [var owner, _]) return User(owner, Path.Combine(data, owner), running);
        return User(Path.GetFileName(path), path, running);
    }
}
