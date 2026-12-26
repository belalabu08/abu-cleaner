namespace AbuCleaner.Core;

/// <summary>
/// Was ein Eintrag wirklich ist und was sein Entfernen bewirkt. Wird nur auf Nachfrage gezeigt.
/// Die Texte folgen den Regeln in <see cref="CacheRules"/>, <see cref="CleanupScanner"/> und <see cref="AppScanner"/>:
/// Ändert sich dort, was gelöscht wird, müssen sie mit.
/// </summary>
/// <param name="Warning">Nur, wenn etwas verloren gehen kann, das nicht von selbst wiederkommt.</param>
/// <param name="IsFinal">Wird ohne Papierkorb entfernt.</param>
public sealed record Explanation(string What, string Effect, string? Warning = null, bool IsFinal = false)
{
    private Explanation Warn(string text) => this with { Warning = Warning is null ? text : $"{text} {Warning}" };

    // Aufräumen

    public static Explanation Of(CleanupItem item)
    {
        var about = Of(item.Kind, item.RuleId, item.Path, item.Title);
        return item.InUseBy is { } app ? about.Warn($"{app} läuft gerade und benutzt das vielleicht. Beende es vorher.") : about;
    }

    private static Explanation Of(CleanupKind kind, string id, string path, string title) => kind switch
    {
        CleanupKind.Temporary => new("Etwas, das ein Programm nur kurz ablegen wollte. Seit mindestens einer Woche wurde daran nichts geändert.",
            "Meist merkst du nichts. Welches Programm es angelegt hat, lässt sich nicht sicher sagen."),
        CleanupKind.Installers => Installer(path),
        CleanupKind.Partials => new("Ein Download, der nie fertig wurde. Seit über einer Woche tut sich daran nichts.",
            "Die Datei ist unvollständig. Fortsetzen geht danach nicht mehr, der Download beginnt von vorn."),
        CleanupKind.Logs when id == "absturz" => new($"Ein Absturzbericht von „{title}“.", "Nichts funktioniert anders. Für den Support fehlt dann dieser Bericht, neue entstehen beim nächsten Absturz."),
        CleanupKind.Logs => new($"Textaufzeichnungen, in denen „{title}“ festhält, was es getan hat.",
            "Das Programm läuft unverändert und schreibt bei Bedarf neu. Für die Fehlersuche fehlt dann, was früher war."),
        _ => Cache(id, title),
    };

    private static Explanation Installer(string path) => SafetyPolicy.Extension(path).ToLowerInvariant() switch
    {
        "iso" => new("Ein Datenträger-Abbild (ISO) in „Downloads“, meist zum Installieren eines Programms. Seit über zwei Wochen unverändert.",
            "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du die Datei wieder herunter.", "Ein ISO kann auch eigene Dateien enthalten. Sieh im Zweifel hinein."),
        "exe" => new("Eine Programmdatei in „Downloads“, meist zum Installieren eines Programms. Seit über zwei Wochen unverändert.",
            "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du die Datei wieder herunter.", "Manche Programme laufen ohne Installation direkt aus dieser Datei. Benutzt du sie noch, dann behalte sie."),
        _ => new("Ein Installationspaket in „Downloads“. Seit über zwei Wochen unverändert.", "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du die Datei wieder herunter."),
    };

