namespace AbuCleaner.Core;

/// <summary>
/// Was ein Eintrag wirklich ist und was sein Entfernen bewirkt. Wird nur auf Nachfrage gezeigt.
/// Die Texte folgen den Regeln in <see cref="CacheRules"/>, <see cref="CleanupScanner"/> und <see cref="AppScanner"/>:
/// Ändert sich dort, was gelöscht wird, müssen sie mit.
/// </summary>
/// <param name="Warning">Nur, wenn etwas verloren gehen kann, das nicht von selbst wiederkommt.</param>
/// <param name="IsFinal">Wird ohne Papierkorb entfernt.</param>
public sealed record Explanation(Phrase What, Phrase Effect, Phrase? Warning = null, bool IsFinal = false)
{
    private Explanation Warn(Phrase text) => this with { Warning = Warning is null ? text : Both(() => $"{text} {Warning}") };

    // Aufräumen

    public static Explanation Of(CleanupItem item)
    {
        var about = Of(item.Kind, item.RuleId, item.Path, item.Title);
        return item.InUseBy is { } app ? about.Warn(P($"{app} is running and may be using this. Quit it first.", $"{app} läuft gerade und benutzt das vielleicht. Beende es vorher.")) : about;
    }

    private static Explanation Of(CleanupKind kind, string id, string path, Phrase title) => kind switch
    {
        CleanupKind.Temporary => new(P("Something an app only meant to keep briefly. It hasn’t changed for at least a week.", "Etwas, das ein Programm nur kurz ablegen wollte. Seit mindestens einer Woche wurde daran nichts geändert."),
            P("You usually won’t notice. There’s no reliable way to tell which app created it.", "Meist merkst du nichts. Welches Programm es angelegt hat, lässt sich nicht sicher sagen.")),
        CleanupKind.Installers => Installer(path),
        CleanupKind.Partials => new(P("A download that never finished. Nothing has happened to it for over a week.", "Ein Download, der nie fertig wurde. Seit über einer Woche tut sich daran nichts."),
            P("The file is incomplete. You won’t be able to resume it; the download starts over.", "Die Datei ist unvollständig. Fortsetzen geht danach nicht mehr, der Download beginnt von vorn.")),
        CleanupKind.Logs when id == "absturz" => new(P($"A crash report from “{title}”.", $"Ein Absturzbericht von „{title}“."), P("Nothing works differently. Support won’t have this report; new ones are created at the next crash.", "Nichts funktioniert anders. Für den Support fehlt dann dieser Bericht, neue entstehen beim nächsten Absturz.")),
        CleanupKind.Logs => new(P($"Text logs where “{title}” records what it has been doing.", $"Textaufzeichnungen, in denen „{title}“ festhält, was es getan hat."),
            P("The app works as before and writes new logs when needed. The old ones won’t be available for troubleshooting.", "Das Programm läuft unverändert und schreibt bei Bedarf neu. Für die Fehlersuche fehlt dann, was früher war.")),
        _ => Cache(id, title),
    };

    private static Explanation Installer(string path) => SafetyPolicy.Extension(path).ToLowerInvariant() switch
    {
        "iso" => new(P("A disc image (ISO) in “Downloads”, usually for installing an app. Unchanged for over two weeks.", "Ein Datenträger-Abbild (ISO) in „Downloads“, meist zum Installieren eines Programms. Seit über zwei Wochen unverändert."),
            P("Apps you’ve already installed stay. To install again, just download the file again.", "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du die Datei wieder herunter."), P("An ISO can also hold files of your own. If in doubt, look inside.", "Ein ISO kann auch eigene Dateien enthalten. Sieh im Zweifel hinein.")),
        "exe" => new(P("A program file in “Downloads”, usually for installing an app. Unchanged for over two weeks.", "Eine Programmdatei in „Downloads“, meist zum Installieren eines Programms. Seit über zwei Wochen unverändert."),
            P("Apps you’ve already installed stay. To install again, just download the file again.", "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du die Datei wieder herunter."), P("Some apps run straight from this file without installing. If you still use it, keep it.", "Manche Programme laufen ohne Installation direkt aus dieser Datei. Benutzt du sie noch, dann behalte sie.")),
        _ => new(P("An installer package in “Downloads”. Unchanged for over two weeks.", "Ein Installationspaket in „Downloads“. Seit über zwei Wochen unverändert."), P("Apps you’ve already installed stay. To install again, just download the file again.", "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du die Datei wieder herunter.")),
    };

