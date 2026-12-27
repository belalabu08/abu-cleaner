import Foundation

/// Was ein Eintrag wirklich ist und was sein Entfernen bewirkt. Wird nur auf Nachfrage gezeigt.
/// Die Texte folgen den Regeln in `CleanupScanner`, `AppScanner` und `SafetyPolicy`: Ändert sich dort, was gelöscht wird, müssen sie mit.
struct Explanation: Hashable, Sendable {
    let what: Phrase
    let effect: Phrase
    /// Nur, wenn etwas verloren gehen kann, das nicht von selbst wiederkommt.
    var warning: Phrase?
    var isFinal = false
}

extension CleanupItem {
    var about: Explanation {
        var about = Explanation.cleanup(kind, url: url, title: title)
        if let app = inUseBy {
            about.warning = Phrase.joined([P("\(app) is running and may be using this. Quit it first.", "\(app) läuft gerade und benutzt das vielleicht. Beende es vorher."), about.warning])
        }
        return about
    }
}

extension Leftover {
    func about(app: String) -> Explanation {
        var about = Explanation.leftover(url, app: app)
        if certainty == .likely {
            about.warning = Phrase.joined([P("Matched by name only. Check that it really belongs to “\(app)”.", "Nur am Namen erkannt. Schau nach, ob es wirklich zu „\(app)“ gehört."), about.warning])
        }
        return about
    }
}

extension Explanation {
    // MARK: Aufräumen

    static func cleanup(_ kind: CleanupKind, url: URL, title: Phrase) -> Explanation {
        let name = url.lastPathComponent
        switch kind {
        case .caches: return cache(name, title: title)
        case .logs: return log(name, title: title)
        case .temporary:
            return Explanation(what: P("Something an app only meant to keep briefly. It hasn’t changed for at least a week.", "Etwas, das ein Programm nur kurz ablegen wollte. Seit mindestens einer Woche wurde daran nichts geändert."),
                               effect: P("You usually won’t notice. There’s no reliable way to tell which app created it.", "Meist merkst du nichts. Welches Programm es angelegt hat, lässt sich nicht sicher sagen."))
        case .installers:
            let what = switch url.pathExtension.lowercased() {
            case "dmg": P("A disk image (DMG) in “Downloads”, usually for installing an app. Unchanged for over two weeks.", "Ein Speicherabbild (DMG) in „Downloads“, meist zum Installieren eines Programms. Seit über zwei Wochen unverändert.")
            case "xip": P("A compressed archive from Apple in “Downloads”, usually Xcode. Unchanged for over two weeks.", "Ein gepacktes Archiv von Apple in „Downloads“, meist Xcode. Seit über zwei Wochen unverändert.")
            default: P("An installer package in “Downloads”. Unchanged for over two weeks.", "Ein Installationspaket in „Downloads“. Seit über zwei Wochen unverändert.")
            }
            return Explanation(what: what, effect: P("Apps you’ve already installed stay. To install again, just download the file again.", "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du die Datei wieder herunter."),
                               warning: url.pathExtension.lowercased() == "dmg" ? P("A DMG can also hold files of your own. If in doubt, look inside.", "Ein DMG kann auch eigene Dateien enthalten. Sieh im Zweifel hinein.") : nil)
        case .partials:
            return Explanation(what: P("A download that never finished. Nothing has happened to it for over a week.", "Ein Download, der nie fertig wurde. Seit über einer Woche tut sich daran nichts."),
                               effect: P("The file is incomplete. You won’t be able to resume it; the download starts over.", "Die Datei ist unvollständig. Fortsetzen geht danach nicht mehr, der Download beginnt von vorn."))
        case .developer: return developer(url, title: title)
        }
    }

