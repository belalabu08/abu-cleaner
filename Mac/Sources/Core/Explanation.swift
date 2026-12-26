import Foundation

/// Was ein Eintrag wirklich ist und was sein Entfernen bewirkt. Wird nur auf Nachfrage gezeigt.
/// Die Texte folgen den Regeln in `CleanupScanner`, `AppScanner` und `SafetyPolicy`: Ändert sich dort, was gelöscht wird, müssen sie mit.
struct Explanation: Hashable, Sendable {
    let what: String
    let effect: String
    /// Nur, wenn etwas verloren gehen kann, das nicht von selbst wiederkommt.
    var warning: String?
    var isFinal = false
}

extension CleanupItem {
    var about: Explanation {
        var about = Explanation.cleanup(kind, url: url, title: title)
        if let app = inUseBy {
            about.warning = ["\(app) läuft gerade und benutzt das vielleicht. Beende es vorher.", about.warning].compactMap { $0 }.joined(separator: " ")
        }
        return about
    }
}

extension Leftover {
    func about(app: String) -> Explanation {
        var about = Explanation.leftover(url, app: app)
        if certainty == .likely {
            about.warning = ["Nur am Namen erkannt. Schau nach, ob es wirklich zu „\(app)“ gehört.", about.warning].compactMap { $0 }.joined(separator: " ")
        }
        return about
    }
}

extension Explanation {
    // MARK: Aufräumen

    static func cleanup(_ kind: CleanupKind, url: URL, title: String) -> Explanation {
        let name = url.lastPathComponent
        switch kind {
        case .caches: return cache(name, title: title)
        case .logs: return log(name, title: title)
        case .temporary:
            return Explanation(what: "Etwas, das ein Programm nur kurz ablegen wollte. Seit mindestens einer Woche wurde daran nichts geändert.",
                               effect: "Meist merkst du nichts. Welches Programm es angelegt hat, lässt sich nicht sicher sagen.")
        case .installers:
            let what = switch url.pathExtension.lowercased() {
            case "dmg": "Ein Speicherabbild (DMG) in „Downloads“, meist zum Installieren eines Programms. Seit über zwei Wochen unverändert."
            case "xip": "Ein gepacktes Archiv von Apple in „Downloads“, meist Xcode. Seit über zwei Wochen unverändert."
            default: "Ein Installationspaket in „Downloads“. Seit über zwei Wochen unverändert."
            }
            return Explanation(what: what, effect: "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du die Datei wieder herunter.",
                               warning: url.pathExtension.lowercased() == "dmg" ? "Ein DMG kann auch eigene Dateien enthalten. Sieh im Zweifel hinein." : nil)
        case .partials:
            return Explanation(what: "Ein Download, der nie fertig wurde. Seit über einer Woche tut sich daran nichts.",
                               effect: "Die Datei ist unvollständig. Fortsetzen geht danach nicht mehr, der Download beginnt von vorn.")
        case .developer: return developer(url, title: title)
        }
    }

