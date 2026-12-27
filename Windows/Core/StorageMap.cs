namespace AbuCleaner.Core;

public enum FileKind { Video, Photo, Music, Document, Archive, Other }

public static class FileKinds
{
    public static string Title(this FileKind kind) => kind switch
    {
        FileKind.Video => "Videos", FileKind.Photo => L("Photos and images", "Fotos und Bilder"), FileKind.Music => L("Music and audio", "Musik und Ton"), FileKind.Document => L("Documents", "Dokumente"),
        FileKind.Archive => L("Archives and installers", "Archive und Installationsdateien"), _ => L("Other", "Anderes"),
    };
    private static readonly Dictionary<string, FileKind> Table = Build();
    private static Dictionary<string, FileKind> Build()
    {
        var table = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        foreach (var (kind, list) in new[]
        {
            (FileKind.Video, "mov mp4 m4v avi mkv webm mpg mpeg wmv mts m2ts 3gp vob tvlibrary imovielibrary fcpbundle"),
            (FileKind.Photo, "jpg jpeg png heic heif gif tif tiff bmp webp raw cr2 cr3 nef arw dng raf orf psd ai svg photoslibrary aplibrary lrlibrary"),
            (FileKind.Music, "mp3 m4a wav aif aiff flac ogg opus wma aac caf mid flp als band logicx musiclibrary"),
            (FileKind.Document, "pdf doc docx pages odt rtf rtfd txt md xls xlsx xlsm ods numbers csv ppt pptx odp key one epub html eml msg pst"),
            (FileKind.Archive, "zip rar 7z tar gz tgz bz2 xz cab exe msi msix msixbundle appx appxbundle iso img vhd vhdx dmg pkg"),
        }) foreach (var ending in list.Split(' ')) table[ending] = kind;
        return table;
    }
    public static FileKind Of(string path) => Table.GetValueOrDefault(SafetyPolicy.Extension(path), FileKind.Other);
}

public sealed class FolderNode(string path)
{
    public string Path => path;
    public long Bytes { get; set; }
    public int Files { get; set; }
    /// <summary>Mediathek oder Programm: wird als ein Objekt gezeigt.</summary>
    public bool IsPackage { get; set; }
    public List<FolderNode> Children { get; private set; } = [];
    public void Sort() => Children = Children.OrderByDescending(child => child.Bytes).ToList();

    public void Subtract(string gone, long size)
    {
        if (Fs.Relative(gone, path) is null) return;
        Bytes = Math.Max(0, Bytes - size);
        var index = Children.FindIndex(child => Fs.Same(child.Path, gone));
        if (index >= 0) { Files = Math.Max(0, Files - Children[index].Files); Children.RemoveAt(index); return; }
        if (Children.Find(child => Fs.Relative(gone, child.Path) is not null) is { } holder)
        {
            var before = holder.Files;
            holder.Subtract(gone, size);
            Files = Math.Max(0, Files - (before - holder.Files));
            Sort();
        }
        else Files = Math.Max(0, Files - 1);
    }
}

public sealed class KindUsage(FileKind kind)
{
    public FileKind Kind => kind;
    public long Bytes { get; set; }
    public int Files { get; set; }
    public List<FoundFile> Largest { get; } = [];
}

public sealed class StorageMap(FolderNode root)
{
    public FolderNode Root => root;
    public List<KindUsage> Kinds { get; set; } = [];
    /// <summary>Persönliche Dateien ab <see cref="StorageMapper.LargeLimit"/>, größte zuerst.</summary>
    public List<FoundFile> LargeFiles { get; } = [];
    public int Unreadable { get; set; }

    public long Usage(StorageCategory category, Places places) =>
        category.Folders(places).Sum(folder => root.Children.Where(child => Fs.Same(child.Path, folder) || Fs.Same(child.Path, Fs.Canonical(folder))).Sum(child => child.Bytes));

    /// <summary>Nimmt Entferntes aus der Karte. Mit bekannter Größe schrumpfen auch die Ordner darüber.</summary>
    public void Remove(IReadOnlySet<string> gone, IReadOnlyDictionary<string, long>? bytes = null)
    {
        foreach (var (path, size) in bytes ?? new Dictionary<string, long>()) if (gone.Contains(path)) root.Subtract(path, size);
        LargeFiles.RemoveAll(file => gone.Contains(file.Path));
        foreach (var kind in Kinds)
        {
            var lost = kind.Largest.Where(file => gone.Contains(file.Path)).ToList();
            kind.Largest.RemoveAll(lost.Contains);
            kind.Bytes -= lost.Sum(file => file.Bytes);
            kind.Files -= lost.Count;
        }
    }
}

/// <summary>Liest einen Ordner genau einmal und leitet daraus Ordnergrößen, Dateitypen und große Dateien ab.</summary>
public sealed class StorageMapper(Places places)
{
    public const long LargeLimit = 50_000_000;
    public const int LargestPerKind = 60;

