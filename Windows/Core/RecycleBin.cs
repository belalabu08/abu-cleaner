using System.Security.Principal;
using System.Text;

namespace AbuCleaner.Core;

/// <summary>Verschiebt etwas in den Papierkorb. Endgültig gelöscht wird nur beim ausdrücklichen Leeren (<see cref="TrashEmptier"/>).</summary>
public interface ITrasher { string Trash(string path); }

/// <param name="Path">Das Objekt im Papierkorb, unter Windows „$R…“</param>
/// <param name="Name">Sein ursprünglicher Name</param>
/// <param name="Origin">Sein ursprünglicher Ort</param>
public sealed record TrashItem(string Path, string Name, string Origin, long Bytes, FileStamp Stamp);

public sealed class TrashReport
{
    public HashSet<string> Deleted { get; } = new(Fs.PathComparer);
    public long Bytes { get; set; }
    public int Failed { get; set; }
    /// <summary>Nach einem Abbruch nicht mehr angefasst.</summary>
    public int Untouched { get; set; }
}

/// <summary>
/// Liest den Papierkorb dieses Benutzers. Je Laufwerk gibt es einen Ordner; zu jedem Objekt „$Rabc.txt“
/// gehört eine kleine Datei „$Iabc.txt“ mit ursprünglichem Ort und Größe.
/// </summary>
public sealed class RecycleBin(Places places)
{
    public List<string> Folders()
    {
        if (places.DemoBin is { } demo) return [demo];
        if (!OperatingSystem.IsWindows()) return [];
        using var user = WindowsIdentity.GetCurrent();
        if (user.User?.Value is not { } id) return [];
        var folders = new List<string>();
        foreach (var drive in DriveInfo.GetDrives())
            if (drive.DriveType is DriveType.Fixed or DriveType.Removable)
                folders.Add(System.IO.Path.Combine(drive.Name, "$Recycle.Bin", id));
        return folders;
    }

