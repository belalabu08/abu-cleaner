using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AbuCleaner.Core;

public sealed record RemovalItem
{
    public required string Path { get; init; }
    public required Phrase Title { get; init; }
    public required long Bytes { get; init; }
    public required RemovalScope Scope { get; init; }
    /// <summary>Fehlt nur bei Programmen und Einträgen der Registrierung.</summary>
    public FileStamp? Stamp { get; init; }
    public Phrase? Note { get; init; }
    /// <summary>Bei Duplikaten: die Kopie, die bleibt und noch identisch sein muss.</summary>
    public string? Twin { get; init; }
    /// <summary>Bei ähnlichen Fotos: ein Bild der Gruppe, das bleibt und noch da sein muss.</summary>
    public string? Companion { get; init; }
    public Risk Risk { get; init; } = Risk.Medium;
    /// <summary>Nur zur Anzeige. Entscheidet nie darüber, was entfernt wird.</summary>
    public Explanation? About { get; init; }
    public InstalledApp? Program { get; init; }
    public StartupItem? Startup { get; init; }
}

/// <summary>Findet zu einem gespeicherten Titel die englische Fassung. So wechselt auch ein alter Verlauf mit der Sprache.</summary>
public static class Recorded
{
    public static Phrase Phrase(string german)
    {
        static Phrase Known(string name) => CacheRules.All.FirstOrDefault(rule => rule.Title.German == name)?.Title ?? new(name, name);
        foreach (var kind in Enum.GetValues<CleanupKind>())
            if (kind.Label(new("", "")).German is { Length: > 0 } ending && german.Length > ending.Length && german.EndsWith(ending, StringComparison.Ordinal)) return kind.Label(Known(german[..^ending.Length]));
        foreach (var area in Leftover.Areas)
            if (Leftover.Label("", area).German is var ending && german.Length > ending.Length && german.EndsWith(ending, StringComparison.Ordinal)) return Leftover.Label(german[..^ending.Length], area);
        return GuidedScanner.LoginItem("").German is var start && german.StartsWith(start, StringComparison.Ordinal) ? GuidedScanner.LoginItem(german[start.Length..]) : Known(german);
    }
}

public enum HistoryKind { File, Program, Startup }

public sealed record HistoryEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required DateTime Date { get; init; }
    /// <summary>Immer die deutsche Fassung, wie schon in älteren Ausgaben. Gezeigt wird <see cref="Name"/>.</summary>
    public required string Title { get; init; }
    [JsonIgnore] public Phrase Name => Recorded.Phrase(Title);
    public required string OriginalPath { get; init; }
    public required string TrashPath { get; init; }
    public required long Bytes { get; init; }
    public FileStamp? Stamp { get; init; }
    public DateTime? RestoredAt { get; init; }
    /// <summary>Alle Aktionen zwischen Start und Ende der App bilden eine Sitzung.</summary>
    public Guid? Session { get; init; }
    public DateTime? EmptiedAt { get; init; }
    public HistoryKind Kind { get; init; }
    public RegistryPlace? Place { get; init; }
    public RegistryData? Data { get; init; }
    [JsonIgnore] public bool CanRestore => RestoredAt is null && EmptiedAt is null && Kind != HistoryKind.Program;
}

/// <summary>Kurzer Bericht über alles, was in einer Sitzung aufgeräumt wurde.</summary>
public sealed record SessionReport(string Id, DateTime Date, IReadOnlyList<HistoryEntry> Entries)
{
    public long Moved => Entries.Where(entry => entry.RestoredAt is null).Sum(entry => entry.Bytes);
    public int Restored => Entries.Count(entry => entry.RestoredAt is not null);
    public long Freed => Entries.Where(entry => entry.EmptiedAt is not null || entry.Kind == HistoryKind.Program).Sum(entry => entry.Bytes);
    public static List<SessionReport> Group(IEnumerable<HistoryEntry> entries) =>
        entries.GroupBy(entry => entry.Session?.ToString() ?? $"tag-{entry.Date:yyyy-MM-dd}").Select(group => new SessionReport(group.Key, group.Min(entry => entry.Date), group.ToList())).ToList();
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<HistoryEntry>))] [JsonSerializable(typeof(List<SpaceSample>))]
internal sealed partial class CoreJson : JsonSerializerContext;

public static class SafeFile
{
    /// <summary>Erst vollständig daneben schreiben, dann tauschen: Ein Absturz kann nie eine halbe Datei hinterlassen.</summary>
    public static void Write(string file, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file + ".neu", data);
        File.Move(file + ".neu", file, true);
    }
}

