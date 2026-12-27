using System.Diagnostics;

namespace AbuCleaner.Core;

public enum StartupScope { User, Everyone, System }

/// <summary>Etwas, das beim Anmelden oder Einschalten startet, in verständlichen Worten beschrieben.</summary>
public sealed record StartupItem
{
    /// <summary>Datei im Autostart-Ordner. Sonst gilt <see cref="Place"/>.</summary>
    public string? File { get; init; }
    public RegistryPlace? Place { get; init; }
    public required string Label { get; init; }
    public RegistryData? Data { get; init; }
    public string? Program { get; init; }
    public required string Owner { get; init; }
    public required Phrase Purpose { get; init; }
    public required Phrase Timing { get; init; }
    public required StartupScope Scope { get; init; }
    public bool ProgramMissing { get; init; }
    public bool IsPaused { get; init; }
    public string Id => File ?? $"{Place}\\{Label}";
    /// <summary>Was für alle Benutzer gilt, braucht Administratorrechte und bleibt deshalb unangetastet.</summary>
    public bool CanPause => Scope == StartupScope.User && !ProgramMissing;
    public bool CanRemove => Scope == StartupScope.User && ProgramMissing;
}

public sealed class StartupScanner(Places places, IRegistry registry)
{
    public const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";
    private const string Services = @"System\CurrentControlSet\Services";