    public static (string Origin, DateTime Deleted)? ReadInfo(string file)
    {
        try
        {
            var data = File.ReadAllBytes(file);
            if (data.Length < 28) return null;
            var version = BitConverter.ToInt64(data, 0);
            var start = version switch { 1 => 24, 2 => 28, _ => -1 };
            if (start < 0) return null;
            var origin = Encoding.Unicode.GetString(data, start, (data.Length - start) & ~1).Split('\0')[0];
            var ticks = BitConverter.ToInt64(data, 16);
            return origin.Length == 0 ? null : (origin, ticks > 0 && ticks < DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(ticks).ToLocalTime() : default);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    public static string InfoFile(string item) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(item)!, "$I" + System.IO.Path.GetFileName(item)[2..]);

    private IEnumerable<(string Path, string Origin, DateTime Deleted, FileFacts Facts)> Records(string folder)
    {
        var entries = Fs.List(folder) ?? [];
        var names = entries.ToDictionary(entry => entry.Name, entry => entry.Facts, Fs.PathComparer);
        foreach (var (name, _) in entries)
            if (name.StartsWith("$I", StringComparison.OrdinalIgnoreCase) && names.TryGetValue("$R" + name[2..], out var facts) && !facts.IsLink
                && ReadInfo(System.IO.Path.Combine(folder, name)) is var (origin, deleted))
                yield return (System.IO.Path.Combine(folder, "$R" + name[2..]), origin, deleted, facts);
    }

    /// <summary><c>null</c>, wenn Windows das Lesen nicht erlaubt.</summary>
    public List<TrashItem>? Contents(CancellationToken cancel = default)
    {
        var items = new List<TrashItem>();
        var existing = Folders().Where(Fs.Exists).ToList();
        var readable = 0;
        foreach (var folder in existing)
        {
            if (Fs.List(folder) is null) continue;
            readable++;
            foreach (var (path, origin, _, facts) in Records(folder))
            {
                cancel.ThrowIfCancellationRequested();
                items.Add(new TrashItem(path, System.IO.Path.GetFileName(origin.TrimEnd('\\', '/')), origin, Walker.Size(path, cancel: cancel).Bytes, FileStamp.Of(facts)));
            }
        }
        return existing.Count > 0 && readable == 0 ? null : items.OrderByDescending(item => item.Bytes).ToList();
    }

    /// <summary>Sucht das eben Verschobene: gleicher Ursprung und dasselbe Objekt, sonst das zuletzt gelöschte mit diesem Ursprung.</summary>
    public string? Find(string origin, FileStamp? stamp)
    {
        var found = Folders().SelectMany(Records).Where(record => Fs.Same(record.Origin, origin)).OrderByDescending(record => record.Deleted).ToList();
        foreach (var record in found) if (stamp is not null && FileStamp.Of(record.Facts).IsSameObject(stamp)) return record.Path;
        return found.Count > 0 ? found[0].Path : null;
    }

    public bool Holds(string path) => System.IO.Path.GetFileName(path).StartsWith("$R", StringComparison.OrdinalIgnoreCase)
        && Fs.Canonical(System.IO.Path.GetDirectoryName(path) ?? "") is { } parent && Folders().Any(folder => Fs.Same(Fs.Canonical(folder), parent));

    /// <summary>Damit das Symbol auf dem Desktop voll oder leer aussieht, wie es ist.</summary>
    public void Refresh() { if (OperatingSystem.IsWindows() && !places.IsDemo) SystemTrasher.SHUpdateRecycleBinIcon(); }
}

/// <summary>Papierkorb der Demo und der Tests, im selben Aufbau wie der von Windows.</summary>
public sealed class FolderTrasher(string folder) : ITrasher
{
    public string Trash(string path)
    {
        Directory.CreateDirectory(folder);
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        string item;
        do item = Path.Combine(folder, "$R" + string.Concat(Enumerable.Range(0, 6).Select(_ => letters[Random.Shared.Next(letters.Length)])) + Path.GetExtension(path));
        while (Fs.Exists(item) || Fs.Exists(RecycleBin.InfoFile(item)));
        var facts = Fs.Stat(path) ?? throw new FileNotFoundException();
        if (facts.IsDirectory) Directory.Move(path, item); else File.Move(path, item);
        using var info = new BinaryWriter(File.Create(RecycleBin.InfoFile(item)));
        info.Write(2L); info.Write(facts.Size); info.Write(DateTime.UtcNow.ToFileTimeUtc()); info.Write(path.Length + 1); info.Write(Encoding.Unicode.GetBytes(path + "\0"));
        return item;
    }
}

/// <summary>
/// Die einzige Stelle, an der endgültig gelöscht wird: genau die Objekte aus dem Papierkorb,
/// die vorher angezeigt und bestätigt wurden. Später Hinzugekommenes bleibt liegen.
/// </summary>
public sealed class TrashEmptier(RecycleBin bin)
{
    public List<TrashItem>? Contents(CancellationToken cancel = default) => bin.Contents(cancel);

    public TrashReport Delete(IReadOnlyList<TrashItem> items, ScanMeter? meter = null, CancellationToken cancel = default)
    {
        var report = new TrashReport();
        for (var index = 0; index < items.Count; index++)
        {
            if (cancel.IsCancellationRequested) { report.Untouched = items.Count - index; break; }
            var item = items[index];
            if (!bin.Holds(item.Path) || FileStamp.Of(item.Path) != item.Stamp || !TryErase(item.Path)) { report.Failed++; continue; }
            try { File.Delete(RecycleBin.InfoFile(item.Path)); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            report.Deleted.Add(item.Path);
            report.Bytes += item.Bytes;
            meter?.Update(now => now with { Files = report.Deleted.Count });
        }
        if (report.Deleted.Count > 0) bin.Refresh();
        return report;
    }

    private static bool TryErase(string path)
    {
        try { Erase(path); return !Fs.Exists(path); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Verweise werden selbst gelöscht, nie das, worauf sie zeigen.</summary>
    private static void Erase(string path)
    {
        if (Fs.Stat(path) is not { } facts) return;
        if (facts.IsDirectory && !facts.IsLink) foreach (var (name, _) in Fs.List(path) ?? throw new UnauthorizedAccessException()) Erase(Path.Combine(path, name));
        // Schreibgeschütztes ließe sich sonst nicht löschen.
        if (OperatingSystem.IsWindows() && !facts.IsLink) File.SetAttributes(path, facts.IsDirectory ? FileAttributes.Directory : FileAttributes.Normal);
        if (facts.IsDirectory && (OperatingSystem.IsWindows() || !facts.IsLink)) Directory.Delete(path, false); else File.Delete(path);
    }
}