    private static Explanation Cache(string id, Phrase title) => id switch
    {
        "browser" => new(P($"Images, scripts and page elements {title} saved while you were browsing.", $"Bilder, Skripte und Seitenteile, die {title} beim Surfen gespeichert hat."),
            P("Websites load a little slower on the first visit. Bookmarks, passwords and logins are stored elsewhere and stay.", "Webseiten laden beim ersten Besuch etwas langsamer. Lesezeichen, Passwörter und Anmeldungen liegen woanders und bleiben.")),
        "chromium" => new(P($"Page elements and scripts “{title}” keeps so it can work faster.", $"Seitenteile und Skripte, die „{title}“ zum schnelleren Arbeiten aufhebt."), P("The app recreates them and starts a bit slower once. Settings and logins are stored elsewhere and stay.", "Das Programm legt sie neu an und startet einmal langsamer. Einstellungen und Anmeldung liegen woanders und bleiben.")),
        "grafik" => new(P($"Compiled graphics code (shaders) the {title} driver keeps for games and apps.", $"Fertig übersetzte Grafikbausteine (Shader), die der {title}-Treiber für Spiele und Programme aufhebt."), P("Games and apps rebuild them. You may see brief stuttering the first time.", "Spiele und Programme bauen sie neu. Beim ersten Start kann es kurz ruckeln.")),
        "jetbrains" => new(P("Search indexes and working data from JetBrains apps such as IntelliJ, PyCharm or WebStorm.", "Suchindizes und Zwischenstände der JetBrains-Programme, etwa IntelliJ, PyCharm oder WebStorm."),
            P("Projects are re-indexed the next time you open them, which takes a while for large ones. Your project files and “Local History” stay.", "Beim nächsten Öffnen werden Projekte neu eingelesen, das dauert bei großen Projekten. Deine Projektdateien und die „Local History“ bleiben.")),
        "ms-playwright" => new(P("Separate browsers Playwright downloaded for automated tests. This isn’t your regular browser.", "Eigene Browser, die Playwright für automatische Tests geladen hat. Dein normaler Browser ist das nicht."),
            P("Apps and tests that use Playwright won’t start until you run “npx playwright install”.", "Programme und Tests mit Playwright starten nicht mehr, bis du „npx playwright install“ ausführst."), P("Won’t come back on its own.", "Kommt nicht von selbst zurück.")),
        "npm" => new(P("Packages npm has downloaded before.", "Pakete, die npm schon einmal geladen hat."), P("“node_modules” in your projects stays. The next install downloads again and needs internet.", "„node_modules“ in deinen Projekten bleibt. Die nächste Installation lädt neu und braucht Internet.")),
        "yarn" => new(P("Package archives Yarn uses to fill your projects.", "Paketarchive, aus denen Yarn deine Projekte füllt."), P("“node_modules” in your projects stays. The next install downloads again and needs internet.", "„node_modules“ in deinen Projekten bleibt. Die nächste Installation lädt neu und braucht Internet.")),
        "pnpm" => new(P("pnpm’s package lists and tools you’ve run with “pnpm dlx”.", "Paketlisten von pnpm und Werkzeuge, die du mit „pnpm dlx“ gestartet hast."), P("The package store and your projects stay. The next run checks online again.", "Der Paketspeicher und deine Projekte bleiben. Der nächste Aufruf fragt das Netz neu ab.")),
        "node-gyp" => new(P("Node.js components used to compile packages on your PC.", "Node.js-Bausteine, mit denen Pakete auf deinem PC übersetzt werden."), P("Finished packages stay. The next compile downloads them again.", "Fertige Pakete bleiben. Beim nächsten Übersetzen wird neu geladen.")),
        "electron" => new(P("Downloaded Electron versions for app development.", "Heruntergeladene Electron-Fassungen für die Programmentwicklung."), P("Installed apps stay. Setting up a project next time downloads it again.", "Installierte Programme bleiben. Beim nächsten Einrichten eines Projekts wird neu geladen.")),
        "electron-builder" => new(P("Tools used to package Electron apps.", "Hilfsprogramme, mit denen Electron-Programme verpackt werden."), P("Your projects stay. Packaging next time downloads them again.", "Deine Projekte bleiben. Beim nächsten Verpacken wird neu geladen.")),
        "typescript" => new(P("Type definitions your code editor downloaded for suggestions.", "Typbeschreibungen, die dein Code-Editor für Vorschläge geladen hat."), P("Your code stays. Suggestions are missing briefly until the editor downloads them again.", "Dein Code bleibt. Vorschläge fehlen kurz, bis der Editor neu geladen hat.")),
        "pip" => new(P("Python packages that pip downloaded or built.", "Python-Pakete, die pip geladen oder gebaut hat."), P("Installed packages and environments stay. The next install downloads again.", "Installierte Pakete und Umgebungen bleiben. Die nächste Installation lädt neu.")),
        "uv" => new(P("Python packages that uv downloaded and unpacked.", "Python-Pakete, die uv geladen und entpackt hat."), P("With default settings, existing environments keep working. The next install downloads again.", "Bestehende Umgebungen laufen in der Standardeinstellung weiter. Die nächste Installation lädt neu."),
            P("If you’ve switched uv to symbolic links, existing environments will break.", "Hast du uv auf symbolische Links umgestellt, gehen bestehende Umgebungen kaputt.")),
        "deno" => new(P("Modules Deno downloaded and compiled.", "Module, die Deno geladen und übersetzt hat."), P("Your code stays. Deno downloads the modules again on the next run.", "Dein Code bleibt. Beim nächsten Start lädt Deno die Module neu."),
            P("Anything your scripts saved with “localStorage” is here too and wouldn’t come back.", "Was deine Skripte mit „localStorage“ gespeichert haben, liegt auch hier und käme nicht wieder.")),
        "go-build" => new(P("Build files from compiling Go programs.", "Zwischenergebnisse beim Übersetzen von Go-Programmen."), P("Source code and finished programs stay. The next build takes longer once.", "Quelltext und fertige Programme bleiben. Der nächste Bau dauert einmal länger.")),
        "nuget" => new(P("Package lists NuGet downloaded from the internet.", "Paketlisten, die NuGet aus dem Internet geladen hat."), P("Your projects stay. The next restore checks online again.", "Deine Projekte bleiben. Die nächste Wiederherstellung fragt das Netz neu ab.")),
        "nuget-pakete" => new(P("Every package used by .NET projects on this PC.", "Alle Pakete, die .NET-Projekte auf diesem PC benutzen."), P("Projects stay. Before the next build, “dotnet restore” downloads everything again, which can be several GB.", "Projekte bleiben. Vor dem nächsten Bau lädt „dotnet restore“ alles neu, das können mehrere GB sein."),
            P("Packages you built yourself and stored only here wouldn’t come back.", "Pakete, die du selbst gebaut und nur hier abgelegt hast, kämen nicht wieder.")),
        "gradle" => new(P("Gradle libraries and build results, often for Android and Java projects.", "Bibliotheken und Bauergebnisse von Gradle, oft für Android- und Java-Projekte."), P("Projects stay. The next build downloads everything again, which can be several GB.", "Projekte bleiben. Der nächste Bau lädt alles neu, das können mehrere GB sein.")),
        "cargo" => new(P("Compressed Rust libraries downloaded by Cargo.", "Gepackte Rust-Bibliotheken, die Cargo geladen hat."), P("Projects stay. Cargo downloads missing libraries again at the next build.", "Projekte bleiben. Fehlende Bibliotheken lädt Cargo beim nächsten Bau neu.")),
        "pre-commit" => new(P("Checking tools pre-commit set up for your Git projects.", "Prüfwerkzeuge, die pre-commit für deine Git-Projekte eingerichtet hat."), P("Projects stay. pre-commit sets them up again at the next commit, which needs internet.", "Projekte bleiben. Beim nächsten Commit richtet pre-commit sie neu ein, das braucht Internet.")),
        _ => new(P($"The cache of “{title}”: things the app keeps so it can work faster.", $"Der Zwischenspeicher von „{title}“: Dinge, die das Programm zum schnelleren Arbeiten aufhebt."), P("The app recreates it and starts a bit slower once. Settings are stored elsewhere.", "Das Programm legt ihn neu an und startet einmal langsamer. Einstellungen liegen woanders.")),
    };