    private static func cache(_ name: String, title: String) -> Explanation {
        func browser(_ app: String) -> Explanation {
            Explanation(what: "Bilder, Skripte und Seitenteile, die \(app) beim Surfen gespeichert hat.",
                        effect: "Webseiten laden beim ersten Besuch etwas langsamer. Lesezeichen, Passwörter und Anmeldungen liegen woanders und bleiben.")
        }
        switch name {
        case "Google":
            var about = browser("Google Chrome")
            about.warning = "Auch Android Studio speichert hier, samt lokaler Änderungsgeschichte. Die käme nicht wieder."
            return about
        case "BraveSoftware", "Microsoft Edge", "Firefox": return browser(title)
        case "Mozilla":
            return Explanation(what: "Heruntergeladene Aktualisierungen von Firefox und anderen Mozilla-Programmen.",
                               effect: "Firefox und deine Daten bleiben. Eine wartende Aktualisierung wird neu geladen.")
        case "JetBrains":
            return Explanation(what: "Suchindizes und Zwischenstände der JetBrains-Programme, etwa IntelliJ, PyCharm oder WebStorm.",
                               effect: "Beim nächsten Öffnen werden Projekte neu eingelesen, das dauert bei großen Projekten. Deine Projektdateien bleiben.",
                               warning: "Die „Local History“ liegt auch hier. Ältere Zwischenstände deiner Dateien kämen nicht wieder.")
        case "Homebrew":
            return Explanation(what: "Heruntergeladene Pakete von Homebrew, die nach dem Installieren liegen blieben.",
                               effect: "Installierte Programme laufen weiter. Beim erneuten Installieren wird neu geladen.")
        case "pip":
            return Explanation(what: "Python-Pakete, die pip geladen oder gebaut hat.",
                               effect: "Installierte Pakete und Umgebungen bleiben. Die nächste Installation lädt neu.")
        case "Yarn":
            return Explanation(what: "Paketarchive, aus denen Yarn deine Projekte füllt.",
                               effect: "„node_modules“ in deinen Projekten bleibt. Die nächste Installation lädt neu und braucht Internet.")
        case "pnpm":
            return Explanation(what: "Paketlisten von pnpm und Werkzeuge, die du mit „pnpm dlx“ gestartet hast.",
                               effect: "Der Paketspeicher in „Library/pnpm“ und deine Projekte bleiben. Der nächste Aufruf fragt das Netz neu ab.")
        case "node-gyp":
            return Explanation(what: "Node.js-Bausteine, mit denen Pakete auf deinem Mac übersetzt werden.",
                               effect: "Fertige Pakete bleiben. Beim nächsten Übersetzen wird neu geladen.")
        case "ms-playwright":
            return Explanation(what: "Eigene Browser, die Playwright für automatische Tests geladen hat. Dein normaler Browser ist das nicht.",
                               effect: "Programme und Tests mit Playwright starten nicht mehr, bis du „npx playwright install“ ausführst.",
                               warning: "Kommt nicht von selbst zurück.")
        case "CocoaPods":
            return Explanation(what: "Heruntergeladene Bibliotheken für Xcode-Projekte.",
                               effect: "Der Ordner „Pods“ in deinen Projekten bleibt. „pod install“ lädt fehlendes neu.")
        case "go-build":
            return Explanation(what: "Zwischenergebnisse beim Übersetzen von Go-Programmen.",
                               effect: "Quelltext und fertige Programme bleiben. Der nächste Bau dauert einmal länger.")
        case "electron":
            return Explanation(what: "Heruntergeladene Electron-Fassungen für die Programmentwicklung.",
                               effect: "Installierte Programme bleiben. Beim nächsten Einrichten eines Projekts wird neu geladen.")
        case "electron-builder":
            return Explanation(what: "Hilfsprogramme, mit denen Electron-Programme verpackt werden.",
                               effect: "Deine Projekte bleiben. Beim nächsten Verpacken wird neu geladen.")
        case "typescript":
            return Explanation(what: "Typbeschreibungen, die dein Code-Editor für Vorschläge geladen hat.",
                               effect: "Dein Code bleibt. Vorschläge fehlen kurz, bis der Editor neu geladen hat.")
        default:
            if name.lowercased().hasSuffix(".shipit") {
                return Explanation(what: "Arbeitsordner der Update-Funktion, meist mit geladenen Aktualisierungen.",
                                   effect: "Das Programm und seine Daten bleiben. Eine wartende Aktualisierung wird neu geladen.")
            }
            return Explanation(what: "Der ganze Zwischenspeicher von „\(title)“: Dinge, die das Programm zum schnelleren Arbeiten aufhebt.",
                               effect: "Das Programm legt ihn neu an und startet einmal langsamer. Offline Gespeichertes musst du eventuell neu laden. Einstellungen liegen normalerweise woanders.")
        }
    }

    private static func log(_ name: String, title: String) -> Explanation {
        switch name {
        case "DiagnosticReports":
            Explanation(what: "Absturzberichte deiner Programme.",
                        effect: "Nichts funktioniert anders. Für den Support fehlen dann alte Berichte, neue entstehen beim nächsten Absturz.")
        case "CrashReporter":
            Explanation(what: "Aufzeichnungen der macOS-Absturzmeldung.",
                        effect: "Nichts funktioniert anders. Für die Fehlersuche fehlen dann ältere Angaben.")
        case "Homebrew":
            Explanation(what: "Mitschriften von Homebrew, vor allem zu Installationen.",
                        effect: "Installierte Programme bleiben. Nur alte Fehlermeldungen sind weg.")
        default:
            Explanation(what: "Textaufzeichnungen, in denen „\(title)“ festhält, was es getan hat.",
                        effect: "Das Programm läuft unverändert und schreibt bei Bedarf neu. Für die Fehlersuche fehlt dann, was früher war.")
        }
    }

