namespace AbuCleaner.Core;

/// <summary>Was das Dateisystem über ein Objekt sagt, ohne es zu öffnen oder aus der Cloud zu laden.</summary>
public readonly record struct FileFacts(
    ulong Volume, ulong Index, bool IsDirectory,
    // Symbolischer Link oder Abzweigung (Junction). Ihnen wird nie gefolgt.
    bool IsLink,
    // Der Inhalt liegt nur in der Cloud. Lesen würde ihn herunterladen.
    bool IsCloudOnly,
    bool IsHidden, bool IsSystem, long Size, long Allocated,
    // Letzte Änderung in 100-Nanosekunden-Schritten wie bei Windows (FILETIME).
    long Modified)
{
    public DateTime ModifiedTime => DateTime.FromFileTimeUtc(Math.Max(0, Modified)).ToLocalTime();
}

/// <summary>Die wenigen Dateisystem-Fragen, bei denen es auf Windows ankommt.</summary>
public interface IFileSystem
{
    FileFacts? Stat(string path);
    /// <summary>Einträge eines Ordners. <c>null</c>, wenn er sich nicht lesen lässt.</summary>
    List<(string Name, FileFacts Facts)>? List(string folder);
    /// <summary>Tatsächlicher Ort ohne Links und Kurznamen. <c>null</c>, wenn es ihn nicht gibt.</summary>
    string? Canonical(string path);
}

public static class Fs
{
    public static readonly IFileSystem Current = Create();
    private static IFileSystem Create()
    {
#if PREVIEW
        if (!OperatingSystem.IsWindows()) return new PreviewFileSystem();
#endif
        return new WindowsFileSystem();
    }

    public static FileFacts? Stat(string path) => Current.Stat(path);
    public static List<(string Name, FileFacts Facts)>? List(string folder) => Current.List(folder);
    public static string? Canonical(string path) => Current.Canonical(path);
    /// <summary>Letzter Teil des Pfads, bei einem ganzen Laufwerk das Laufwerk selbst.</summary>
    public static string NameOf(string path) => Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : path;
    public static bool Exists(string path) => Stat(path) is not null;
    public static bool IsFolder(string path) => Stat(path) is { IsDirectory: true, IsLink: false };

    /// <summary>Teil unterhalb von <paramref name="folder"/>, sonst <c>null</c>. Groß- und Kleinschreibung zählt unter Windows nicht.</summary>
    public static string? Relative(string path, string folder)
    {
        folder = folder.TrimEnd(Path.DirectorySeparatorChar);
        return path.Length > folder.Length + 1 && path[folder.Length] == Path.DirectorySeparatorChar
            && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ? path[(folder.Length + 1)..] : null;
    }

    public static bool Same(string? a, string? b) => a is not null && b is not null
        && string.Equals(a.TrimEnd(Path.DirectorySeparatorChar), b.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    public static string[] Parts(string relative) => relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Vergleich für Pfade: unter Windows ohne Groß- und Kleinschreibung.</summary>
    public static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static List<string> Children(string folder) =>
        (List(folder) ?? []).Select(entry => entry.Name).Order(StringComparer.OrdinalIgnoreCase).Select(name => Path.Combine(folder, name)).ToList();
}