    private static Explanation Cache(string id, string title) => id switch
    {
        "browser" => new($"Bilder, Skripte und Seitenteile, die {title} beim Surfen gespeichert hat.",
            "Webseiten laden beim ersten Besuch etwas langsamer. Lesezeichen, Passwörter und Anmeldungen liegen woanders und bleiben."),
        "chromium" => new($"Seitenteile und Skripte, die „{title}“ zum schnelleren Arbeiten aufhebt.", "Das Programm legt sie neu an und startet einmal langsamer. Einstellungen und Anmeldung liegen woanders und bleiben."),
        "grafik" => new($"Fertig übersetzte Grafikbausteine (Shader), die der {title}-Treiber für Spiele und Programme aufhebt.", "Spiele und Programme bauen sie neu. Beim ersten Start kann es kurz ruckeln."),
        "jetbrains" => new("Suchindizes und Zwischenstände der JetBrains-Programme, etwa IntelliJ, PyCharm oder WebStorm.",
            "Beim nächsten Öffnen werden Projekte neu eingelesen, das dauert bei großen Projekten. Deine Projektdateien und die „Local History“ bleiben."),
        "ms-playwright" => new("Eigene Browser, die Playwright für automatische Tests geladen hat. Dein normaler Browser ist das nicht.",
            "Programme und Tests mit Playwright starten nicht mehr, bis du „npx playwright install“ ausführst.", "Kommt nicht von selbst zurück."),
        "npm" => new("Pakete, die npm schon einmal geladen hat.", "„node_modules“ in deinen Projekten bleibt. Die nächste Installation lädt neu und braucht Internet."),
        "yarn" => new("Paketarchive, aus denen Yarn deine Projekte füllt.", "„node_modules“ in deinen Projekten bleibt. Die nächste Installation lädt neu und braucht Internet."),
        "pnpm" => new("Paketlisten von pnpm und Werkzeuge, die du mit „pnpm dlx“ gestartet hast.", "Der Paketspeicher und deine Projekte bleiben. Der nächste Aufruf fragt das Netz neu ab."),
        "node-gyp" => new("Node.js-Bausteine, mit denen Pakete auf deinem PC übersetzt werden.", "Fertige Pakete bleiben. Beim nächsten Übersetzen wird neu geladen."),
        "electron" => new("Heruntergeladene Electron-Fassungen für die Programmentwicklung.", "Installierte Programme bleiben. Beim nächsten Einrichten eines Projekts wird neu geladen."),
        "electron-builder" => new("Hilfsprogramme, mit denen Electron-Programme verpackt werden.", "Deine Projekte bleiben. Beim nächsten Verpacken wird neu geladen."),
        "typescript" => new("Typbeschreibungen, die dein Code-Editor für Vorschläge geladen hat.", "Dein Code bleibt. Vorschläge fehlen kurz, bis der Editor neu geladen hat."),
        "pip" => new("Python-Pakete, die pip geladen oder gebaut hat.", "Installierte Pakete und Umgebungen bleiben. Die nächste Installation lädt neu."),
        "uv" => new("Python-Pakete, die uv geladen und entpackt hat.", "Bestehende Umgebungen laufen in der Standardeinstellung weiter. Die nächste Installation lädt neu.",
            "Hast du uv auf symbolische Links umgestellt, gehen bestehende Umgebungen kaputt."),
        "deno" => new("Module, die Deno geladen und übersetzt hat.", "Dein Code bleibt. Beim nächsten Start lädt Deno die Module neu.",
            "Was deine Skripte mit „localStorage“ gespeichert haben, liegt auch hier und käme nicht wieder."),
        "go-build" => new("Zwischenergebnisse beim Übersetzen von Go-Programmen.", "Quelltext und fertige Programme bleiben. Der nächste Bau dauert einmal länger."),
        "nuget" => new("Paketlisten, die NuGet aus dem Internet geladen hat.", "Deine Projekte bleiben. Die nächste Wiederherstellung fragt das Netz neu ab."),
        "nuget-pakete" => new("Alle Pakete, die .NET-Projekte auf diesem PC benutzen.", "Projekte bleiben. Vor dem nächsten Bau lädt „dotnet restore“ alles neu, das können mehrere GB sein.",
            "Pakete, die du selbst gebaut und nur hier abgelegt hast, kämen nicht wieder."),
        "gradle" => new("Bibliotheken und Bauergebnisse von Gradle, oft für Android- und Java-Projekte.", "Projekte bleiben. Der nächste Bau lädt alles neu, das können mehrere GB sein."),
        "cargo" => new("Gepackte Rust-Bibliotheken, die Cargo geladen hat.", "Projekte bleiben. Fehlende Bibliotheken lädt Cargo beim nächsten Bau neu."),
        "pre-commit" => new("Prüfwerkzeuge, die pre-commit für deine Git-Projekte eingerichtet hat.", "Projekte bleiben. Beim nächsten Commit richtet pre-commit sie neu ein, das braucht Internet."),
        _ => new($"Der Zwischenspeicher von „{title}“: Dinge, die das Programm zum schnelleren Arbeiten aufhebt.", "Das Programm legt ihn neu an und startet einmal langsamer. Einstellungen liegen woanders."),
    };

    // Programme

    public static Explanation App(string name) => new($"Das Programm „{name}“ selbst. Entfernt wird es von seinem eigenen Deinstallationsprogramm.",
        "Es lässt sich nicht mehr öffnen. Deine Dokumente bleiben, ebenso alle zugehörigen Dateien, die du nicht angehakt hast. Lizenz oder Abo kündigt das nicht.",
        "Nicht im Papierkorb: Zurück kommt es nur durch erneutes Installieren.", true);

    public static Explanation Of(Leftover item, string app)
    {
        Explanation about = item.Area switch
        {
            "Programmdaten" => new($"Der Datenordner von „{app}“: je nach Programm Einstellungen, Profile, Datenbanken oder Spielstände.", $"Installierst du „{app}“ neu, fängt es von vorn an.", "Kann Inhalte enthalten, die es nur hier gibt."),
            "Lokale Programmdaten" => new($"Daten, die „{app}“ nur auf diesem PC ablegt: oft Zwischenspeicher, manchmal auch Profile oder Spielstände.", $"Installierst du „{app}“ neu, fängt es von vorn an.", "Kann Inhalte enthalten, die es nur hier gibt."),
            "Programmordner" => new($"Der Ordner, in dem „{app}“ installiert war.", "Das Programm ist schon deinstalliert. Übrig sind Dateien, die sein Deinstallationsprogramm stehen ließ.", "Manche Programme speichern auch eigene Dateien hier."),
            _ => new($"Eine Verknüpfung zu „{app}“ im Startmenü.", "Ohne das Programm führt sie ins Leere."),
        };
        return item.Certainty == LeftoverCertainty.Likely ? about.Warn($"Nur am Namen erkannt. Schau nach, ob es wirklich zu „{app}“ gehört.") : about;
    }