    private static func cache(_ name: String, title: Phrase) -> Explanation {
        func browser(_ app: Phrase) -> Explanation {
            Explanation(what: P("Images, scripts and page elements \(app) saved while you were browsing.", "Bilder, Skripte und Seitenteile, die \(app) beim Surfen gespeichert hat."),
                        effect: P("Websites load a little slower on the first visit. Bookmarks, passwords and logins are stored elsewhere and stay.", "Webseiten laden beim ersten Besuch etwas langsamer. Lesezeichen, Passwörter und Anmeldungen liegen woanders und bleiben."))
        }
        switch name {
        case "Google":
            var about = browser(Phrase("Google Chrome"))
            about.warning = P("Android Studio stores things here too, including its local history. That wouldn’t come back.", "Auch Android Studio speichert hier, samt lokaler Änderungsgeschichte. Die käme nicht wieder.")
            return about
        case "BraveSoftware", "Microsoft Edge", "Firefox": return browser(title)
        case "Mozilla":
            return Explanation(what: P("Downloaded updates for Firefox and other Mozilla apps.", "Heruntergeladene Aktualisierungen von Firefox und anderen Mozilla-Programmen."),
                               effect: P("Firefox and your data stay. A pending update will be downloaded again.", "Firefox und deine Daten bleiben. Eine wartende Aktualisierung wird neu geladen."))
        case "JetBrains":
            return Explanation(what: P("Search indexes and working data from JetBrains apps such as IntelliJ, PyCharm or WebStorm.", "Suchindizes und Zwischenstände der JetBrains-Programme, etwa IntelliJ, PyCharm oder WebStorm."),
                               effect: P("Projects are re-indexed the next time you open them, which takes a while for large ones. Your project files stay.", "Beim nächsten Öffnen werden Projekte neu eingelesen, das dauert bei großen Projekten. Deine Projektdateien bleiben."),
                               warning: P("“Local History” is stored here too. Older versions of your files wouldn’t come back.", "Die „Local History“ liegt auch hier. Ältere Zwischenstände deiner Dateien kämen nicht wieder."))
        case "Homebrew":
            return Explanation(what: P("Packages Homebrew downloaded and left behind after installing.", "Heruntergeladene Pakete von Homebrew, die nach dem Installieren liegen blieben."),
                               effect: P("Installed apps keep working. Reinstalling downloads them again.", "Installierte Programme laufen weiter. Beim erneuten Installieren wird neu geladen."))
        case "pip":
            return Explanation(what: P("Python packages that pip downloaded or built.", "Python-Pakete, die pip geladen oder gebaut hat."),
                               effect: P("Installed packages and environments stay. The next install downloads again.", "Installierte Pakete und Umgebungen bleiben. Die nächste Installation lädt neu."))
        case "Yarn":
            return Explanation(what: P("Package archives Yarn uses to fill your projects.", "Paketarchive, aus denen Yarn deine Projekte füllt."),
                               effect: P("“node_modules” in your projects stays. The next install downloads again and needs internet.", "„node_modules“ in deinen Projekten bleibt. Die nächste Installation lädt neu und braucht Internet."))
        case "pnpm":
            return Explanation(what: P("pnpm’s package lists and tools you’ve run with “pnpm dlx”.", "Paketlisten von pnpm und Werkzeuge, die du mit „pnpm dlx“ gestartet hast."),
                               effect: P("The package store in “Library/pnpm” and your projects stay. The next run checks online again.", "Der Paketspeicher in „Library/pnpm“ und deine Projekte bleiben. Der nächste Aufruf fragt das Netz neu ab."))
        case "node-gyp":
            return Explanation(what: P("Node.js components used to compile packages on your Mac.", "Node.js-Bausteine, mit denen Pakete auf deinem Mac übersetzt werden."),
                               effect: P("Finished packages stay. The next compile downloads them again.", "Fertige Pakete bleiben. Beim nächsten Übersetzen wird neu geladen."))
        case "ms-playwright":
            return Explanation(what: P("Separate browsers Playwright downloaded for automated tests. This isn’t your regular browser.", "Eigene Browser, die Playwright für automatische Tests geladen hat. Dein normaler Browser ist das nicht."),
                               effect: P("Apps and tests that use Playwright won’t start until you run “npx playwright install”.", "Programme und Tests mit Playwright starten nicht mehr, bis du „npx playwright install“ ausführst."),
                               warning: P("Won’t come back on its own.", "Kommt nicht von selbst zurück."))
        case "CocoaPods":
            return Explanation(what: P("Downloaded libraries for Xcode projects.", "Heruntergeladene Bibliotheken für Xcode-Projekte."),
                               effect: P("The “Pods” folder in your projects stays. “pod install” downloads anything missing.", "Der Ordner „Pods“ in deinen Projekten bleibt. „pod install“ lädt fehlendes neu."))
        case "go-build":
            return Explanation(what: P("Build files from compiling Go programs.", "Zwischenergebnisse beim Übersetzen von Go-Programmen."),
                               effect: P("Source code and finished programs stay. The next build takes longer once.", "Quelltext und fertige Programme bleiben. Der nächste Bau dauert einmal länger."))
        case "electron":
            return Explanation(what: P("Downloaded Electron versions for app development.", "Heruntergeladene Electron-Fassungen für die Programmentwicklung."),
                               effect: P("Installed apps stay. Setting up a project next time downloads it again.", "Installierte Programme bleiben. Beim nächsten Einrichten eines Projekts wird neu geladen."))
        case "electron-builder":
            return Explanation(what: P("Tools used to package Electron apps.", "Hilfsprogramme, mit denen Electron-Programme verpackt werden."),
                               effect: P("Your projects stay. Packaging next time downloads them again.", "Deine Projekte bleiben. Beim nächsten Verpacken wird neu geladen."))
        case "typescript":
            return Explanation(what: P("Type definitions your code editor downloaded for suggestions.", "Typbeschreibungen, die dein Code-Editor für Vorschläge geladen hat."),
                               effect: P("Your code stays. Suggestions are missing briefly until the editor downloads them again.", "Dein Code bleibt. Vorschläge fehlen kurz, bis der Editor neu geladen hat."))
        default:
            if name.lowercased().hasSuffix(".shipit") {
                return Explanation(what: P("The updater’s working folder, usually with downloaded updates.", "Arbeitsordner der Update-Funktion, meist mit geladenen Aktualisierungen."),
                                   effect: P("The app and its data stay. A pending update will be downloaded again.", "Das Programm und seine Daten bleiben. Eine wartende Aktualisierung wird neu geladen."))
            }
            return Explanation(what: P("The entire cache of “\(title)”: things the app keeps so it can work faster.", "Der ganze Zwischenspeicher von „\(title)“: Dinge, die das Programm zum schnelleren Arbeiten aufhebt."),
                               effect: P("The app recreates it and starts a bit slower once. You may have to download offline content again. Settings are normally stored elsewhere.", "Das Programm legt ihn neu an und startet einmal langsamer. Offline Gespeichertes musst du eventuell neu laden. Einstellungen liegen normalerweise woanders."))
        }
    }