/// <summary>Verlauf aller entfernten Objekte, lokal gespeichert.</summary>
public sealed class HistoryStore
{
    public const int Limit = 2_000;
    private readonly string file;
    private readonly Lock gate = new();
    private List<HistoryEntry> list = [];

    public HistoryStore(Places places)
    {
        file = Path.Combine(places.Support, "verlauf.json");
        if (!File.Exists(file)) return;
        try { list = JsonSerializer.Deserialize(File.ReadAllBytes(file), CoreJson.Default.ListHistoryEntry) ?? []; }
        catch (JsonException)
        {
            // Beschädigten Verlauf aufheben statt überschreiben.
            try { File.Move(file, $"{file}.beschaedigt-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}"); } catch (IOException) { }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public IReadOnlyList<HistoryEntry> Entries { get { lock (gate) return list.ToList(); } }

    public void Add(HistoryEntry entry) => Change(all => { all.Insert(0, entry); if (all.Count > Limit) all.RemoveRange(Limit, all.Count - Limit); });
    public void MarkRestored(Guid id, DateTime date) => Change(all => { var index = all.FindIndex(entry => entry.Id == id); if (index >= 0) all[index] = all[index] with { RestoredAt = date }; });
    public void MarkEmptied(IReadOnlySet<string> paths, DateTime date) => Change(all =>
    {
        for (var index = 0; index < all.Count; index++)
            if (all[index].CanRestore && all[index].Kind == HistoryKind.File && paths.Contains(all[index].TrashPath)) all[index] = all[index] with { EmptiedAt = date };
    });

    private void Change(Action<List<HistoryEntry>> change)
    {
        lock (gate) { change(list); SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(list, CoreJson.Default.ListHistoryEntry)); }
    }
}

/// <param name="NeedsPermission">Windows verweigert den Zugriff. Dann hilft nur der Explorer mit Administratorrechten.</param>
public sealed record RemovalFailure(RemovalItem Item, Phrase Message, bool NeedsPermission);

public sealed class RemovalReport
{
    public List<HistoryEntry> Removed { get; } = [];
    public List<RemovalFailure> Failed { get; } = [];
    public bool HistoryProblem { get; set; }
    /// <summary>Nach einem Abbruch nicht mehr angefasst.</summary>
    public int Untouched { get; set; }
    public long Bytes => Removed.Sum(entry => entry.Bytes);
}

public enum RestoreProblem { Gone, Occupied, Replaced }
public sealed class RestoreException(RestoreProblem problem) : ReportedException(problem switch
{
    RestoreProblem.Gone => P("The item is no longer in the Recycle Bin. Check in Explorer.", "Das Objekt liegt nicht mehr im Papierkorb. Schau im Explorer nach."),
    RestoreProblem.Occupied => P("There’s now something with the same name in the original place. Nothing was overwritten.", "Am ursprünglichen Ort liegt inzwischen etwas mit demselben Namen. Es wurde nichts überschrieben."),
    _ => P("The Recycle Bin now holds something else under this name. Please check in Explorer.", "Im Papierkorb liegt unter diesem Namen inzwischen etwas anderes. Bitte im Explorer prüfen."),
}) { public RestoreProblem Problem => problem; }

/// <summary>Startet das Deinstallationsprogramm eines Programms und wartet, bis es fertig ist.</summary>
public interface IUninstaller { void Run(InstalledApp app, CancellationToken cancel); }

public sealed class RemovalService(SafetyPolicy policy, ITrasher trasher, HistoryStore history, IRegistry registry, IUninstaller uninstaller)
{
    public Guid Session { get; init; } = Guid.NewGuid();
    public HistoryStore History => history;

