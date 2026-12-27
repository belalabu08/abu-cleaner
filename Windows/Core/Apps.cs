using System.Text.RegularExpressions;

namespace AbuCleaner.Core;

/// <summary>Ein installiertes Programm, so wie es Windows unter „Installierte Apps“ kennt.</summary>
public sealed record InstalledApp
{
    public required RegistryPlace Entry { get; init; }
    public required string Name { get; init; }
    public string Publisher { get; init; } = "";
    public string Version { get; init; } = "";
    /// <summary>Ordner des Programms, falls das Installationsprogramm ihn angegeben hat.</summary>
    public string? Folder { get; init; }
    /// <summary>Das Programm selbst, für Symbol und Erkennung.</summary>
    public string? Executable { get; init; }
    public required string Uninstall { get; init; }
    /// <summary>Größe laut Installationsprogramm.</summary>
    public long? DeclaredBytes { get; init; }
    public DateTime? LastUsed { get; init; }
    public string Id => Entry.ToString();
    /// <summary>Für alle Benutzer installiert: Windows fragt dann nach Administratorrechten.</summary>
    public bool NeedsAdmin => Entry.Hive == Hive.Machine;
}

public enum LeftoverCertainty { Exact, Likely }

public sealed record Leftover(string Path, string Area, long Bytes, LeftoverCertainty Certainty, bool MayHoldUserData, FileStamp Stamp)
{
    /// <summary><see cref="Area"/> ist eine Kennung, sie steht so auch im Verlauf. Gezeigt wird <see cref="Title"/>.</summary>
    public static readonly string[] Areas = ["Programmdaten", "Lokale Programmdaten", "Programmordner", "Startmenü"];
    public static Phrase Name(string area) => area switch
    {
        "Programmdaten" => P("App data", "Programmdaten"), "Lokale Programmdaten" => P("Local app data", "Lokale Programmdaten"), "Programmordner" => P("App folder", "Programmordner"), _ => P("Start menu", "Startmenü"),
    };
    public Phrase Title => Name(Area);
    public static Phrase Label(string app, string area) { var name = Name(area); return P($"{app}: {name.English}", $"{app}: {name.German}"); }
    public bool IsSafeDefault => Certainty == LeftoverCertainty.Exact && !MayHoldUserData;
    public Risk Risk => IsSafeDefault ? Risk.Medium : Risk.High;
}

public sealed partial class AppScanner(Places places, IRegistry registry)
{
    private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    public static readonly RegistryPlace[] Lists = [new(Hive.User, Uninstall), new(Hive.Machine, Uninstall), new(Hive.Machine, Uninstall, true)];