    private static func log(_ name: String, title: Phrase) -> Explanation {
        switch name {
        case "DiagnosticReports":
            Explanation(what: P("Crash reports from your apps.", "Absturzberichte deiner Programme."),
                        effect: P("Nothing works differently. Support won’t have the old reports; new ones are created at the next crash.", "Nichts funktioniert anders. Für den Support fehlen dann alte Berichte, neue entstehen beim nächsten Absturz."))
        case "CrashReporter":
            Explanation(what: P("Records from the macOS crash reporter.", "Aufzeichnungen der macOS-Absturzmeldung."),
                        effect: P("Nothing works differently. Older details won’t be available for troubleshooting.", "Nichts funktioniert anders. Für die Fehlersuche fehlen dann ältere Angaben."))
        case "Homebrew":
            Explanation(what: P("Homebrew logs, mostly from installations.", "Mitschriften von Homebrew, vor allem zu Installationen."),
                        effect: P("Installed apps stay. Only old error messages are gone.", "Installierte Programme bleiben. Nur alte Fehlermeldungen sind weg."))
        default:
            Explanation(what: P("Text logs where “\(title)” records what it has been doing.", "Textaufzeichnungen, in denen „\(title)“ festhält, was es getan hat."),
                        effect: P("The app works as before and writes new logs when needed. The old ones won’t be available for troubleshooting.", "Das Programm läuft unverändert und schreibt bei Bedarf neu. Für die Fehlersuche fehlt dann, was früher war."))
        }
    }

