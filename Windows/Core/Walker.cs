namespace AbuCleaner.Core;

/// <summary>Fortschritt eines laufenden Suchlaufs. Die Oberfläche liest ihn regelmäßig ab.</summary>
public sealed class ScanMeter
{
    public readonly record struct Snapshot(int Files, long Bytes, string Location, Phrase? Phase, double? Fraction);
    private readonly Lock gate = new();
    private Snapshot state = new(0, 0, "", null, null);
    public Snapshot Now { get { lock (gate) return state; } }
    public void Update(Func<Snapshot, Snapshot> change) { lock (gate) state = change(state); }
    public void Phase(Phrase phase) => Update(now => now with { Phase = phase });
    public void Add(int files, long bytes, string location) => Update(now => now with { Files = now.Files + files, Bytes = now.Bytes + bytes, Location = location });
}

public sealed class Entry(string path, string name, FileFacts facts, int level)
{
    private List<(string Name, FileFacts Facts)>? children;
    private bool isListed;
    public string Path => path;
    public string Name => name;
    public FileFacts Facts => facts;
    public int Level => level;
    public bool IsDirectory => facts.IsDirectory;
    public bool IsHidden => name.StartsWith('.') || facts.IsHidden || facts.IsSystem;

    /// <summary>Inhalt des Ordners, nur einmal gelesen. <c>null</c>, wenn er sich nicht lesen lässt.</summary>
    public List<(string Name, FileFacts Facts)>? Children
    {
        get { if (!isListed) { children = Fs.List(path); isListed = true; } return children; }
    }
}

public enum Step { Proceed, Skip }

/// <summary>Liest Ordnerbäume, ohne Links oder anderen Laufwerken zu folgen und ohne nur in der Cloud liegende Inhalte herunterzuladen.</summary>
public static class Walker
{
    /// <summary>Gibt zurück, wie viele Ordner sich nicht lesen ließen.</summary>
    public static int Walk(string root, Func<Entry, Step> visit, Action<Entry>? leave = null, CancellationToken cancel = default)
    {
        int unreadable = 0, counter = 0;
        if (Fs.Stat(root) is not { } facts) return 1;
        if (facts.IsLink) return 0;
        var top = new Entry(root, Path.GetFileName(root), facts, 0);
        if (visit(top) == Step.Skip || !top.IsDirectory) return 0;
        var open = new Stack<(Entry Folder, int Next)>();
        open.Push((top, 0));
        while (open.Count > 0)
        {
            var (folder, next) = open.Pop();
            var children = folder.Children;
            if (children is null) unreadable++;
            if (children is null || next >= children.Count) { leave?.Invoke(folder); continue; }
            open.Push((folder, next + 1));
            if (++counter % 256 == 0) cancel.ThrowIfCancellationRequested();
            var (name, found) = children[next];
            if (found.IsLink) continue;
            var entry = new Entry(Path.Combine(folder.Path, name), name, found, folder.Level + 1);
            if (!entry.IsDirectory) { visit(entry); continue; }
            if (found.IsCloudOnly || visit(entry) == Step.Skip) continue;
            open.Push((entry, 0));
        }
        return unreadable;
    }

    public readonly record struct Measure(long Bytes, int Files, int Unreadable);

    /// <summary>Tatsächlich belegter Platz. Harte Links zählen nur einmal.</summary>
    public static Measure Size(string path, ScanMeter? meter = null, CancellationToken cancel = default)
    {
        long bytes = 0, pendingBytes = 0;
        int files = 0, pendingFiles = 0;
        var seen = new HashSet<ulong>();
        void Flush(string location) { meter?.Add(pendingFiles, pendingBytes, location); pendingFiles = 0; pendingBytes = 0; }
        var unreadable = Walk(path, entry =>
        {
            if (entry.IsDirectory) return Step.Proceed;
            if (entry.Facts.Index != 0 && !seen.Add(entry.Facts.Index)) return Step.Proceed;
            bytes += entry.Facts.Allocated; files++;
            pendingBytes += entry.Facts.Allocated;
            if (++pendingFiles >= 500) Flush(Path.GetDirectoryName(entry.Path) ?? path);
            return Step.Proceed;
        }, cancel: cancel);
        Flush(path);
        return new(bytes, files, unreadable);
    }
}