    public static Explanation Orphan(string owner, string? program) =>
        new($"Ein Eintrag, der beim Anmelden ein Programm von „{owner}“ starten soll. Dieses Programm gibt es nicht mehr{(program is null ? "" : $": {program}")}.", "Windows versucht den Start nicht länger. Sonst ändert sich nichts.");

    // Persönliche Dateien

    public static Explanation File(Places places, string path, bool isInCloud, string? twin = null, string? companion = null)
    {
        var place = places.Name(Path.GetDirectoryName(path) ?? path);
        var cloud = isInCloud ? "Liegt in OneDrive und verschwindet auf allen deinen Geräten." : null;
        if (twin is not null) return new($"Eine Kopie mit genau gleichem Inhalt wie „{twin}“.", "Die andere Fassung bleibt. Kurz vor dem Entfernen wird noch einmal verglichen.", cloud);
        if (companion is not null) return new($"Ein Foto, das „{companion}“ ähnlich sieht, aber nicht gleich ist.", "Genau diese Aufnahme ist weg, das andere Foto bleibt.", cloud);
        if (SafetyPolicy.InstallerExtensions.Contains(SafetyPolicy.Extension(path)))
            return new($"Eine Installations- oder Programmdatei im Ordner „{place}“.", "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du sie wieder herunter.", cloud);
        var kind = FileKinds.Of(path) switch
        {
            FileKind.Video => "Ein Video", FileKind.Photo => "Ein Bild", FileKind.Music => "Eine Tonaufnahme oder ein Musikstück", FileKind.Document => "Ein Dokument",
            FileKind.Archive => "Ein Archiv, das viele Dateien enthalten kann,", _ => "Eine Datei",
        };
        return new($"{kind} im Ordner „{place}“. Kein Teil von Windows.", "Die Datei ist weg. Programme und Projekte, die sie verwenden, finden sie nicht mehr.", cloud ?? "Ob es eine weitere Kopie gibt, weiß Abu Cleaner nicht.");
    }

    // Papierkorb

    public static Explanation Trash(Places places, TrashItem item) => new(
        $"{(item.Stamp.IsDirectory ? "Ein Ordner" : "Eine Datei")} in deinem Papierkorb. Lag vorher in {places.Short(Path.GetDirectoryName(item.Origin) ?? item.Origin)}.",
        "Wird sofort und endgültig gelöscht. Erst dadurch wird der Platz frei.", "Lässt sich nicht zurückholen.", true);

    /// <summary>Für die Gruppe als Ganzes. Jeder Eintrag darin hat zusätzlich seine eigene Erklärung.</summary>
    public static Explanation Of(GuidedKind kind) => kind switch
    {
        GuidedKind.Caches => new("Ordner, in denen Programme Dinge zum schnelleren Arbeiten aufheben. Daten von laufenden Programmen fehlen hier.", "Programme legen sie neu an und starten einmal langsamer. Klapp die Liste auf, um jeden Eintrag erklärt zu bekommen."),
        GuidedKind.Logs => new("Textaufzeichnungen von Programmen zur Fehlersuche.", "Programme laufen unverändert. Alte Fehlermeldungen sind weg."),
        GuidedKind.Temporary => new("Dinge, die Programme nur kurz ablegen wollten. Seit mindestens einer Woche unverändert.", "Meist merkst du nichts."),
        GuidedKind.Partials => new("Downloads, die nie fertig wurden.", "Fortsetzen geht nicht mehr, sie beginnen von vorn."),
        GuidedKind.Developer => new("Zwischenergebnisse und Downloads von Entwicklerwerkzeugen wie npm oder NuGet.", "Projekte bleiben. Der nächste Bau dauert länger und braucht oft Internet."),
        GuidedKind.Startup => new("Einträge, die beim Anmelden Programme starten sollen, die es nicht mehr gibt.", "Windows versucht den Start nicht länger. Sonst ändert sich nichts."),
        GuidedKind.Installers => new("Installationsdateien in „Downloads“, seit über zwei Wochen unverändert.", "Installierte Programme bleiben. Zum erneuten Installieren lädst du wieder herunter."),
        GuidedKind.Duplicates => new("Kopien mit genau gleichem Inhalt. Die Fassung, die bleibt, steht bei jeder Kopie.", "Kurz vor dem Entfernen wird jede Kopie noch einmal verglichen."),
        _ => new("Alles, was schon in deinem Papierkorb liegt.", "Wird sofort und endgültig gelöscht. Erst dadurch wird der Platz frei.", "Lässt sich nicht zurückholen.", true),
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