    public List<StartupItem> Scan(IReadOnlyList<InstalledApp>? apps = null)
    {
        apps ??= [];
        var items = new List<StartupItem>();
        foreach (var (place, scope, approved) in new[]
        {
            (new RegistryPlace(Hive.User, Run), StartupScope.User, new RegistryPlace(Hive.User, Approved + @"\Run")),
            (new RegistryPlace(Hive.Machine, Run), StartupScope.Everyone, new RegistryPlace(Hive.Machine, Approved + @"\Run")),
            (new RegistryPlace(Hive.Machine, Run, true), StartupScope.Everyone, new RegistryPlace(Hive.Machine, Approved + @"\Run32")),
        })
        {
            var paused = registry.Values(approved);
            foreach (var (name, data) in registry.Values(place) ?? new Dictionary<string, RegistryData>())
                if (name.Length > 0 && data.Text is { Length: > 0 } line)
                    Add(items, name, CommandLines.Parse(line)?.Program, scope, apps, paused, null, place, data);
        }
        var folders = new List<(string, StartupScope, Hive)> { (places.Startup, StartupScope.User, Hive.User) };
        if (!places.IsDemo && Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) is { Length: > 0 } common) folders.Add((common, StartupScope.Everyone, Hive.Machine));
        foreach (var (folder, scope, hive) in folders)
        {
            var paused = registry.Values(new RegistryPlace(hive, Approved + @"\StartupFolder"));
            foreach (var path in Fs.Children(folder))
            {
                if (SafetyPolicy.Extension(path).ToLowerInvariant() is not ("lnk" or "exe" or "bat" or "cmd" or "vbs" or "url") || Fs.Stat(path) is not { IsDirectory: false, IsLink: false }) continue;
                var target = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget.Read(path) : path;
                Add(items, Path.GetFileName(path), target, scope, apps, paused, path, null, null);
            }
        }
        foreach (var name in registry.SubKeys(new RegistryPlace(Hive.Machine, Services)))
        {
            var values = registry.Values(new RegistryPlace(Hive.Machine, $@"{Services}\{name}"));
            // Nur eigenständige Dienste (0x10, 0x20), die von selbst starten (2).
            if (values is null || values.GetValueOrDefault("Start")?.Number != 2 || ((values.GetValueOrDefault("Type")?.Number ?? 0) & 0x30) == 0) continue;
            var program = CommandLines.Parse(values.GetValueOrDefault("ImagePath")?.Text)?.Program;
            if (program is null || !CommandLines.IsAbsolute(program) || IsWindows(program)) continue;
            var title = values.GetValueOrDefault("DisplayName")?.Text is { Length: > 0 } display && display[0] != '@' ? display : name;
            Add(items, title, program, StartupScope.System, apps, null, null, new RegistryPlace(Hive.Machine, $@"{Services}\{name}"), null);
        }
        return items.OrderBy(item => item.ProgramMissing ? 0 : 1).ThenBy(item => item.Owner, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Label, StringComparer.Ordinal).ToList();
    }

    private static void Add(List<StartupItem> items, string label, string? program, StartupScope scope, IReadOnlyList<InstalledApp> apps,
        IReadOnlyDictionary<string, RegistryData>? paused, string? file, RegistryPlace? place, RegistryData? data)
    {
        if (program is not null && IsWindows(program)) return;
        items.Add(new StartupItem
        {
            File = file, Place = place, Label = label, Data = data, Program = program, Scope = scope, Owner = OwnerOf(label, program, apps), Purpose = PurposeOf(label, program),
            Timing = scope == StartupScope.System ? P("Starts with the PC.", "Startet mit dem PC.") : P("Starts when you log in.", "Startet, wenn du dich anmeldest."),
            ProgramMissing = CommandLines.IsMissing(program), IsPaused = IsOff(paused?.GetValueOrDefault(label)),
        });
    }

    /// <summary>Was in „Windows“ liegt, gehört zum System. Ausnahme sind Programme, die nur dorthin installiert wurden; sie bleiben sicherheitshalber ungenannt.</summary>
    private static bool IsWindows(string program)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return windows.Length > 0 && Fs.Relative(program, windows) is not null || program.Contains(@"\Microsoft\Windows Defender", StringComparison.OrdinalIgnoreCase)
            || program.Contains(@"\Windows Defender\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Der Schalter, den auch der Task-Manager benutzt: gerade Zahl an, ungerade Zahl aus.</summary>
    public static bool IsOff(RegistryData? data) => data?.Bytes is { Length: > 0 } bytes && bytes[0] % 2 == 1;

    public void Pause(StartupItem item, bool pause)
    {
        if (!item.CanPause) throw new RefusalException(Refusal.SystemItem);
        var bytes = new byte[12];
        bytes[0] = (byte)(pause ? 3 : 2);
        if (pause) BitConverter.TryWriteBytes(bytes.AsSpan(4), DateTime.UtcNow.ToFileTimeUtc());
        registry.Set(new RegistryPlace(Hive.User, Approved + (item.File is null ? @"\Run" : @"\StartupFolder")), item.Label, new RegistryData(Bytes: bytes));
    }

    public static string OwnerOf(string label, string? program, IReadOnlyList<InstalledApp> apps)
    {
        if (program is not null && apps.FirstOrDefault(app => app.Folder is { } folder && Fs.Relative(program, folder) is not null) is { } app) return app.Name;
        if (program is not null && OperatingSystem.IsWindows() && Fs.Exists(program))
            try { if (FileVersionInfo.GetVersionInfo(program).ProductName?.Trim() is { Length: > 2 } product) return product; } catch (IOException) { }
        var name = Path.GetExtension(label).Length is > 0 and < 5 ? Path.GetFileNameWithoutExtension(label) : label;
        return name.Length == 0 ? label : char.ToUpper(name[0]) + name[1..];
    }

    public static Phrase PurposeOf(string label, string? program)
    {
        var text = (label + " " + (program ?? "").Split('\\', '/')[^1]).ToLowerInvariant();
        bool Mentions(params string[] words) => words.Any(text.Contains);
        if (Mentions("update", "upgrade")) return P("Probably for updates.", "Vermutlich für Updates.");
        if (Mentions("sync", "cloud", "drive", "backup")) return P("Probably for syncing or backup.", "Vermutlich für Abgleich oder Sicherung.");
        if (Mentions("vpn", "network", "proxy")) return P("Probably for networking.", "Vermutlich fürs Netzwerk.");
        if (Mentions("print", "scan", "driver", "audio", "graphic")) return P("Probably for a device.", "Vermutlich für ein Gerät.");
        if (Mentions("helper", "agent", "launcher", "service", "tray")) return P("Helps in the background.", "Hilft im Hintergrund.");
        return P("Purpose unclear.", "Zweck unklar.");
    }
}