    private static func developer(_ url: URL, title: String) -> Explanation {
        let path = url.path
        func ends(_ end: String) -> Bool { path.hasSuffix("/" + end) }
        if path.contains("/iOS DeviceSupport/") {
            return Explanation(what: "Daten, mit denen Xcode Programme auf einem Gerät mit genau dieser iOS-Version untersucht.",
                               effect: "Schließt du ein solches Gerät wieder an, holt Xcode sie neu. Das dauert einige Minuten.",
                               warning: "Ohne ein Gerät mit dieser Version kommen sie nicht wieder.")
        }
        if ends("DerivedData") {
            return Explanation(what: "Alles, was Xcode beim Bauen erzeugt: Zwischenergebnisse, Suchindex und Testberichte aller Projekte.",
                               effect: "Projekte und Archive bleiben. Der nächste Bau jedes Projekts dauert länger und lädt Swift-Pakete neu.")
        }
        if ends("CoreSimulator/Caches") {
            return Explanation(what: "Vorbereitete Systemdaten für den iPhone-Simulator.",
                               effect: "Simulatoren und die Apps darin bleiben. Der nächste Start dauert länger.")
        }
        if ends(".npm/_cacache") {
            return Explanation(what: "Pakete, die npm schon einmal geladen hat.",
                               effect: "„node_modules“ in deinen Projekten bleibt. Die nächste Installation lädt neu und braucht Internet.")
        }
        if ends(".gradle/caches") {
            return Explanation(what: "Bibliotheken und Bauergebnisse von Gradle, oft für Android- und Java-Projekte.",
                               effect: "Projekte bleiben. Der nächste Bau lädt alles neu, das können mehrere GB sein.")
        }
        if ends(".cargo/registry/cache") {
            return Explanation(what: "Gepackte Rust-Bibliotheken, die Cargo geladen hat.",
                               effect: "Projekte bleiben. Fehlende Bibliotheken lädt Cargo beim nächsten Bau neu.")
        }
        if ends(".cache/uv") {
            return Explanation(what: "Python-Pakete, die uv geladen und entpackt hat.",
                               effect: "Bestehende Umgebungen laufen in der Standardeinstellung weiter. Die nächste Installation lädt neu.",
                               warning: "Hast du uv auf symbolische Links umgestellt, gehen bestehende Umgebungen kaputt.")
        }
        if ends(".cache/deno") {
            return Explanation(what: "Module, die Deno geladen und übersetzt hat.",
                               effect: "Dein Code bleibt. Beim nächsten Start lädt Deno die Module neu.",
                               warning: "Was deine Skripte mit „localStorage“ gespeichert haben, liegt auch hier und käme nicht wieder.")
        }
        if ends(".cache/pre-commit") {
            return Explanation(what: "Prüfwerkzeuge, die pre-commit für deine Git-Projekte eingerichtet hat.",
                               effect: "Projekte bleiben. Beim nächsten Commit richtet pre-commit sie neu ein, das braucht Internet.")
        }
        if ends(".cache/pip") { return cache("pip", title: title) }
        if ends(".cache/yarn") { return cache("Yarn", title: title) }
        if ends(".cache/electron") { return cache("electron", title: title) }
        return Explanation(what: "Zwischenergebnisse und Downloads von \(title).", effect: "Wird beim nächsten Gebrauch neu geladen oder erzeugt.")
    }

    // MARK: Programme

    static func app(_ name: String) -> Explanation {
        Explanation(what: "Das Programm „\(name)“ selbst.",
                    effect: "Es lässt sich nicht mehr öffnen. Deine Dokumente bleiben, ebenso alle zugehörigen Dateien, die du nicht angehakt hast. Lizenz oder Abo kündigt das nicht.")
    }