    // Programme

    public static Explanation App(string name) => new(P($"The app “{name}” itself. Its own uninstaller removes it.", $"Das Programm „{name}“ selbst. Entfernt wird es von seinem eigenen Deinstallationsprogramm."),
        P("You won’t be able to open it anymore. Your documents stay, and so do any related files you didn’t tick. This doesn’t cancel a license or subscription.", "Es lässt sich nicht mehr öffnen. Deine Dokumente bleiben, ebenso alle zugehörigen Dateien, die du nicht angehakt hast. Lizenz oder Abo kündigt das nicht."),
        P("Doesn’t go to the Recycle Bin: the only way back is to reinstall it.", "Nicht im Papierkorb: Zurück kommt es nur durch erneutes Installieren."), true);

    public static Explanation Of(Leftover item, string app)
    {
        Explanation about = item.Area switch
        {
            "Programmdaten" => new(P($"The data folder of “{app}”: depending on the app, settings, profiles, databases or saved games.", $"Der Datenordner von „{app}“: je nach Programm Einstellungen, Profile, Datenbanken oder Spielstände."), P($"If you reinstall “{app}”, it starts from scratch.", $"Installierst du „{app}“ neu, fängt es von vorn an."), P("May contain things that exist nowhere else.", "Kann Inhalte enthalten, die es nur hier gibt.")),
            "Lokale Programmdaten" => new(P($"Data “{app}” keeps only on this PC: often caches, sometimes profiles or saved games too.", $"Daten, die „{app}“ nur auf diesem PC ablegt: oft Zwischenspeicher, manchmal auch Profile oder Spielstände."), P($"If you reinstall “{app}”, it starts from scratch.", $"Installierst du „{app}“ neu, fängt es von vorn an."), P("May contain things that exist nowhere else.", "Kann Inhalte enthalten, die es nur hier gibt.")),
            "Programmordner" => new(P($"The folder “{app}” was installed in.", $"Der Ordner, in dem „{app}“ installiert war."), P("The app is already uninstalled. These are files its uninstaller left behind.", "Das Programm ist schon deinstalliert. Übrig sind Dateien, die sein Deinstallationsprogramm stehen ließ."), P("Some apps also store your own files here.", "Manche Programme speichern auch eigene Dateien hier.")),
            _ => new(P($"A shortcut to “{app}” in the Start menu.", $"Eine Verknüpfung zu „{app}“ im Startmenü."), P("Without the app it leads nowhere.", "Ohne das Programm führt sie ins Leere.")),
        };
        return item.Certainty == LeftoverCertainty.Likely ? about.Warn(P($"Matched by name only. Check that it really belongs to “{app}”.", $"Nur am Namen erkannt. Schau nach, ob es wirklich zu „{app}“ gehört.")) : about;
    }