    private static func developer(_ url: URL, title: Phrase) -> Explanation {
        let path = url.path
        func ends(_ end: String) -> Bool { path.hasSuffix("/" + end) }
        if path.contains("/iOS DeviceSupport/") {
            return Explanation(what: P("Data Xcode uses to debug apps on a device with exactly this iOS version.", "Daten, mit denen Xcode Programme auf einem Gerät mit genau dieser iOS-Version untersucht."),
                               effect: P("Connect such a device again and Xcode fetches it anew. That takes a few minutes.", "Schließt du ein solches Gerät wieder an, holt Xcode sie neu. Das dauert einige Minuten."),
                               warning: P("Without a device on this version, it won’t come back.", "Ohne ein Gerät mit dieser Version kommen sie nicht wieder."))
        }
        if ends("DerivedData") {
            return Explanation(what: P("Everything Xcode creates while building: build files, search index and test reports for all projects.", "Alles, was Xcode beim Bauen erzeugt: Zwischenergebnisse, Suchindex und Testberichte aller Projekte."),
                               effect: P("Projects and archives stay. Each project’s next build takes longer and downloads Swift packages again.", "Projekte und Archive bleiben. Der nächste Bau jedes Projekts dauert länger und lädt Swift-Pakete neu."))
        }
        if ends("CoreSimulator/Caches") {
            return Explanation(what: P("Prepared system data for the iPhone simulator.", "Vorbereitete Systemdaten für den iPhone-Simulator."),
                               effect: P("Simulators and the apps in them stay. The next start takes longer.", "Simulatoren und die Apps darin bleiben. Der nächste Start dauert länger."))
        }
        if ends(".npm/_cacache") {
            return Explanation(what: P("Packages npm has downloaded before.", "Pakete, die npm schon einmal geladen hat."),
                               effect: P("“node_modules” in your projects stays. The next install downloads again and needs internet.", "„node_modules“ in deinen Projekten bleibt. Die nächste Installation lädt neu und braucht Internet."))
        }
        if ends(".gradle/caches") {
            return Explanation(what: P("Gradle libraries and build results, often for Android and Java projects.", "Bibliotheken und Bauergebnisse von Gradle, oft für Android- und Java-Projekte."),
                               effect: P("Projects stay. The next build downloads everything again, which can be several GB.", "Projekte bleiben. Der nächste Bau lädt alles neu, das können mehrere GB sein."))
        }
        if ends(".cargo/registry/cache") {
            return Explanation(what: P("Compressed Rust libraries downloaded by Cargo.", "Gepackte Rust-Bibliotheken, die Cargo geladen hat."),
                               effect: P("Projects stay. Cargo downloads missing libraries again at the next build.", "Projekte bleiben. Fehlende Bibliotheken lädt Cargo beim nächsten Bau neu."))
        }
        if ends(".cache/uv") {
            return Explanation(what: P("Python packages that uv downloaded and unpacked.", "Python-Pakete, die uv geladen und entpackt hat."),
                               effect: P("With default settings, existing environments keep working. The next install downloads again.", "Bestehende Umgebungen laufen in der Standardeinstellung weiter. Die nächste Installation lädt neu."),
                               warning: P("If you’ve switched uv to symbolic links, existing environments will break.", "Hast du uv auf symbolische Links umgestellt, gehen bestehende Umgebungen kaputt."))
        }
        if ends(".cache/deno") {
            return Explanation(what: P("Modules Deno downloaded and compiled.", "Module, die Deno geladen und übersetzt hat."),
                               effect: P("Your code stays. Deno downloads the modules again on the next run.", "Dein Code bleibt. Beim nächsten Start lädt Deno die Module neu."),
                               warning: P("Anything your scripts saved with “localStorage” is here too and wouldn’t come back.", "Was deine Skripte mit „localStorage“ gespeichert haben, liegt auch hier und käme nicht wieder."))
        }
        if ends(".cache/pre-commit") {
            return Explanation(what: P("Checking tools pre-commit set up for your Git projects.", "Prüfwerkzeuge, die pre-commit für deine Git-Projekte eingerichtet hat."),
                               effect: P("Projects stay. pre-commit sets them up again at the next commit, which needs internet.", "Projekte bleiben. Beim nächsten Commit richtet pre-commit sie neu ein, das braucht Internet."))
        }
        if ends(".cache/pip") { return cache("pip", title: title) }
        if ends(".cache/yarn") { return cache("Yarn", title: title) }
        if ends(".cache/electron") { return cache("electron", title: title) }
        return Explanation(what: P("Build files and downloads from \(title).", "Zwischenergebnisse und Downloads von \(title)."), effect: P("Downloaded or created again the next time it’s needed.", "Wird beim nächsten Gebrauch neu geladen oder erzeugt."))
    }