    public StorageMap Scan(string root, ScanMeter meter, CancellationToken cancel = default)
    {
        var policy = new SafetyPolicy(places);
        policy.CheckSearchFolder(root);
        var real = Fs.Canonical(root) ?? root;
        var data = Fs.Canonical(places.AppData) ?? places.AppData;
        var stack = new List<FolderNode> { new(real) };
        var kinds = new Dictionary<FileKind, KindUsage>();
        var large = new List<(string Path, FileFacts Facts)>();
        var linked = new HashSet<ulong>();
        int? packageLevel = null, privateLevel = null;   // Tiefe des Pakets oder des versteckten Ordners, in dem wir gerade sind
        var pendingFiles = 0;
        long pendingBytes = 0;

        void Flush(string location) { meter.Add(pendingFiles, pendingBytes, location); pendingFiles = 0; pendingBytes = 0; }
        void Note(FileKind kind, long bytes)
        {
            if (!kinds.TryGetValue(kind, out var usage)) kinds[kind] = usage = new KindUsage(kind);
            usage.Bytes += bytes; usage.Files++;
        }
        // Kleine Unterordner gehen im Elternordner auf, damit die Karte übersichtlich bleibt.
        void Close(Entry entry)
        {
            if (entry.Level == 0) return;
            var node = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            node.Sort();
            if (packageLevel == stack.Count) { packageLevel = null; if (privateLevel is null) Note(FileKinds.Of(node.Path), node.Bytes); }
            if (privateLevel == stack.Count) privateLevel = null;
            var parent = stack[^1];
            parent.Bytes += node.Bytes; parent.Files += node.Files;
            if (packageLevel is null && (node.Bytes >= 1_000_000 || stack.Count == 1 && node.Bytes > 0)) parent.Children.Add(node);
        }

        var unreadable = Walker.Walk(real, entry =>
        {
            if (entry.IsDirectory)
            {
                if (entry.Level == 0) return Step.Proceed;
                // Fremde Papierkörbe und Systemordner auf anderen Laufwerken sind nicht lesbar und gehören niemandem.
                if (entry.Facts is { IsSystem: true, IsHidden: true } && entry.Level == 1 && Path.GetDirectoryName(real) is null) return Step.Skip;
                if (privateLevel is null && (entry.IsHidden || Fs.Same(entry.Path, data))) privateLevel = stack.Count;
                var node = new FolderNode(entry.Path);
                if (packageLevel is null && privateLevel is null && policy.IsPackage(entry.Path, entry.Children)) { packageLevel = stack.Count; node.IsPackage = true; }
                stack.Add(node);
                return Step.Proceed;
            }
            if (entry.Facts.Index != 0 && !linked.Add(entry.Facts.Index)) return Step.Proceed;
            var bytes = entry.Facts.Allocated;
            stack[^1].Bytes += bytes; stack[^1].Files++;
            pendingBytes += bytes;
            if (++pendingFiles >= 500) Flush(Path.GetDirectoryName(entry.Path)!);
            if (packageLevel is not null || privateLevel is not null || entry.IsHidden || bytes <= 0) return Step.Proceed;
            Note(FileKinds.Of(entry.Name), bytes);
            if (bytes >= 1_000_000) large.Add((entry.Path, entry.Facts));
            return Step.Proceed;
        }, Close, cancel);
        Flush(real);
        cancel.ThrowIfCancellationRequested();

        var map = new StorageMap(stack[0]) { Unreadable = unreadable };
        map.Root.Sort();
        foreach (var (path, facts) in large.OrderByDescending(file => file.Facts.Allocated))
        {
            var usage = kinds[FileKinds.Of(path)];
            var room = usage.Largest.Count < LargestPerKind;
            if (!room && facts.Allocated < LargeLimit) continue;
            var file = FoundFile.Of(path, facts);
            if (room) usage.Largest.Add(file);
            if (facts.Allocated >= LargeLimit) map.LargeFiles.Add(file);
        }
        map.Kinds = kinds.Values.OrderByDescending(usage => usage.Bytes).ToList();
        return map;
    }

    /// <summary>Die größten Dateien direkt in einem Ordner, für die Ordneransicht.</summary>
    public List<FoundFile> FilesIn(string folder, int limit = 30) => (Fs.List(folder) ?? [])
        .Where(entry => entry.Facts is { IsDirectory: false, IsLink: false, IsHidden: false, IsSystem: false, Allocated: > 0 } && !entry.Name.StartsWith('.'))
        .OrderByDescending(entry => entry.Facts.Allocated).Take(limit).Select(entry => FoundFile.Of(Path.Combine(folder, entry.Name), entry.Facts)).ToList();
}