    public static Explanation Orphan(string owner, string? program) =>
        new(P($"An entry meant to start an app from “{owner}” when you sign in. That app no longer exists{(program is null ? "" : $": {program}")}.", $"Ein Eintrag, der beim Anmelden ein Programm von „{owner}“ starten soll. Dieses Programm gibt es nicht mehr{(program is null ? "" : $": {program}")}."), P("Windows stops trying to start it. Nothing else changes.", "Windows versucht den Start nicht länger. Sonst ändert sich nichts."));

    // Persönliche Dateien

    public static Explanation File(Places places, string path, bool isInCloud, string? twin = null, string? companion = null)
    {
        var place = Both(() => places.Name(Path.GetDirectoryName(path) ?? path));
        var cloud = isInCloud ? P("It’s in OneDrive and will disappear from all your devices.", "Liegt in OneDrive und verschwindet auf allen deinen Geräten.") : null;
        if (twin is not null) return new(P($"A copy with exactly the same content as “{twin}”.", $"Eine Kopie mit genau gleichem Inhalt wie „{twin}“."), P("The other copy stays. Both are compared once more right before removal.", "Die andere Fassung bleibt. Kurz vor dem Entfernen wird noch einmal verglichen."), cloud);
        if (companion is not null) return new(P($"A photo that looks like “{companion}” but isn’t identical.", $"Ein Foto, das „{companion}“ ähnlich sieht, aber nicht gleich ist."), P("This exact shot is gone; the other photo stays.", "Genau diese Aufnahme ist weg, das andere Foto bleibt."), cloud);
        if (SafetyPolicy.InstallerExtensions.Contains(SafetyPolicy.Extension(path)))
            return new(Both(() => L($"An installer or program file in the “{place}” folder.", $"Eine Installations- oder Programmdatei im Ordner „{place}“.")), P("Apps you’ve already installed stay. To install again, just download it again.", "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du sie wieder herunter."), cloud);
        var kind = FileKinds.Of(path) switch
        {
            FileKind.Video => P("A video", "Ein Video"), FileKind.Photo => P("An image", "Ein Bild"), FileKind.Music => P("An audio recording or a piece of music", "Eine Tonaufnahme oder ein Musikstück"), FileKind.Document => P("A document", "Ein Dokument"),
            FileKind.Archive => P("An archive that can hold many files", "Ein Archiv, das viele Dateien enthalten kann,"), _ => P("A file", "Eine Datei"),
        };
        return new(Both(() => L($"{kind} in the “{place}” folder. Not part of Windows.", $"{kind} im Ordner „{place}“. Kein Teil von Windows.")), P("The file is gone. Apps and projects that use it won’t find it anymore.", "Die Datei ist weg. Programme und Projekte, die sie verwenden, finden sie nicht mehr."), cloud ?? P("Abu Cleaner doesn’t know whether there’s another copy.", "Ob es eine weitere Kopie gibt, weiß Abu Cleaner nicht."));
    }