    public RemovalReport Remove(IReadOnlyList<RemovalItem> items, Action<int>? progress = null, CancellationToken cancel = default)
    {
        var report = new RemovalReport();
        var doomed = items.Select(item => item.Path).ToHashSet(Fs.PathComparer);
        // Programme zuerst: Bleibt eines installiert, dürfen seine Einstellungen nicht verschwinden.
        var ordered = items.OrderBy(item => item.Scope == RemovalScope.App ? 0 : 1).ToList();
        for (var index = 0; index < ordered.Count; index++)
        {
            // Abbruch wirkt zwischen zwei Objekten, nie mitten in einem.
            if (cancel.IsCancellationRequested) { report.Untouched = ordered.Count - index; break; }
            progress?.Invoke(index);
            var item = ordered[index];
            if (item.Scope == RemovalScope.Leftover && report.Failed.FirstOrDefault(failure => failure.Item.Scope == RemovalScope.App) is { } blocked)
            {
                report.Failed.Add(new(item, Both(() => L($"Left in place because “{blocked.Item.Title}” wasn’t removed.", $"Blieb liegen, weil „{blocked.Item.Title}“ nicht entfernt wurde.")), false));
                continue;
            }
            try
            {
                if (item.Program is { } program) { Uninstall(program, cancel); Record(item, "", HistoryKind.Program, report); }
                else if (item.Startup is { File: null } startup) { RemoveStartup(startup); Record(item, "", HistoryKind.Startup, report); }
                else { Verify(item, doomed); Record(item, trasher.Trash(item.Path), HistoryKind.File, report); }
            }
            catch (OperationCanceledException) { report.Untouched = ordered.Count - index; break; }
            catch (Exception error) when (error is not OutOfMemoryException) { report.Failed.Add(Failure(item, error)); }
        }
        if (report.Untouched == 0) progress?.Invoke(items.Count);
        return report;
    }

    /// <summary>Alle Prüfungen unmittelbar vor dem Verschieben.</summary>
    public void Verify(RemovalItem item, IReadOnlySet<string>? doomed = null)
    {
        policy.Check(item.Path, item.Scope);
        if (item.Stamp is null || FileStamp.Of(item.Path) != item.Stamp) throw new RefusalException(Refusal.Changed);
        if (item.Startup is { File: { } file } && !CommandLines.IsMissing(ShortcutTarget.Read(file))) throw new RefusalException(Refusal.Changed);
        if (item.Twin is { } twin && (Fs.Same(twin, item.Path) || doomed?.Contains(twin) == true || FileStamp.Of(twin) is not { } other
            || other.IsSameObject(item.Stamp) || !ContentHash.Identical(twin, item.Path))) throw new RefusalException(Refusal.TwinMissing);
        if (item.Companion is { } companion && (Fs.Same(companion, item.Path) || doomed?.Contains(companion) == true || FileStamp.Of(companion) is not { } stays
            || stays.IsSameObject(item.Stamp))) throw new RefusalException(Refusal.CompanionMissing);
    }

    private void Uninstall(InstalledApp app, CancellationToken cancel)
    {
        SafetyPolicy.CheckProgram(app.Entry.Key.Split('\\')[^1], app.Name);
        if (registry.Values(app.Entry) is not { } values || values.GetValueOrDefault("DisplayName")?.Text?.Trim() != app.Name) throw new RefusalException(Refusal.Missing);
        uninstaller.Run(app, cancel);
        if (registry.Values(app.Entry)?.ContainsKey("DisplayName") == true) throw new ReportedException(P("The app is still installed, so its data wasn’t touched.", "Das Programm ist noch installiert. Seine Daten bleiben deshalb unberührt."));
    }

    /// <summary>Nur ein eigener Autostart-Eintrag, der noch genau so dasteht und dessen Programm wirklich fehlt.</summary>
    private void RemoveStartup(StartupItem item)
    {
        if (item.Place != new RegistryPlace(Hive.User, StartupScanner.Run) || item.Data is null) throw new RefusalException(Refusal.OutsideAllowedArea);
        if (registry.Values(item.Place)?.GetValueOrDefault(item.Label) is not { } now) throw new RefusalException(Refusal.Missing);
        if (!now.Equals(item.Data) || !CommandLines.IsMissing(CommandLines.Parse(now.Text)?.Program)) throw new RefusalException(Refusal.Changed);
        registry.Delete(item.Place, item.Label);
    }