    /// <summary>Teile von Windows, gemeinsame Laufzeiten, Updates und Abu Cleaner selbst werden gar nicht aufgeführt.</summary>
    public List<InstalledApp> Installed()
    {
        var used = LastUsed();
        var apps = new List<InstalledApp>();
        foreach (var list in Lists)
            foreach (var id in registry.SubKeys(list))
                if (Describe(list.Sub(id), id, used) is { } app && !apps.Any(known => known.Name == app.Name && known.Uninstall == app.Uninstall)) apps.Add(app);
        return apps.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public bool IsInstalled(InstalledApp app) => registry.Values(app.Entry) is { } values && values.ContainsKey("DisplayName");

    private InstalledApp? Describe(RegistryPlace place, string id, Dictionary<string, DateTime> used)
    {
        if (registry.Values(place) is not { } values) return null;
        string Text(string name) => values.TryGetValue(name, out var data) ? Environment.ExpandEnvironmentVariables(data.Text ?? "").Trim() : "";
        long Number(string name) => values.TryGetValue(name, out var data) ? data.Number ?? 0 : 0;
        var name = Text("DisplayName");
        var command = Number("WindowsInstaller") == 1 && ProductCode().IsMatch(id) ? $"MsiExec.exe /X{id}" : Text("UninstallString");
        if (name.Length == 0 || command.Length == 0 || Number("SystemComponent") == 1 || Number("NoRemove") == 1 || Text("ParentKeyName").Length > 0 || Text("ReleaseType").Length > 0) return null;
        try { SafetyPolicy.CheckProgram(id, name); } catch (RefusalException) { return null; }

        var icon = Text("DisplayIcon").Trim('"');
        if (icon.LastIndexOf(',') is var comma and > 0) icon = icon[..comma].Trim('"');
        var executable = icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && CommandLines.IsAbsolute(icon) && Fs.Exists(icon) && !IsUninstaller(icon) ? icon : null;
        var folder = Text("InstallLocation").Trim('"').TrimEnd('\\', '/');
        if (folder.Length == 0 && executable is not null) folder = Path.GetDirectoryName(executable) ?? "";
        // Nur ein eigener Ordner unterhalb der Programmordner gehört sicher ganz dem Programm.
        var own = CommandLines.IsAbsolute(folder) && Fs.IsFolder(folder) && places.ProgramFolders.Any(root => Fs.Relative(folder, root) is not null);
        DateTime? last = null;
        if (own) foreach (var (path, date) in used) if (Fs.Relative(path, folder) is not null && !IsUninstaller(path) && (last is null || date > last)) last = date;
        if (last is null && executable is not null && used.TryGetValue(executable, out var direct)) last = direct;
        return new InstalledApp
        {
            Entry = place, Name = name, Publisher = Text("Publisher"), Version = Text("DisplayVersion"), Folder = own ? folder : null, Executable = executable,
            Uninstall = command, DeclaredBytes = Number("EstimatedSize") is > 0 and var size ? size * 1024 : null, LastUsed = last,
        };
    }

    private static bool IsUninstaller(string path) => Path.GetFileName(path) is var name
        && (name.StartsWith("unins", StringComparison.OrdinalIgnoreCase) || name.Contains("uninst", StringComparison.OrdinalIgnoreCase) || name.StartsWith("setup", StringComparison.OrdinalIgnoreCase) || name.StartsWith("msiexec", StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"^\{[0-9A-Fa-f-]{36}\}$")] private static partial Regex ProductCode();

    /// <summary>
    /// Wann ein Programm zuletzt über Explorer, Startmenü oder Taskleiste geöffnet wurde. Windows führt diese Liste selbst;
    /// fehlt ein Programm darin, bleibt das Datum leer.
    /// </summary>
    private Dictionary<string, DateTime> LastUsed()
    {
        var found = new Dictionary<string, DateTime>(Fs.PathComparer);
        var list = new RegistryPlace(Hive.User, @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count");
        foreach (var (name, data) in registry.Values(list) ?? new Dictionary<string, RegistryData>())
        {
            if (data.Bytes is not { Length: >= 68 } bytes) continue;
            var ticks = BitConverter.ToInt64(bytes, 60);
            if (ticks <= 0 || ticks > DateTime.MaxValue.ToFileTimeUtc()) continue;
            var path = new string(name.Select(Turn).ToArray());
            foreach (var (id, folder) in KnownFolders) if (path.StartsWith(id, StringComparison.OrdinalIgnoreCase)) path = folder + path[id.Length..];
            if (CommandLines.IsAbsolute(path)) found[path] = DateTime.FromFileTimeUtc(ticks).ToLocalTime();
        }
        return found;
    }
    private static char Turn(char letter) => letter switch
    {
        >= 'a' and <= 'z' => (char)((letter - 'a' + 13) % 26 + 'a'), >= 'A' and <= 'Z' => (char)((letter - 'A' + 13) % 26 + 'A'), _ => letter,
    };
    private static readonly (string, string)[] KnownFolders =
    [
        ("{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.GetEnvironmentVariable("ProgramW6432") ?? @"C:\Program Files"),
        ("{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)),
        ("{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.GetFolderPath(Environment.SpecialFolder.Windows)),
    ];

    // Zugehörige Dateien

    public List<Leftover> Leftovers(InstalledApp app, IReadOnlyList<InstalledApp> all, ScanMeter? meter = null, CancellationToken cancel = default)
    {
        var names = Names(app);
        // Eine zweite Installation desselben Programms braucht diese Daten noch.
        var others = all.Where(other => other.Entry != app.Entry).SelectMany(Names).ToHashSet(StringComparer.OrdinalIgnoreCase);
        names.ExceptWith(others);
        var makers = Makers(app);
        var policy = new SafetyPolicy(places);
        var found = new List<Leftover>();
        void Take(string path, string area, LeftoverCertainty certainty, bool holdsData)
        {
            cancel.ThrowIfCancellationRequested();
            if (found.Any(known => Fs.Same(known.Path, path) || Fs.Relative(path, known.Path) is not null)) return;
            if (FileStamp.Of(path) is not { } stamp || !policy.Allows(path, RemovalScope.Leftover)) return;
            found.Add(new Leftover(path, area, Walker.Size(path, meter, cancel).Bytes, certainty, holdsData, stamp));
        }

        foreach (var (folder, area) in new[] { (places.Roaming, "Programmdaten"), (places.Local, "Lokale Programmdaten"), (places.LocalLow, "Lokale Programmdaten") })
            foreach (var (name, facts) in Fs.List(folder) ?? [])
            {
                if (!facts.IsDirectory || facts.IsLink) continue;
                var path = Path.Combine(folder, name);
                if (names.Contains(name) && !CacheRules.Shared.Contains(name)) Take(path, area, LeftoverCertainty.Likely, true);
                else if (makers.Contains(name))
                    foreach (var (inner, inside) in Fs.List(path) ?? [])
                        if (inside is { IsDirectory: true, IsLink: false } && names.Contains(inner)) Take(Path.Combine(path, inner), area, LeftoverCertainty.Likely, true);
            }
        // Der Ordner des Programms selbst, falls die Deinstallation ihn stehen lässt.
        if (app.Folder is { } own && Fs.Relative(own, Path.Combine(places.Local, "Programs")) is { } inPrograms && Fs.Parts(inPrograms).Length == 1)
            Take(own, "Programmordner", LeftoverCertainty.Likely, true);
        foreach (var link in Shortcuts(places.StartMenu))
            if (ShortcutTarget.Read(link) is { } target && app.Folder is { } home && Fs.Relative(target, home) is not null) Take(link, "Startmenü", LeftoverCertainty.Exact, false);
        return found.OrderByDescending(item => item.Bytes).ToList();
    }

    private static IEnumerable<string> Shortcuts(string menu)
    {
        foreach (var (name, facts) in Fs.List(menu) ?? [])
        {
            if (facts.IsLink) continue;
            var path = Path.Combine(menu, name);
            if (!facts.IsDirectory) { if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) yield return path; }
            else if (!name.Equals("Startup", StringComparison.OrdinalIgnoreCase))
                foreach (var (inner, inside) in Fs.List(path) ?? [])
                    if (!inside.IsDirectory && inner.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) yield return Path.Combine(path, inner);
        }
    }

    /// <summary>
    /// Windows kennt keine Kennung, die Programm und Daten verbindet. Zugeordnet wird deshalb nur bei genau gleichem Namen,
    /// und das Ergebnis gilt immer als „nur am Namen erkannt“.
    /// </summary>
    public static HashSet<string> Names(InstalledApp app)
    {
        var plain = Plain(app.Name);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { app.Name, plain };
        // „Hersteller Programm“ heißt im Datenordner oft nur „Programm“.
        foreach (var maker in Makers(app)) if (plain.StartsWith(maker + " ", StringComparison.OrdinalIgnoreCase)) names.Add(plain[(maker.Length + 1)..]);
        if (app.Folder is { } folder) names.Add(Path.GetFileName(folder));
        if (app.Executable is { } program) names.Add(Path.GetFileNameWithoutExtension(program));
        names.RemoveWhere(name => name.Trim().Length < 3 || Common.Contains(name));
        return names;
    }
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
        { "app", "application", "bin", "launcher", "client", "main", "start", "update", "updater", "setup", "install", "uninstall", "data", "cache", "common", "current", "x64", "win64", "desktop", "tools" };

    private static HashSet<string> Makers(InstalledApp app)
    {
        var plain = MakerSuffix().Replace(app.Publisher, "").Trim().TrimEnd(',', '.').Trim();
        var makers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { app.Publisher, plain };
        if (plain.Split(' ') is [{ Length: >= 3 } first, ..]) makers.Add(first);
        makers.RemoveWhere(name => name.Length < 3);
        return makers;
    }
    [GeneratedRegex(@"[,\s]+(inc|llc|ltd|limited|gmbh|ag|corp|corporation|co|s\.?r\.?o|b\.?v|software foundation|technologies)\.?\b.*$", RegexOptions.IgnoreCase)] private static partial Regex MakerSuffix();

    /// <summary>„Programm 3.2.1 (x64 de)“ wird zu „Programm“.</summary>
    public static string Plain(string name)
    {
        name = Bracket().Replace(name, "");
        name = Bits().Replace(name, " ");
        name = Number().Replace(name, "");
        return name.Trim().TrimEnd('-', ',').Trim();
    }
    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")] private static partial Regex Bracket();
    [GeneratedRegex(@"\b(x64|x86|64-bit|32-bit|64bit|32bit|arm64)\b", RegexOptions.IgnoreCase)] private static partial Regex Bits();
    [GeneratedRegex(@"[\s-]+(version\s+)?v?\d+(\.\d+)+.*$|\s+version\s+v?\d+.*$", RegexOptions.IgnoreCase)] private static partial Regex Number();
}