    // Papierkorb

    public static Explanation Trash(Places places, TrashItem item) => new(
        Both(() => L($"{(item.Stamp.IsDirectory ? L("A folder", "Ein Ordner") : L("A file", "Eine Datei"))} in your Recycle Bin. Was in {places.Short(Path.GetDirectoryName(item.Origin) ?? item.Origin)} before.", $"{(item.Stamp.IsDirectory ? L("A folder", "Ein Ordner") : L("A file", "Eine Datei"))} in deinem Papierkorb. Lag vorher in {places.Short(Path.GetDirectoryName(item.Origin) ?? item.Origin)}.")),
        P("Deleted immediately and permanently. Only then is the space freed.", "Wird sofort und endgültig gelöscht. Erst dadurch wird der Platz frei."), P("Can’t be restored.", "Lässt sich nicht zurückholen."), true);

    /// <summary>Für die Gruppe als Ganzes. Jeder Eintrag darin hat zusätzlich seine eigene Erklärung.</summary>
    public static Explanation Of(GuidedKind kind) => kind switch
    {
        GuidedKind.Caches => new(P("Folders where apps keep things so they can work faster. Data from running apps isn’t included here.", "Ordner, in denen Programme Dinge zum schnelleren Arbeiten aufheben. Daten von laufenden Programmen fehlen hier."), P("Apps recreate them and start a bit slower once. Expand the list to see each item explained.", "Programme legen sie neu an und starten einmal langsamer. Klapp die Liste auf, um jeden Eintrag erklärt zu bekommen.")),
        GuidedKind.Logs => new(P("Text logs apps keep for troubleshooting.", "Textaufzeichnungen von Programmen zur Fehlersuche."), P("Apps work as before. Old error messages are gone.", "Programme laufen unverändert. Alte Fehlermeldungen sind weg.")),
        GuidedKind.Temporary => new(P("Things apps only meant to keep briefly. Unchanged for at least a week.", "Dinge, die Programme nur kurz ablegen wollten. Seit mindestens einer Woche unverändert."), P("You usually won’t notice.", "Meist merkst du nichts.")),
        GuidedKind.Partials => new(P("Downloads that never finished.", "Downloads, die nie fertig wurden."), P("They can’t be resumed; they start over.", "Fortsetzen geht nicht mehr, sie beginnen von vorn.")),
        GuidedKind.Developer => new(P("Build files and downloads from developer tools such as npm or NuGet.", "Zwischenergebnisse und Downloads von Entwicklerwerkzeugen wie npm oder NuGet."), P("Projects stay. The next build takes longer and often needs internet.", "Projekte bleiben. Der nächste Bau dauert länger und braucht oft Internet.")),
        GuidedKind.Startup => new(P("Entries meant to start apps at sign-in that no longer exist.", "Einträge, die beim Anmelden Programme starten sollen, die es nicht mehr gibt."), P("Windows stops trying to start it. Nothing else changes.", "Windows versucht den Start nicht länger. Sonst ändert sich nichts.")),
        GuidedKind.Installers => new(P("Installers in “Downloads”, unchanged for over two weeks.", "Installationsdateien in „Downloads“, seit über zwei Wochen unverändert."), P("Installed apps stay. To install again, just download again.", "Installierte Programme bleiben. Zum erneuten Installieren lädst du wieder herunter.")),
        GuidedKind.Duplicates => new(P("Copies with exactly the same content. Each one shows which copy stays.", "Kopien mit genau gleichem Inhalt. Die Fassung, die bleibt, steht bei jeder Kopie."), P("Every copy is compared once more right before removal.", "Kurz vor dem Entfernen wird jede Kopie noch einmal verglichen.")),
        _ => new(P("Everything that’s already in your Recycle Bin.", "Alles, was schon in deinem Papierkorb liegt."), P("Deleted immediately and permanently. Only then is the space freed.", "Wird sofort und endgültig gelöscht. Erst dadurch wird der Platz frei."), P("Can’t be restored.", "Lässt sich nicht zurückholen."), true),
    };
}

/// <summary>Ein Blick in den Ordner selbst, damit die Erklärung nicht allgemein bleibt. Liest nur.</summary>
public sealed record ContentPeek(IReadOnlyList<(string Name, long Bytes)> Parts, int Others, int Files)
{
    public static ContentPeek? Read(string path, int limit = 3, CancellationToken cancel = default)
    {
        if (!Fs.IsFolder(path)) return null;
        var all = new List<(string Name, long Bytes)>();
        var files = 0;
        foreach (var child in Fs.Children(path))
        {
            var size = Walker.Size(child, cancel: cancel);
            files += size.Files;
            all.Add((System.IO.Path.GetFileName(child), size.Bytes));
        }
        return new(all.OrderByDescending(part => part.Bytes).Take(limit).ToList(), Math.Max(0, all.Count - limit), files);
    }
}
