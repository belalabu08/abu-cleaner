namespace AbuCleaner.Core;

/// <summary>Wofür etwas entfernt werden soll. Jeder Zweck hat eigene, enge Grenzen.</summary>
public enum RemovalScope
{
    Cleanup,        // Zwischenspeicher, Protokolle, Installationsdateien
    PersonalFile,   // Von der Person einzeln ausgewählte Datei
    App,            // Ein Programm, entfernt über sein eigenes Deinstallationsprogramm
    Leftover,       // Zugehörige Datei eines Programms
    Startup,        // Autostart-Eintrag ohne Programm
}

public enum Refusal
{
    Missing, Changed, Symlink, OutsideAllowedArea, ProtectedLocation, InsidePackage, SystemItem, OwnApp, TwinMissing, CompanionMissing,
}

public sealed class RefusalException(Refusal reason) : Exception(Text(reason).German), IExplained
{
    public Refusal Refusal => reason;
    public Phrase Reason => Text(reason);
    public override string Message => Reason.Text;
    private static Phrase Text(Refusal reason) => reason switch
    {
        Refusal.Missing => P("No longer exists.", "Ist nicht mehr vorhanden."),
        Refusal.Changed => P("Has changed since the scan, so it wasn’t touched. Please scan again.", "Wurde seit der Suche verändert und deshalb nicht angefasst. Bitte neu suchen."),
        Refusal.Symlink => P("Is only a link to another place, so it stays.", "Ist nur ein Verweis auf einen anderen Ort und bleibt deshalb liegen."),
        Refusal.OutsideAllowedArea => P("Is outside the areas Abu Cleaner is allowed to clean up.", "Liegt außerhalb der Bereiche, in denen Abu Cleaner aufräumen darf."),
        Refusal.ProtectedLocation => P("Belongs to a protected folder.", "Gehört zu einem geschützten Ordner."),
        Refusal.InsidePackage => P("Is part of an app or media library and would be missing there.", "Ist Teil eines Programms oder einer Mediathek und würde dort fehlen."),
        Refusal.SystemItem => P("Belongs to Windows or is needed by several apps.", "Gehört zu Windows oder wird von mehreren Programmen gebraucht."),
        Refusal.OwnApp => P("Abu Cleaner can’t remove itself.", "Abu Cleaner kann sich nicht selbst entfernen."),
        Refusal.TwinMissing => P("The copy that should stay is no longer identical. To be safe, nothing was removed.", "Die Kopie, die bleiben soll, ist nicht mehr identisch. Zur Sicherheit wurde nichts entfernt."),
        _ => P("The photo that should stay is gone. To be safe, nothing was removed.", "Das Foto, das bleiben soll, ist nicht mehr da. Zur Sicherheit wurde nichts entfernt."),
    };
}

/// <summary>
/// Einzige Stelle, die entscheidet, ob etwas entfernt werden darf.
/// Grundsatz: Nur was ausdrücklich erlaubt ist, darf in den Papierkorb.
/// </summary>
public sealed class SafetyPolicy(Places places)
{
    public static readonly HashSet<string> InstallerExtensions = new(StringComparer.OrdinalIgnoreCase) { "exe", "msi", "msix", "msixbundle", "appx", "appxbundle", "iso" };
    public static readonly HashSet<string> PartialExtensions = new(StringComparer.OrdinalIgnoreCase) { "crdownload", "part", "partial", "opdownload" };

    /// <summary>Ordner, deren direkte Einträge Absturzberichte sind.</summary>
    public static readonly string[] ReportFolders = ["CrashDumps", Path.Combine("Microsoft", "Windows", "WER", "ReportArchive"), Path.Combine("Microsoft", "Windows", "WER", "ReportQueue")];

    public static string Extension(string path) => Path.GetExtension(path).TrimStart('.');
    private static RefusalException No(Refusal reason) => new(reason);

    public bool Allows(string path, RemovalScope scope) { try { Check(path, scope); return true; } catch (RefusalException) { return false; } }

    public void Check(string path, RemovalScope scope)
    {
        if (!Path.IsPathFullyQualified(path)) throw No(Refusal.OutsideAllowedArea);
        path = Path.GetFullPath(path);
        if (Fs.Stat(path) is not { } facts) throw No(Refusal.Missing);
        if (facts.IsLink) throw No(Refusal.Symlink);
        // Alle Regeln gelten für den tatsächlichen Ort, nicht für den angezeigten.
        var real = Fs.Canonical(path) ?? throw No(Refusal.Missing);
        var inside = places with
        {
            Home = Real(places.Home), Local = Real(places.Local), Roaming = Real(places.Roaming), LocalLow = Real(places.LocalLow),
            Temporary = Real(places.Temporary), Downloads = Real(places.Downloads),
        };
        switch (scope)
        {
            case RemovalScope.Cleanup: CheckCleanup(real, inside, facts.IsDirectory); break;
            case RemovalScope.PersonalFile: CheckPersonal(real, inside, facts); break;
            case RemovalScope.Leftover: CheckLeftover(real, inside, facts.IsDirectory); break;
            // Eine Verknüpfung im Autostart-Ordner, deren Programm fehlt.
            case RemovalScope.Startup:
                if (facts.IsDirectory || !Fs.Same(Path.GetDirectoryName(real), Real(places.Startup)) || !IsShortcut(real)) throw No(Refusal.OutsideAllowedArea);
                break;
            // Programme entfernt nur ihr eigenes Deinstallationsprogramm, nie ein Verschieben des Ordners.
            default: throw No(Refusal.OutsideAllowedArea);
        }
    }

