namespace AbuCleaner.Core;

public enum CleanupKind { Caches, Logs, Temporary, Partials, Installers, Developer }

/// <summary>
/// Ein Ordner, den Programme selbst neu anlegen. Windows hat dafür keinen gemeinsamen Platz wie macOS,
/// deshalb steht hier jeder erlaubte Ort einzeln. „*“ steht für genau einen Ordnernamen.
/// </summary>
/// <param name="Base">L = AppData\Local, R = AppData\Roaming, H = Benutzerordner</param>
/// <param name="Id">Zugehörige Erklärung</param>
/// <param name="Processes">Laufen diese Programme, bleibt der Ordner liegen</param>
public sealed record CacheRule(char Base, string Pattern, string Id, Phrase Title, CleanupKind Kind, string[] Processes, bool IsQuick = false)
{
    public string Folder(Places places) => Base switch { 'L' => places.Local, 'R' => places.Roaming, _ => places.Home };

    public bool Matches(string relative)
    {
        string[] wanted = Pattern.Split('\\'), given = Fs.Parts(relative);
        if (wanted.Length != given.Length) return false;
        for (var i = 0; i < wanted.Length; i++)
            if (wanted[i] != "*" && !wanted[i].Equals(given[i], StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>Alle vorhandenen Ordner, auf die das Muster passt.</summary>
    public IEnumerable<string> Find(Places places)
    {
        IEnumerable<string> found = [Folder(places)];
        foreach (var part in Pattern.Split('\\'))
            found = part == "*"
                ? found.SelectMany(folder => (Fs.List(folder) ?? []).Where(entry => entry.Facts is { IsDirectory: true, IsLink: false }).Select(entry => Path.Combine(folder, entry.Name)))
                : found.Select(folder => Path.Combine(folder, part));
        return found.Where(Fs.IsFolder);
    }
}

public static class CacheRules
{
    private static readonly string[] Pieces = ["Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache"];

    private static IEnumerable<CacheRule> Browser(string folder, string id, string title, string process) =>
        Pieces.Select(piece => new CacheRule('L', $@"{folder}\*\{piece}", id, title, CleanupKind.Caches, [process], true))
            .Concat(new[] { "ShaderCache", "GrShaderCache", "GraphiteDawnCache" }.Select(piece => new CacheRule('L', $@"{folder}\{piece}", id, title, CleanupKind.Caches, [process], true)));

    public static readonly IReadOnlyList<CacheRule> All =
    [
        .. Browser(@"Google\Chrome\User Data", "browser", "Google Chrome", "chrome"),
        .. Browser(@"Microsoft\Edge\User Data", "browser", "Microsoft Edge", "msedge"),
        .. Browser(@"BraveSoftware\Brave-Browser\User Data", "browser", "Brave", "brave"),
        .. Browser(@"Vivaldi\User Data", "browser", "Vivaldi", "vivaldi"),
        .. Browser(@"Opera Software\Opera Stable", "browser", "Opera", "opera"),
        new('L', @"Opera Software\Opera Stable\Cache", "browser", "Opera", CleanupKind.Caches, ["opera"], true),
        new('L', @"Mozilla\Firefox\Profiles\*\cache2", "browser", "Firefox", CleanupKind.Caches, ["firefox"], true),
        new('L', @"Mozilla\Firefox\Profiles\*\startupCache", "browser", "Firefox", CleanupKind.Caches, ["firefox"], true),
        new('L', @"Mozilla\Firefox\Profiles\*\jumpListCache", "browser", "Firefox", CleanupKind.Caches, ["firefox"], true),
        new('L', @"Thunderbird\Profiles\*\cache2", "program", "Thunderbird", CleanupKind.Caches, ["thunderbird"]),
        new('L', @"NVIDIA\DXCache", "grafik", "NVIDIA", CleanupKind.Caches, []),
        new('L', @"NVIDIA\GLCache", "grafik", "NVIDIA", CleanupKind.Caches, []),
        new('L', @"AMD\DxCache", "grafik", "AMD", CleanupKind.Caches, []),
        new('L', @"AMD\DxcCache", "grafik", "AMD", CleanupKind.Caches, []),
        new('L', @"AMD\GLCache", "grafik", "AMD", CleanupKind.Caches, []),
        new('L', @"Steam\htmlcache", "program", "Steam", CleanupKind.Caches, ["steam", "steamwebhelper"]),
        new('L', @"JetBrains\*\caches", "jetbrains", "JetBrains", CleanupKind.Caches, JetBrains),
        new('L', @"JetBrains\*\index", "jetbrains", "JetBrains", CleanupKind.Caches, JetBrains),
        new('L', @"JetBrains\*\log", "log", "JetBrains", CleanupKind.Logs, JetBrains),
        new('L', @"ms-playwright", "ms-playwright", P("Playwright browsers", "Playwright-Browser"), CleanupKind.Caches, []),

        new('L', @"npm-cache\_cacache", "npm", "npm", CleanupKind.Developer, []),
        new('L', @"Yarn\Cache", "yarn", "Yarn", CleanupKind.Developer, []),
        new('L', @"pnpm-cache", "pnpm", "pnpm", CleanupKind.Developer, []),
        new('L', @"node-gyp\Cache", "node-gyp", "node-gyp", CleanupKind.Developer, []),
        new('L', @"electron\Cache", "electron", "Electron", CleanupKind.Developer, []),
        new('L', @"electron-builder\Cache", "electron-builder", "Electron Builder", CleanupKind.Developer, []),
        new('L', @"Microsoft\TypeScript", "typescript", "TypeScript", CleanupKind.Developer, ["code", "devenv"]),
        new('L', @"pip\Cache", "pip", "pip", CleanupKind.Developer, []),
        new('L', @"uv\cache", "uv", "uv", CleanupKind.Developer, []),
        new('L', @"deno", "deno", "Deno", CleanupKind.Developer, ["deno"]),
        new('L', @"go-build", "go-build", "Go", CleanupKind.Developer, []),
        new('L', @"NuGet\v3-cache", "nuget", "NuGet", CleanupKind.Developer, ["devenv"]),
        new('H', @".nuget\packages", "nuget-pakete", P("NuGet packages", "NuGet-Pakete"), CleanupKind.Developer, ["devenv"]),
        new('H', @".gradle\caches", "gradle", "Gradle", CleanupKind.Developer, ["studio64", "idea64"]),
        new('H', @".cargo\registry\cache", "cargo", "Cargo", CleanupKind.Developer, []),
        new('H', @".cache\pre-commit", "pre-commit", "pre-commit", CleanupKind.Developer, []),
    ];

    private static string[] JetBrains => ["idea64", "pycharm64", "webstorm64", "phpstorm64", "clion64", "rider64", "goland64", "rubymine64", "datagrip64", "rustrover64"];

    /// <summary>Ordner in AppData, die Windows oder mehreren Programmen gehören. Darin wird nichts nach Muster gesucht.</summary>
    public static readonly HashSet<string> Shared = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Windows", "Packages", "Temp", "Programs", "Abu Cleaner", "Google", "Mozilla", "Adobe", "Apple", "Apple Computer", "BraveSoftware", "Opera Software",
        "JetBrains", "NVIDIA", "NVIDIA Corporation", "AMD", "Intel", "ConnectedDevicesPlatform", "Comms", "Publishers", "VirtualStore", "Package Cache", "PlaceholderTileLogoFolder", "PeerDistRepub",
        "History", "Temporary Internet Files", "Application Data", "Microsoft_Corporation", "D3DSCache", "CrashDumps",
    };

    /// <summary>Unterordner, die Programme mit eingebautem Chromium (etwa Discord oder Slack) selbst neu anlegen.</summary>
    public static readonly HashSet<string> ChromiumPieces = new(Pieces, StringComparer.OrdinalIgnoreCase) { "CachedData" };
    public static readonly HashSet<string> LogFolders = new(StringComparer.OrdinalIgnoreCase) { "log", "logs" };

    public static CacheRule? For(string path, Places places) =>
        All.FirstOrDefault(rule => Fs.Relative(path, rule.Folder(places)) is { } relative && rule.Matches(relative));

    /// <summary>„Local State“ legt nur Chromium an. Ohne diese Datei wird ein Ordner namens „Cache“ nicht angefasst.</summary>
    public static bool IsChromiumFolder(string folder) => Fs.Stat(Path.Combine(folder, "Local State")) is { IsDirectory: false, IsLink: false };
}
