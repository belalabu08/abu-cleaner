namespace AbuCleaner.Core;

public enum SuggestionKind { Rebuildable, Installers, Trash, OldFiles, UnusedApps }
public sealed record Suggestion(SuggestionKind Kind, Phrase Title, Phrase Reason, long Bytes, Risk Risk);

/// <summary>Leitet aus den Analysen wenige, begründete Vorschläge ab. Es wird nichts vorausgewählt oder ausgeführt.</summary>
public static class Advisor
{
    public static List<Suggestion> Suggestions(IReadOnlyList<CleanupItem> cleanup, StorageMap? map, IReadOnlyList<TrashItem>? trash, IReadOnlyList<InstalledApp> apps,
        IReadOnlyDictionary<string, long> sizes, IReadOnlyCollection<string>? inUse = null, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        var list = new List<Suggestion>();
        void Add(SuggestionKind kind, long bytes, long minimum, Risk risk, Phrase title, Phrase reason) { if (bytes >= minimum) list.Add(new(kind, title, reason, bytes, risk)); }
        Add(SuggestionKind.Rebuildable, cleanup.Where(item => item.Risk == Risk.Low).Sum(item => item.Bytes), 1_000_000, Risk.Low, P("Temporary files", "Zwischendateien"), P("Recreated when needed", "Entstehen bei Bedarf neu"));
        Add(SuggestionKind.Installers, cleanup.Where(item => item.Kind == CleanupKind.Installers).Sum(item => item.Bytes), 1_000_000, Risk.Medium, P("Old installers", "Alte Installer"), P("Usually no longer needed", "Meist überflüssig"));
        Add(SuggestionKind.Trash, (trash ?? []).Sum(item => item.Bytes), 1_000_000, Risk.High, P("Recycle Bin", "Papierkorb"), P("Only freed when you empty it", "Wird erst beim Leeren frei"));
        var old = (map?.LargeFiles ?? []).Where(file => (now - file.Modified).TotalDays > 365).ToList();
        Add(SuggestionKind.OldFiles, old.Sum(file => file.Bytes), StorageMapper.LargeLimit, Risk.High, P("Large old files", "Große alte Dateien"), Both(() => L($"{old.Count.Counted(L("file", "Datei"), L("files", "Dateien"))}, unchanged for over a year", $"{old.Count.Counted(L("file", "Datei"), L("files", "Dateien"))}, über ein Jahr unverändert")));
        var unused = apps.Where(app => IsUnused(app, now, inUse)).ToList();
        Add(SuggestionKind.UnusedApps, unused.Sum(app => sizes.GetValueOrDefault(app.Id)), 1_000_000, Risk.Medium, P("Unused apps", "Unbenutzte Programme"), Both(() => L($"{unused.Count.Counted(L("app", "Programm"), L("apps", "Programme"))}, not opened for six months", $"{unused.Count.Counted(L("app", "Programm"), L("Apps", "Programme"))}, ein halbes Jahr nicht geöffnet")));
        return list.OrderBy(item => item.Risk).ThenByDescending(item => item.Bytes).ToList();
    }

    /// <summary>Nur mit echtem Datum. Was von selbst startet, taucht in der Liste von Windows nicht auf und gilt deshalb nie als unbenutzt.</summary>
    public static bool IsUnused(InstalledApp app, DateTime now, IReadOnlyCollection<string>? inUse = null) =>
        app.LastUsed is { } last && (now - last).TotalDays > 180
        && inUse?.Any(program => app.Folder is { } folder && Fs.Relative(program, folder) is not null || Fs.Same(program, app.Executable)) != true;
}
