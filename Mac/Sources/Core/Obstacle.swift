import Foundation

/// Warum macOS das Verschieben verweigert. Die Fehlermeldung von macOS ist in allen Fällen dieselbe („keine Rechte“),
/// die Lösung aber jedes Mal eine andere. Deshalb wird am Objekt selbst nachgesehen.
enum Obstacle: LocalizedError, Equatable {
    /// Gehört macOS oder einem anderen Benutzer, etwa Programme aus dem App Store oder von einem Installer.
    /// Dafür braucht es ein Administrator-Passwort. Die „App-Verwaltung“ ändert daran nichts.
    case owner
    /// Die „App-Verwaltung“ in den Systemeinstellungen ist für Abu Cleaner aus.
    case appManagement
    /// Der Festplattenvollzugriff fehlt.
    case fullAccess
    /// Im Finder als „Geschützt“ markiert.
    case locked
    /// Die Passwortabfrage des Finders wurde abgebrochen.
    case cancelled
    /// Abu Cleaner darf den Finder nicht beauftragen (Systemeinstellungen, „Automation“).
    case automation
    /// Der Finder hat nicht rechtzeitig geantwortet, etwa weil die Passwortabfrage offen blieb.
    case noAnswer
    case finder(Int)

    var reason: Phrase {
        switch self {
        case .owner: P("Belongs to macOS or another user. Removing it needs an administrator password, which Finder asks for.", "Gehört macOS oder einem anderen Benutzer. Zum Entfernen braucht es ein Administrator-Passwort, danach fragt der Finder.")
        case .appManagement: P("macOS is protecting this app. Turn on Abu Cleaner under “App Management”, then try again.", "macOS schützt dieses Programm. Schalte Abu Cleaner unter „App-Verwaltung“ ein und versuch es noch mal.")
        case .fullAccess: P("macOS doesn’t allow Abu Cleaner access here. Turn on “Full Disk Access”, then try again.", "macOS erlaubt Abu Cleaner den Zugriff hier nicht. Schalte „Festplattenvollzugriff“ ein und versuch es noch mal.")
        case .locked: P("Is locked. In Finder, choose “Get Info” and turn off “Locked”.", "Ist geschützt. Wähle im Finder „Informationen“ und schalte „Geschützt“ aus.")
        case .cancelled: P("The password prompt was cancelled, so nothing was moved.", "Die Passwortabfrage wurde abgebrochen, deshalb wurde nichts verschoben.")
        case .automation: P("Abu Cleaner isn’t allowed to ask Finder. Turn on “Finder” for Abu Cleaner under “Automation”, then try again.", "Abu Cleaner darf den Finder nicht beauftragen. Schalte unter „Automation“ bei Abu Cleaner den „Finder“ ein und versuch es noch mal.")
        case .noAnswer: P("Finder didn’t answer in time. Check in Finder whether it was moved.", "Der Finder hat nicht rechtzeitig geantwortet. Schau im Finder nach, ob es verschoben wurde.")
        case .finder(let code): P("Finder couldn’t move it either (error \(code)). Try it in Finder yourself.", "Auch der Finder konnte es nicht verschieben (Fehler \(code)). Versuch es im Finder von Hand.")
        }
    }
    var errorDescription: String? { reason.text }

    /// Kann ein neuer Versuch über den Finder helfen?
    var finderCanHelp: Bool { switch self { case .locked, .finder: false; default: true } }

    /// Der passende Bereich unter „Datenschutz & Sicherheit“.
    var settings: String? {
        switch self {
        case .appManagement: "Privacy_AppBundles"
        case .fullAccess: "Privacy_AllFiles"
        case .automation: "Privacy_Automation"
        default: nil
        }
    }

    static func of(_ url: URL, scope: RemovalScope) -> Obstacle {
        var info = stat()
        if lstat(url.path, &info) == 0, info.st_flags & UInt32(UF_IMMUTABLE | SF_IMMUTABLE) != 0 { return .locked }
        if belongsToOthers(url) { return .owner }
        return scope == .app ? .appManagement : .fullAccess
    }

    /// Ein Ordner lässt sich nur dann woandershin verschieben, wenn man in ihn selbst und in den Ordner darüber schreiben darf.
    /// Nur EACCES zählt: So antwortet die Rechteprüfung des Dateisystems, Freigaben von macOS melden sich mit EPERM.
    static func belongsToOthers(_ url: URL) -> Bool {
        func isDenied(_ path: String) -> Bool { access(path, W_OK) != 0 && errno == EACCES }
        return isDenied(url.deletingLastPathComponent().path) || FileStamp(url: url)?.isDirectory == true && isDenied(url.path)
    }

    static func isDenied(_ error: Error) -> Bool {
        let problem = error as NSError
        return [problem, problem.userInfo[NSUnderlyingErrorKey] as? NSError].compactMap { $0 }.contains {
            ($0.domain == NSCocoaErrorDomain && [NSFileWriteNoPermissionError, NSFileReadNoPermissionError].contains($0.code))
                || ($0.domain == NSPOSIXErrorDomain && [Int(EPERM), Int(EACCES)].contains($0.code))
        }
    }
}