    private static string Real(string folder) => Fs.Canonical(folder) ?? folder;
    private static bool IsShortcut(string path) => Extension(path).ToLowerInvariant() is "lnk" or "url";

    // Regeln je Zweck

    private static void CheckCleanup(string path, Places places, bool isDirectory)
    {
        if (Fs.Relative(path, places.Temporary) is { } name)
        {
            if (Fs.Parts(name).Length != 1) throw No(Refusal.OutsideAllowedArea);
            return;
        }
        if (Fs.Same(Path.GetDirectoryName(path), places.Downloads) && !isDirectory
            && (InstallerExtensions.Contains(Extension(path)) || PartialExtensions.Contains(Extension(path)))) return;
        if (isDirectory && CacheRules.For(path, places) is not null) return;
        foreach (var folder in ReportFolders) if (Fs.Same(Path.GetDirectoryName(path), Path.Combine(places.Local, folder))) return;
        foreach (var data in new[] { places.Local, places.Roaming })
        {
            if (Fs.Relative(path, data) is not { } relative) continue;
            var parts = Fs.Parts(relative);
            if (CacheRules.Shared.Contains(parts[0])) throw No(Refusal.SystemItem);
            if (parts.Length != 2 || !isDirectory) break;
            if (CacheRules.LogFolders.Contains(parts[1])) return;
            if (CacheRules.ChromiumPieces.Contains(parts[1]) && CacheRules.IsChromiumFolder(Path.Combine(data, parts[0]))) return;
        }
        throw No(Refusal.OutsideAllowedArea);
    }

    private void CheckPersonal(string path, Places places, FileFacts facts)
    {
        if (facts.IsDirectory || facts.IsSystem) throw No(Refusal.ProtectedLocation);
        CheckPersonalArea(path, places);
        if (EnclosingPackage(path) is not null) throw No(Refusal.InsidePackage);
    }

    /// <summary>Gilt für Dateien und für Ordner, die durchsucht werden sollen.</summary>
    private static void CheckPersonalArea(string path, Places places)
    {
        if (Fs.Same(path, places.Home)) return;
        if (Fs.Relative(path, places.Home) is { } relative)
        {
            var first = Fs.Parts(relative)[0];
            // NTUSER.DAT und Verwandte sind die Registrierung dieses Benutzers.
            if (first.StartsWith('.') || first.Equals("AppData", StringComparison.OrdinalIgnoreCase) || first.StartsWith("ntuser", StringComparison.OrdinalIgnoreCase)) throw No(Refusal.ProtectedLocation);
            return;
        }
        if (Fs.Relative(path, places.PublicFolder) is not null) return;
        // Umgeleitete Ordner wie „Dokumente“ auf einem anderen Laufwerk.
        if (new[] { places.Documents, places.Desktop, places.Pictures, places.Music, places.Videos, places.Downloads }
            .Any(folder => Real(folder) is var real && (Fs.Same(path, real) || Fs.Relative(path, real) is not null))) return;
        // Auf dem Laufwerk von Windows gilt nur der eigene Benutzerordner, auf anderen Laufwerken alles außer Systemordnern.
        if (Path.GetPathRoot(path) is not { Length: > 0 } root || Fs.Same(root, Path.GetPathRoot(places.Home)) || !OtherDrive(root)) throw No(Refusal.OutsideAllowedArea);
        var parts = Fs.Parts(path[root.Length..]);
        if (parts.Any(part => part.StartsWith('.') || part.StartsWith('$')) || parts.Length > 0 && SystemFolders.Contains(parts[0])) throw No(Refusal.ProtectedLocation);
    }

    private static bool OtherDrive(string root) => OperatingSystem.IsWindows() && root.Length >= 2 && root[1] == ':';
    private static readonly HashSet<string> SystemFolders = new(StringComparer.OrdinalIgnoreCase)
        { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "System Volume Information", "Recovery", "Users", "WindowsApps", "WpSystem", "WUDownloadCache", "Boot", "EFI" };