    // MARK: Programme

    static func app(_ name: String) -> Explanation {
        Explanation(what: P("The app “\(name)” itself.", "Das Programm „\(name)“ selbst."),
                    effect: P("You won’t be able to open it anymore. Your documents stay, and so do any related files you didn’t tick. This doesn’t cancel a license or subscription.", "Es lässt sich nicht mehr öffnen. Deine Dokumente bleiben, ebenso alle zugehörigen Dateien, die du nicht angehakt hast. Lizenz oder Abo kündigt das nicht."))
    }

    static func leftover(_ url: URL, app: String) -> Explanation {
        let folder = url.deletingLastPathComponent().lastPathComponent
        switch folder {
        case "Application Support":
            return Explanation(what: P("The data folder of “\(app)”: depending on the app, databases, profiles, plug-ins or saved games.", "Der Datenordner von „\(app)“: je nach Programm Datenbanken, Profile, Plug-ins oder Spielstände."),
                               effect: P("If you reinstall “\(app)”, it starts from scratch.", "Installierst du „\(app)“ neu, fängt es von vorn an."), warning: P("May contain things that exist nowhere else.", "Kann Inhalte enthalten, die es nur hier gibt."))
        case "Containers":
            return Explanation(what: P("The sandbox where “\(app)” keeps everything: settings, data and sometimes documents.", "Der abgeschottete Bereich, in dem „\(app)“ alles ablegt: Einstellungen, Daten und manchmal Dokumente."),
                               effect: P("If you reinstall “\(app)”, it starts from scratch.", "Installierst du „\(app)“ neu, fängt es von vorn an."), warning: P("Documents stored only inside the app go with it.", "Dokumente, die nur im Programm selbst liegen, gehen mit."))
        case "Group Containers":
            return Explanation(what: P("Data “\(app)” shares with extensions or other apps from the same developer.", "Daten, die sich „\(app)“ mit Erweiterungen oder anderen Programmen des Herstellers teilt."),
                               effect: P("Those other apps lose the data too.", "Auch diese anderen Programme verlieren die Daten."), warning: P("Keep it if you still use anything else from the same developer.", "Behalte es, wenn du noch etwas vom selben Hersteller nutzt."))
        case "Application Scripts":
            return Explanation(what: P("A folder for scripts “\(app)” is allowed to run.", "Ordner für Skripte, die „\(app)“ ausführen darf."),
                               effect: P("Without the app they do nothing.", "Ohne das Programm haben sie keine Wirkung."), warning: P("Any scripts you wrote yourself go with it.", "Selbst geschriebene Skripte darin gehen mit."))
        case "Caches":
            return Explanation(what: P("The cache of “\(app)”.", "Der Zwischenspeicher von „\(app)“."), effect: P("Not needed without the app. It’s recreated if you reinstall.", "Ohne das Programm wird er nicht gebraucht. Bei einer Neuinstallation entsteht er neu."))
        case "Logs":
            return Explanation(what: P("Text logs from “\(app)” for troubleshooting.", "Textaufzeichnungen von „\(app)“ zur Fehlersuche."), effect: P("No app needs them to run.", "Kein Programm braucht sie zum Laufen."))
        case "Cookies", "HTTPStorages":
            return Explanation(what: P("Cookies and connection data “\(app)” saved from the internet.", "Cookies und Verbindungsdaten, die „\(app)“ aus dem Internet gespeichert hat."),
                               effect: P("You may have to sign in again after reinstalling. Your regular browser isn’t affected.", "Nach einer Neuinstallation meldest du dich eventuell neu an. Dein normaler Browser ist nicht betroffen."))
        case "WebKit":
            return Explanation(what: P("Data from websites “\(app)” showed in its own windows.", "Daten von Webseiten, die „\(app)“ in eigenen Fenstern gezeigt hat."),
                               effect: P("You may have to sign in again after reinstalling. Safari isn’t affected.", "Nach einer Neuinstallation meldest du dich eventuell neu an. Safari ist nicht betroffen."))
        case "LaunchAgents":
            return Explanation(what: P("A small file that starts a background service from “\(app)” at login.", "Eine kleine Datei, die einen Hintergrunddienst von „\(app)“ beim Anmelden startet."),
                               effect: P("The service no longer starts from your next login. If it’s running, it keeps going until you log out.", "Der Dienst startet ab der nächsten Anmeldung nicht mehr. Läuft er schon, dann bis zum Abmelden weiter."))
        case "Saved Application State":
            return Explanation(what: P("Remembered windows of “\(app)”: size, position and what was last open.", "Gemerkte Fenster von „\(app)“: Größe, Position und was zuletzt offen war."),
                               effect: P("If you reinstall, windows open like the first time.", "Bei einer Neuinstallation öffnen sich die Fenster wie beim ersten Mal."))
        default:
            return Explanation(what: P("The settings of “\(app)”\(folder == "ByHost" ? L(" that apply only to this Mac", ", die nur auf diesem Mac gelten") : "").", "Die Einstellungen von „\(app)“\(folder == "ByHost" ? L(" that apply only to this Mac", ", die nur auf diesem Mac gelten") : "")."),
                               effect: P("After reinstalling, the defaults apply again.", "Nach einer Neuinstallation gelten wieder die Standardwerte."))
        }
    }