    private void Record(RemovalItem item, string destination, HistoryKind kind, RemovalReport report)
    {
        var entry = new HistoryEntry
        {
            Date = DateTime.Now, Title = item.Title.German, OriginalPath = item.Path, TrashPath = destination, Bytes = item.Bytes, Stamp = item.Stamp, Session = Session, Kind = kind,
            Place = kind == HistoryKind.Startup ? item.Startup?.Place : null, Data = kind == HistoryKind.Startup ? item.Startup?.Data : null,
        };
        report.Removed.Add(entry);
        try { history.Add(entry); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { report.HistoryProblem = true; }
    }

    public void Restore(HistoryEntry entry)
    {
        if (entry.Kind == HistoryKind.Program) throw new RestoreException(RestoreProblem.Gone);
        if (entry.Kind == HistoryKind.Startup)
        {
            var name = entry.OriginalPath.Split('\\')[^1];
            if (entry.Place is not { } place || entry.Data is not { } data) throw new RestoreException(RestoreProblem.Gone);
            name = entry.OriginalPath.StartsWith(place + "\\", StringComparison.OrdinalIgnoreCase) ? entry.OriginalPath[(place.ToString().Length + 1)..] : name;
            if (registry.Values(place)?.ContainsKey(name) == true) throw new RestoreException(RestoreProblem.Occupied);
            registry.Set(place, name, data);
        }
        else
        {
            if (FileStamp.Of(entry.TrashPath) is not { } current) throw new RestoreException(RestoreProblem.Gone);
            var info = RecycleBin.InfoFile(entry.TrashPath);
            // Auf USB-Sticks (exFAT) ändert sich die Kennung beim Verschieben. Dann entscheiden Ursprung, Größe und Datum.
            var same = entry.Stamp is { } stamp && current.IsDirectory == stamp.IsDirectory
                && (current.Index == stamp.Index || !stamp.IsDirectory && current.Size == stamp.Size && current.Modified == stamp.Modified) && Fs.Same(RecycleBin.ReadInfo(info)?.Origin, entry.OriginalPath);
            if (!same) throw new RestoreException(RestoreProblem.Replaced);
            if (Fs.Exists(entry.OriginalPath)) throw new RestoreException(RestoreProblem.Occupied);
            Directory.CreateDirectory(Path.GetDirectoryName(entry.OriginalPath)!);
            if (current.IsDirectory) Directory.Move(entry.TrashPath, entry.OriginalPath); else File.Move(entry.TrashPath, entry.OriginalPath, false);
            try { File.Delete(info); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        try { history.MarkRestored(entry.Id, DateTime.Now); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public static RemovalFailure Failure(RemovalItem item, Exception error)
    {
        var code = error.HResult & 0xFFFF;
        var isShell = (uint)error.HResult >> 16 == 0x8027;   // Meldungen der Shell beim Verschieben
        var isFile = error is IOException or COMException && !isShell;
        // 5: Zugriff verweigert, 32 und 33: von einem anderen Programm geöffnet
        var denied = error is UnauthorizedAccessException || isFile && code == 5 || isShell && code is 0x02 or 0x21;
        var busy = isFile && code is 32 or 33 || isShell && code is 0x27 or 0x28;
        var message = denied ? P("Windows doesn’t allow Abu Cleaner access here.", "Windows erlaubt Abu Cleaner den Zugriff hier nicht.") : busy ? P("Being used by an app right now. Close it and try again.", "Wird gerade von einem Programm benutzt. Schließ es und versuch es noch mal.")
            : error is COMException ? P($"Windows couldn’t move this (error 0x{error.HResult:X8}).", $"Windows konnte das nicht verschieben (Fehler 0x{error.HResult:X8}).") : Explained.Of(error);
        return new(item, message, denied);
    }
}

public static class ContentHash
{
    private const int Chunk = 1 << 20;
    private static FileStream? Open(string path)
    {
        try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Anfang und Ende. Schließt die meisten verschiedenen Dateien ohne vollständiges Lesen aus.</summary>
    public static string? Edges(string path, long size)
    {
        using var file = Open(path);
        if (file is null) return null;
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[65_536];
            hash.AppendData(buffer, 0, file.ReadAtLeast(buffer, buffer.Length, false));
            if (size > 131_072) { file.Seek(size - 65_536, SeekOrigin.Begin); hash.AppendData(buffer, 0, file.ReadAtLeast(buffer, buffer.Length, false)); }
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (IOException) { return null; }
    }

    public static string? Full(string path, CancellationToken cancel = default)
    {
        using var file = Open(path);
        if (file is null) return null;
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[Chunk];
            for (int count; (count = file.Read(buffer)) > 0;) { hash.AppendData(buffer, 0, count); cancel.ThrowIfCancellationRequested(); }
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (IOException) { return null; }
    }

    /// <summary>Vergleicht Byte für Byte, unmittelbar bevor eine Kopie entfernt wird.</summary>
    public static bool Identical(string first, string second)
    {
        using var a = Open(first); using var b = Open(second);
        if (a is null || b is null) return false;
        try
        {
            byte[] left = new byte[Chunk], right = new byte[Chunk];
            while (true)
            {
                int x = a.ReadAtLeast(left, Chunk, false), y = b.ReadAtLeast(right, Chunk, false);
                if (x != y || !left.AsSpan(0, x).SequenceEqual(right.AsSpan(0, y))) return false;
                if (x == 0) return true;
            }
        }
        catch (IOException) { return false; }
    }
}