    /// <summary>Darf dieser Ordner nach großen oder doppelten Dateien durchsucht werden?</summary>
    public void CheckSearchFolder(string folder)
    {
        var real = Fs.Canonical(folder) ?? throw No(Refusal.Missing);
        CheckPersonalArea(real, places with { Home = Real(places.Home) });
        if (IsPackage(real, null) || EnclosingPackage(real) is not null) throw No(Refusal.InsidePackage);
    }

    private static void CheckLeftover(string path, Places places, bool isDirectory)
    {
        // Verknüpfungen im Startmenü
        if (Fs.Relative(path, places.StartMenu) is { } entry)
        {
            if (!isDirectory && Fs.Parts(entry).Length <= 2 && IsShortcut(path) && !Fs.Same(Path.GetDirectoryName(path), places.Startup)) return;
            throw No(Refusal.ProtectedLocation);
        }
        foreach (var data in new[] { places.Local, places.Roaming, places.LocalLow })
        {
            if (Fs.Relative(path, data) is not { } relative) continue;
            var parts = Fs.Parts(relative);
            if (parts.Any(part => part.Equals("Abu Cleaner", StringComparison.OrdinalIgnoreCase))) throw No(Refusal.OwnApp);
            // Rest eines Programmordners: „Programs\Name“
            if (parts.Length == 2 && parts[0].Equals("Programs", StringComparison.OrdinalIgnoreCase) && isDirectory) return;
            if (parts.Length == 1 && CacheRules.Shared.Contains(parts[0])) throw No(Refusal.SystemItem);
            // „Hersteller\Programm“ ist erlaubt, der Ordner des Herstellers selbst nur ohne geteilte Namen.
            if (parts.Length == 2 && SystemOwned.Contains(parts[0])) throw No(Refusal.SystemItem);
            if (parts.Length > 2 || !isDirectory) throw No(Refusal.OutsideAllowedArea);
            return;
        }
        throw No(Refusal.OutsideAllowedArea);
    }

    private static readonly HashSet<string> SystemOwned = new(StringComparer.OrdinalIgnoreCase)
        { "Microsoft", "Windows", "Packages", "Temp", "ConnectedDevicesPlatform", "Comms", "Publishers", "VirtualStore", "Package Cache", "Microsoft_Corporation" };

    /// <summary>Laufzeiten, die viele Programme brauchen, und Teile von Windows werden nicht zum Entfernen angeboten.</summary>
    public static void CheckProgram(string id, string name)
    {
        if (name.Equals("Abu Cleaner", StringComparison.OrdinalIgnoreCase) || id.Equals("AbuCleaner", StringComparison.OrdinalIgnoreCase)) throw No(Refusal.OwnApp);
        if (SharedPrograms.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase))) throw No(Refusal.SystemItem);
    }
    private static readonly string[] SharedPrograms =
        ["WebView2", "Microsoft Edge", "Visual C++", ".NET Runtime", ".NET Desktop Runtime", ".NET Host", ".NET Framework", "ASP.NET Core", "Windows SDK", "Windows Software Development Kit", "Update Health Tools", "Update for Windows", "Windows App Runtime"];

    // Hilfen

    /// <summary>Mediatheken und Kataloge, die nur als Ganzes funktionieren.</summary>
    public static readonly HashSet<string> PackageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "photoslibrary", "musiclibrary", "tvlibrary", "imovielibrary", "fcpbundle", "logicx", "band", "app", "bundle", "framework", "utm", "vmwarevm", "pvm", "sparsebundle",
        "aplibrary", "lrdata", "lrlibrary", "lrcat-data", "rtfd", "xcodeproj", "backupdb",
    };

    /// <summary>Windows kennt keine Pakete. Ein Ordner mit Programm und Bibliotheken (.exe und .dll) gehört aber genauso zusammen.</summary>
    public bool IsPackage(string folder, List<(string Name, FileFacts Facts)>? children)
    {
        if (PackageExtensions.Contains(Extension(folder))) return true;
        // Lose Dateien in „Downloads“ oder auf dem Desktop machen daraus kein Programm.
        if (IsCommon(folder)) return false;
        bool program = false, library = false;
        foreach (var (name, facts) in children ?? Fs.List(folder) ?? [])
        {
            if (facts.IsDirectory) continue;
            program |= name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            library |= name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            if (program && library) return true;
        }
        return false;
    }

    private bool IsCommon(string folder) => Path.GetDirectoryName(folder) is null
        || new[] { places.Home, places.Downloads, places.Desktop, places.Documents, places.Pictures, places.Music, places.Videos }.Any(known => Fs.Same(folder, known) || Fs.Same(folder, Fs.Canonical(known)));

    public string? EnclosingPackage(string path)
    {
        for (var folder = Path.GetDirectoryName(path); folder is not null && !IsCommon(folder); folder = Path.GetDirectoryName(folder))
            if (IsPackage(folder, null)) return folder;
        return null;
    }
}