    static func orphan(owner: String, program: String?) -> Explanation {
        Explanation(what: P("A small file meant to start an app from “\(owner)” at login. That app no longer exists\(program.map { ": \($0)" } ?? "").", "Eine kleine Datei, die beim Anmelden ein Programm von „\(owner)“ starten soll. Dieses Programm gibt es nicht mehr\(program.map { ": \($0)" } ?? "")."),
                    effect: P("macOS stops trying to start it. Nothing else changes.", "macOS versucht den Start nicht länger. Sonst ändert sich nichts."))
    }

    // MARK: Persönliche Dateien

    static func file(_ url: URL, isInCloud: Bool, twin: String? = nil, isClone: Bool = false, companion: String? = nil) -> Explanation {
        let folder = url.deletingLastPathComponent().lastPathComponent, place = Places.finderNames[folder] ?? Phrase(folder)
        let cloud = isInCloud ? P("It’s in iCloud and will disappear from all your devices.", "Liegt in iCloud und verschwindet auf allen deinen Geräten.") : nil
        if let twin {
            return Explanation(what: P("A copy with exactly the same content as “\(twin)”.", "Eine Kopie mit genau gleichem Inhalt wie „\(twin)“."),
                               effect: P("The other copy stays. Both are compared once more right before removal.", "Die andere Fassung bleibt. Kurz vor dem Entfernen wird noch einmal verglichen.")
                                   + (isClone ? P(" They share storage, so hardly any space is freed.", " Beide teilen sich den Speicher, es wird also kaum Platz frei.") : Phrase("")), warning: cloud)
        }
        if let companion {
            return Explanation(what: P("A photo that looks like “\(companion)” but isn’t identical.", "Ein Foto, das „\(companion)“ ähnlich sieht, aber nicht gleich ist."),
                               effect: P("This exact shot is gone; the other photo stays.", "Genau diese Aufnahme ist weg, das andere Foto bleibt."), warning: cloud)
        }
        if SafetyPolicy.installerExtensions.contains(url.pathExtension.lowercased()) {
            return Explanation(what: P("An installer in the “\(place)” folder.", "Eine Installationsdatei im Ordner „\(place)“."),
                               effect: P("Apps you’ve already installed stay. To install again, just download it again.", "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du sie wieder herunter."), warning: cloud)
        }
        let kind = switch FileKind.of(url.pathExtension) {
        case .video: P("A video", "Ein Video")
        case .photo: P("An image", "Ein Bild")
        case .music: P("An audio recording or a piece of music", "Eine Tonaufnahme oder ein Musikstück")
        case .document: P("A document", "Ein Dokument")
        case .archive: P("An archive that can hold many files", "Ein Archiv, das viele Dateien enthalten kann,")
        case .other: P("A file", "Eine Datei")
        }
        return Explanation(what: P("\(kind) in the “\(place)” folder. Not part of macOS.", "\(kind) im Ordner „\(place)“. Kein Teil von macOS."),
                           effect: P("The file is gone. Apps and projects that use it won’t find it anymore.", "Die Datei ist weg. Programme und Projekte, die sie verwenden, finden sie nicht mehr."),
                           warning: cloud ?? P("Abu Cleaner doesn’t know whether there’s another copy.", "Ob es eine weitere Kopie gibt, weiß Abu Cleaner nicht."))
    }