    static func leftover(_ url: URL, app: String) -> Explanation {
        let folder = url.deletingLastPathComponent().lastPathComponent
        switch folder {
        case "Application Support":
            return Explanation(what: "Der Datenordner von „\(app)“: je nach Programm Datenbanken, Profile, Plug-ins oder Spielstände.",
                               effect: "Installierst du „\(app)“ neu, fängt es von vorn an.", warning: "Kann Inhalte enthalten, die es nur hier gibt.")
        case "Containers":
            return Explanation(what: "Der abgeschottete Bereich, in dem „\(app)“ alles ablegt: Einstellungen, Daten und manchmal Dokumente.",
                               effect: "Installierst du „\(app)“ neu, fängt es von vorn an.", warning: "Dokumente, die nur im Programm selbst liegen, gehen mit.")
        case "Group Containers":
            return Explanation(what: "Daten, die sich „\(app)“ mit Erweiterungen oder anderen Programmen des Herstellers teilt.",
                               effect: "Auch diese anderen Programme verlieren die Daten.", warning: "Behalte es, wenn du noch etwas vom selben Hersteller nutzt.")
        case "Application Scripts":
            return Explanation(what: "Ordner für Skripte, die „\(app)“ ausführen darf.",
                               effect: "Ohne das Programm haben sie keine Wirkung.", warning: "Selbst geschriebene Skripte darin gehen mit.")
        case "Caches":
            return Explanation(what: "Der Zwischenspeicher von „\(app)“.", effect: "Ohne das Programm wird er nicht gebraucht. Bei einer Neuinstallation entsteht er neu.")
        case "Logs":
            return Explanation(what: "Textaufzeichnungen von „\(app)“ zur Fehlersuche.", effect: "Kein Programm braucht sie zum Laufen.")
        case "Cookies", "HTTPStorages":
            return Explanation(what: "Cookies und Verbindungsdaten, die „\(app)“ aus dem Internet gespeichert hat.",
                               effect: "Nach einer Neuinstallation meldest du dich eventuell neu an. Dein normaler Browser ist nicht betroffen.")
        case "WebKit":
            return Explanation(what: "Daten von Webseiten, die „\(app)“ in eigenen Fenstern gezeigt hat.",
                               effect: "Nach einer Neuinstallation meldest du dich eventuell neu an. Safari ist nicht betroffen.")
        case "LaunchAgents":
            return Explanation(what: "Eine kleine Datei, die einen Hintergrunddienst von „\(app)“ beim Anmelden startet.",
                               effect: "Der Dienst startet ab der nächsten Anmeldung nicht mehr. Läuft er schon, dann bis zum Abmelden weiter.")
        case "Saved Application State":
            return Explanation(what: "Gemerkte Fenster von „\(app)“: Größe, Position und was zuletzt offen war.",
                               effect: "Bei einer Neuinstallation öffnen sich die Fenster wie beim ersten Mal.")
        default:
            return Explanation(what: "Die Einstellungen von „\(app)“\(folder == "ByHost" ? ", die nur auf diesem Mac gelten" : "").",
                               effect: "Nach einer Neuinstallation gelten wieder die Standardwerte.")
        }
    }

    static func orphan(owner: String, program: String?) -> Explanation {
        Explanation(what: "Eine kleine Datei, die beim Anmelden ein Programm von „\(owner)“ starten soll. Dieses Programm gibt es nicht mehr\(program.map { ": \($0)" } ?? "").",
                    effect: "macOS versucht den Start nicht länger. Sonst ändert sich nichts.")
    }

    // MARK: Persönliche Dateien

