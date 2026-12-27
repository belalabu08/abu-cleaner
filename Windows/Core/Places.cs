using System.Runtime.InteropServices;

namespace AbuCleaner.Core;

/// <summary>
/// Alle Orte, mit denen die App arbeitet. Im Demo-Modus zeigen sie auf einen künstlichen Ordner,
/// sodass echte Dateien nie berührt werden.
/// </summary>
public sealed partial record Places
{
    public required string Home { get; init; }
    public required string Local { get; init; }
    public required string Roaming { get; init; }
    public required string LocalLow { get; init; }
    /// <summary>Ordner für temporäre Dateien dieses Benutzers.</summary>
    public required string Temporary { get; init; }
    public required string Downloads { get; init; }
    public required string Desktop { get; init; }
    public required string Documents { get; init; }
    public required string Pictures { get; init; }
    public required string Music { get; init; }
    public required string Videos { get; init; }
    public required IReadOnlyList<string> ProgramFolders { get; init; }
    /// <summary>Künstlicher Papierkorb der Demo. Sonst <c>null</c>: dann gelten die Papierkörbe von Windows.</summary>
    public string? DemoBin { get; init; }
    public bool IsDemo => DemoBin is not null;

    public string AppData => Path.GetDirectoryName(Local)!;
    public string StartMenu => Path.Combine(Roaming, "Microsoft", "Windows", "Start Menu", "Programs");
    public string Startup => Path.Combine(StartMenu, "Startup");
    /// <summary>Verlauf und Einstellungen von Abu Cleaner.</summary>
    public string Support => Path.Combine(Local, "Abu Cleaner");
    public string PublicFolder => IsDemo ? Path.Combine(Path.GetDirectoryName(Home)!, "Public") : Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public";

    public static Places Real()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string Known(string id, string fallback) => KnownFolder(new Guid(id)) ?? Path.Combine(home, fallback);
        return new Places
        {
            Home = home, Local = local, Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            LocalLow = Known("A520A1A4-1780-4FF6-BD18-167343C5AF16", @"AppData\LocalLow"),
            Temporary = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar),
            // Diese Ordner können auf einem anderen Laufwerk oder in OneDrive liegen.
            Downloads = Known("374DE290-123F-4565-9164-39C4925E467B", "Downloads"),
            Desktop = Known("B4BFCC3A-DB2C-424C-B029-7FE99A87C641", "Desktop"),
            Documents = Known("FDD39AD0-238F-46AF-ADB4-6C85480369C7", "Documents"),
            Pictures = Known("33E28130-4E1E-4676-835A-98395C3BC3BB", "Pictures"),
            Music = Known("4BD8D571-6D19-48D3-BE97-422220080E43", "Music"),
            Videos = Known("18989B1D-99B5-455B-841C-AB7C74E4DDFC", "Videos"),
            ProgramFolders = new[]
            {
                Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Path.Combine(local, "Programs"),
            }.Where(folder => !string.IsNullOrEmpty(folder)).Select(folder => folder!).Distinct(Fs.PathComparer).ToList(),
        };
    }

    public static Places Demo(string root)
    {
        root = Fs.Canonical(root) ?? Path.GetFullPath(root);
        string home = Path.Combine(root, "Home"), data = Path.Combine(home, "AppData"), local = Path.Combine(data, "Local");
        return new Places
        {
            Home = home, Local = local, Roaming = Path.Combine(data, "Roaming"), LocalLow = Path.Combine(data, "LocalLow"),
            Temporary = Path.Combine(local, "Temp"), Downloads = Path.Combine(home, "Downloads"), Desktop = Path.Combine(home, "Desktop"),
            Documents = Path.Combine(home, "Documents"), Pictures = Path.Combine(home, "Pictures"), Music = Path.Combine(home, "Music"),
            Videos = Path.Combine(home, "Videos"), ProgramFolders = [Path.Combine(root, "Program Files"), Path.Combine(local, "Programs")],
            DemoBin = Path.Combine(root, "Recycle Bin"),
        };
    }

    /// <summary><c>--demo &lt;Ordner&gt;</c> startet mit künstlichen Daten.</summary>
    public static Places FromArguments(string[] arguments) => Argument(arguments, "--demo") is { } root ? Demo(root) : Real();

    public static string? Argument(string[] arguments, string name)
    {
        var index = Array.IndexOf(arguments, name);
        return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
    }

    /// <summary>Pfad ohne den immer gleichen Anfang, mit den Ordnernamen aus dem Explorer.</summary>
    public string Short(string path)
    {
        if (Fs.Same(path, Home)) return L("Home folder", "Benutzerordner");
        foreach (var (folder, name) in Named()) if (Fs.Same(path, folder)) return name;
        foreach (var (folder, name) in Named()) if (Fs.Relative(path, folder) is { } inside) return Path.Combine(name, inside);
        return Fs.Relative(path, Home) ?? path;
    }

    public string Name(string path) => Named().FirstOrDefault(known => Fs.Same(path, known.Folder)).Name
        ?? (Fs.Same(path, Home) ? L("Home folder", "Benutzerordner") : Path.GetFileName(path) is { Length: > 0 } name ? Friendly.GetValueOrDefault(name)?.Text ?? name : path);

    private IEnumerable<(string Folder, string Name)> Named() =>
        [(Documents, L("Documents", "Dokumente")), (Desktop, "Desktop"), (Pictures, L("Pictures", "Bilder")), (Videos, "Videos"), (Music, L("Music", "Musik")), (Downloads, "Downloads"), (AppData, "AppData")];

    /// <summary>Weitere Ordner so, wie der Explorer sie nennt.</summary>
    private static readonly Dictionary<string, Phrase> Friendly = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Saved Games"] = P("Saved Games", "Gespeicherte Spiele"), ["Contacts"] = P("Contacts", "Kontakte"), ["Favorites"] = P("Favorites", "Favoriten"), ["Searches"] = P("Searches", "Suchvorgänge"),
        ["3D Objects"] = P("3D Objects", "3D-Objekte"), ["Public"] = P("Public", "Öffentlich"), ["$Recycle.Bin"] = P("Recycle Bin", "Papierkorb"),
    };

    private static string? KnownFolder(Guid id)
    {
        if (!OperatingSystem.IsWindows() || SHGetKnownFolderPath(id, 0x4000, 0, out var pointer) != 0) return null;
        try { return Marshal.PtrToStringUni(pointer) is { Length: > 0 } path ? path : null; } finally { Marshal.FreeCoTaskMem(pointer); }
    }
    [LibraryImport("shell32.dll")] private static partial int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
}