    // MARK: Papierkorb

    static func trash(_ url: URL, from origin: String?) -> Explanation {
        let isFolder = FileStamp(url: url)?.isDirectory == true
        return Explanation(what: P("\(isFolder ? L("A folder or app", "Ein Ordner oder Programm") : L("A file", "Eine Datei")) in your Trash.", "\(isFolder ? L("A folder or app", "Ein Ordner oder Programm") : L("A file", "Eine Datei")) in deinem Papierkorb.") + (origin.map { P(" Was in \($0) before.", " Lag vorher in \($0).") } ?? Phrase("")),
                           effect: P("Deleted immediately and permanently. Only then is the space freed.", "Wird sofort und endgültig gelöscht. Erst dadurch wird der Platz frei."),
                           warning: P("Can’t be restored.", "Lässt sich nicht zurückholen."), isFinal: true)
    }
}

extension GuidedGroup.Kind {
    /// Für die Gruppe als Ganzes. Jeder Eintrag darin hat zusätzlich seine eigene Erklärung.
    var about: Explanation {
        switch self {
        case .caches: Explanation(what: P("Folders where apps keep things so they can work faster. Data from running apps isn’t included here.", "Ordner, in denen Programme Dinge zum schnelleren Arbeiten aufheben. Daten von laufenden Programmen fehlen hier."),
                                  effect: P("Apps recreate them and start a bit slower once. Expand the list to see each item explained.", "Programme legen sie neu an und starten einmal langsamer. Klapp die Liste auf, um jeden Eintrag erklärt zu bekommen."))
        case .logs: Explanation(what: P("Text logs apps keep for troubleshooting.", "Textaufzeichnungen von Programmen zur Fehlersuche."), effect: P("Apps work as before. Old error messages are gone.", "Programme laufen unverändert. Alte Fehlermeldungen sind weg."))
        case .temporary: Explanation(what: P("Things apps only meant to keep briefly. Unchanged for at least a week.", "Dinge, die Programme nur kurz ablegen wollten. Seit mindestens einer Woche unverändert."), effect: P("You usually won’t notice.", "Meist merkst du nichts."))
        case .partials: Explanation(what: P("Downloads that never finished.", "Downloads, die nie fertig wurden."), effect: P("They can’t be resumed; they start over.", "Fortsetzen geht nicht mehr, sie beginnen von vorn."))
        case .developer: Explanation(what: P("Build files and downloads from developer tools such as Xcode or npm.", "Zwischenergebnisse und Downloads von Entwicklerwerkzeugen wie Xcode oder npm."), effect: P("Projects stay. The next build takes longer and often needs internet.", "Projekte bleiben. Der nächste Bau dauert länger und braucht oft Internet."))
        case .startup: Explanation(what: P("Small files meant to start apps at login that no longer exist.", "Kleine Dateien, die beim Anmelden Programme starten sollen, die es nicht mehr gibt."), effect: P("macOS stops trying to start it. Nothing else changes.", "macOS versucht den Start nicht länger. Sonst ändert sich nichts."))
        case .installers: Explanation(what: P("Installers in “Downloads”, unchanged for over two weeks.", "Installationsdateien in „Downloads“, seit über zwei Wochen unverändert."), effect: P("Installed apps stay. To install again, just download again.", "Installierte Programme bleiben. Zum erneuten Installieren lädst du wieder herunter."))
        case .duplicates: Explanation(what: P("Copies with exactly the same content. Each one shows which copy stays.", "Kopien mit genau gleichem Inhalt. Die Fassung, die bleibt, steht bei jeder Kopie."), effect: P("Every copy is compared once more right before removal.", "Kurz vor dem Entfernen wird jede Kopie noch einmal verglichen."))
        case .trash: Explanation(what: P("Everything that’s already in your Trash.", "Alles, was schon in deinem Papierkorb liegt."), effect: P("Deleted immediately and permanently. Only then is the space freed.", "Wird sofort und endgültig gelöscht. Erst dadurch wird der Platz frei."), warning: P("Can’t be restored.", "Lässt sich nicht zurückholen."), isFinal: true)
        }
    }
}

/// Ein Blick in den Ordner selbst, damit die Erklärung nicht allgemein bleibt. Liest nur.
struct ContentPeek: Sendable {
    struct Part: Identifiable, Sendable { let name: String; let bytes: Int64; var id: String { name } }
    var parts: [Part] = []
    var others = 0
    var files = 0

    /// Der Name allein genügt nicht: Auch der Zwischenspeicher „de.firma.app“ endet auf „.app“.
    static func isUseful(_ url: URL) -> Bool {
        FileStamp(url: url)?.isDirectory == true && FileStamp(url: url.appending(path: "Contents/Info.plist")) == nil
    }

    static func read(_ url: URL, limit: Int = 3) throws -> ContentPeek? {
        guard isUseful(url) else { return nil }
        var peek = ContentPeek(), all: [Part] = []
        for child in directChildren(of: url) where child.lastPathComponent != ".DS_Store" {
            try Task.checkCancellation()
            let size = Walker.measure(child)
            peek.files += size.files
            all.append(Part(name: child.lastPathComponent, bytes: size.bytes))
        }
        all.sort { $0.bytes > $1.bytes }
        peek.parts = Array(all.prefix(limit)); peek.others = max(0, all.count - limit)
        return peek
    }
}