    static func file(_ url: URL, isInCloud: Bool, twin: String? = nil, isClone: Bool = false, companion: String? = nil) -> Explanation {
        let folder = url.deletingLastPathComponent().lastPathComponent, place = Places.finderNames[folder] ?? folder
        let cloud = isInCloud ? "Liegt in iCloud und verschwindet auf allen deinen Geräten." : nil
        if let twin {
            return Explanation(what: "Eine Kopie mit genau gleichem Inhalt wie „\(twin)“.",
                               effect: "Die andere Fassung bleibt. Kurz vor dem Entfernen wird noch einmal verglichen."
                                   + (isClone ? " Beide teilen sich den Speicher, es wird also kaum Platz frei." : ""), warning: cloud)
        }
        if let companion {
            return Explanation(what: "Ein Foto, das „\(companion)“ ähnlich sieht, aber nicht gleich ist.",
                               effect: "Genau diese Aufnahme ist weg, das andere Foto bleibt.", warning: cloud)
        }
        if SafetyPolicy.installerExtensions.contains(url.pathExtension.lowercased()) {
            return Explanation(what: "Eine Installationsdatei im Ordner „\(place)“.",
                               effect: "Schon installierte Programme bleiben. Zum erneuten Installieren lädst du sie wieder herunter.", warning: cloud)
        }
        let kind = switch FileKind.of(url.pathExtension) {
        case .video: "Ein Video"
        case .photo: "Ein Bild"
        case .music: "Eine Tonaufnahme oder ein Musikstück"
        case .document: "Ein Dokument"
        case .archive: "Ein Archiv, das viele Dateien enthalten kann,"
        case .other: "Eine Datei"
        }
        return Explanation(what: "\(kind) im Ordner „\(place)“. Kein Teil von macOS.",
                           effect: "Die Datei ist weg. Programme und Projekte, die sie verwenden, finden sie nicht mehr.",
                           warning: cloud ?? "Ob es eine weitere Kopie gibt, weiß Abu Cleaner nicht.")
    }

    // MARK: Papierkorb

    static func trash(_ url: URL, from origin: String?) -> Explanation {
        let isFolder = FileStamp(url: url)?.isDirectory == true
        return Explanation(what: "\(isFolder ? "Ein Ordner oder Programm" : "Eine Datei") in deinem Papierkorb." + (origin.map { " Lag vorher in \($0)." } ?? ""),
                           effect: "Wird sofort und endgültig gelöscht. Erst dadurch wird der Platz frei.",
                           warning: "Lässt sich nicht zurückholen.", isFinal: true)
    }
}

extension GuidedGroup.Kind {
    /// Für die Gruppe als Ganzes. Jeder Eintrag darin hat zusätzlich seine eigene Erklärung.
    var about: Explanation {
        switch self {
        case .caches: Explanation(what: "Ordner, in denen Programme Dinge zum schnelleren Arbeiten aufheben. Daten von laufenden Programmen fehlen hier.",
                                  effect: "Programme legen sie neu an und starten einmal langsamer. Klapp die Liste auf, um jeden Eintrag erklärt zu bekommen.")
        case .logs: Explanation(what: "Textaufzeichnungen von Programmen zur Fehlersuche.", effect: "Programme laufen unverändert. Alte Fehlermeldungen sind weg.")
        case .temporary: Explanation(what: "Dinge, die Programme nur kurz ablegen wollten. Seit mindestens einer Woche unverändert.", effect: "Meist merkst du nichts.")
        case .partials: Explanation(what: "Downloads, die nie fertig wurden.", effect: "Fortsetzen geht nicht mehr, sie beginnen von vorn.")
        case .developer: Explanation(what: "Zwischenergebnisse und Downloads von Entwicklerwerkzeugen wie Xcode oder npm.", effect: "Projekte bleiben. Der nächste Bau dauert länger und braucht oft Internet.")
        case .startup: Explanation(what: "Kleine Dateien, die beim Anmelden Programme starten sollen, die es nicht mehr gibt.", effect: "macOS versucht den Start nicht länger. Sonst ändert sich nichts.")
        case .installers: Explanation(what: "Installationsdateien in „Downloads“, seit über zwei Wochen unverändert.", effect: "Installierte Programme bleiben. Zum erneuten Installieren lädst du wieder herunter.")
        case .duplicates: Explanation(what: "Kopien mit genau gleichem Inhalt. Die Fassung, die bleibt, steht bei jeder Kopie.", effect: "Kurz vor dem Entfernen wird jede Kopie noch einmal verglichen.")
        case .trash: Explanation(what: "Alles, was schon in deinem Papierkorb liegt.", effect: "Wird sofort und endgültig gelöscht. Erst dadurch wird der Platz frei.", warning: "Lässt sich nicht zurückholen.", isFinal: true)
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
