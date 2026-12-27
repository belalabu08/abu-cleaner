import Foundation

enum StorageCategory: String, CaseIterable, Identifiable, Sendable {
    case apps, documents, downloads, pictures, media, appData
    var id: String { rawValue }

    var title: String {
        switch self {
        case .apps: L("Apps", "Programme")
        case .documents: L("Documents & Desktop", "Dokumente & Schreibtisch")
        case .downloads: "Downloads"
        case .pictures: L("Pictures", "Bilder")
        case .media: L("Music & movies", "Musik & Filme")
        case .appData: L("App data", "App-Daten")
        }
    }

    func folders(in places: Places) -> [URL] {
        let home = places.home
        return switch self {
        case .apps: places.applicationFolders
        case .documents: [home.appending(path: "Documents"), home.appending(path: "Desktop")]
        case .downloads: [places.downloads]
        case .pictures: [home.appending(path: "Pictures")]
        case .media: [home.appending(path: "Music"), home.appending(path: "Movies")]
        case .appData: [places.library]
        }
    }
}

struct VolumeInfo: Sendable, Equatable {
    var total: Int64
    /// Freier Platz einschließlich dessen, was macOS bei Bedarf selbst freigibt.
    var available: Int64
    var used: Int64 { max(0, total - available) }

    /// `folder` ist nötig, wenn ein Ordner auf einem anderen Laufwerk liegt.
    static func read(for places: Places, at folder: URL? = nil) -> VolumeInfo? {
        // Die Demo hat ein kleines Laufwerk, damit die Verteilung sichtbar wird. „--frei 3“ füllt es bis auf 3 %.
        if places.isDemo { return demo(free: CommandLine.arguments.firstIndex(of: "--frei").flatMap { CommandLine.arguments.dropFirst($0 + 1).first }.flatMap(Double.init) ?? 34) }
        let keys: Set<URLResourceKey> = [
            .volumeTotalCapacityKey, .volumeAvailableCapacityForImportantUsageKey, .volumeAvailableCapacityKey,
        ]
        guard let values = try? (folder ?? places.home).resourceValues(forKeys: keys),
              let total = values.volumeTotalCapacity else { return nil }
        let important = values.volumeAvailableCapacityForImportantUsage ?? 0
        let plain = Int64(values.volumeAvailableCapacity ?? 0)
        return VolumeInfo(total: Int64(total), available: important > 0 ? important : plain)
    }

    /// Belegt sind immer 660 MB, nur die Größe des Laufwerks ändert sich.
    static func demo(free percent: Double) -> VolumeInfo {
        let used = 660_000_000.0, total = (used / (1 - min(99.9, max(0, percent)) / 100)).rounded()
        return VolumeInfo(total: Int64(total), available: Int64(total - used))
    }
}

enum DiskAccess {
    /// Prüft den Festplattenvollzugriff, ohne eine Systemabfrage auszulösen.
    static func isGranted(_ places: Places) -> Bool {
        if places.isDemo { return !CommandLine.arguments.contains("--ohne-zugriff") }
        return isGranted(probing: probes(places))
    }

    /// macOS nennt den Status nicht, deshalb zählt, ob sich etwas öffnen lässt, das nur der Vollzugriff freigibt.
    /// Es braucht mehrere Orte: Jeder davon kann fehlen oder mit einem macOS-Update umziehen. So gibt es die
    /// TCC-Datenbank im Benutzerordner unter macOS 27 nicht mehr, und „fehlt“ heißt nicht „verboten“.
    static func probes(_ places: Places) -> [String] {
        [places.home.appending(path: ".Trash").path] + ["Safari", "Messages", "Mail"].map { places.library.appending(path: $0).path }
            + ["/Library/Application Support/com.apple.TCC/TCC.db", "/Library/Preferences/com.apple.TimeMachine.plist",
               places.library.appending(path: "Application Support/com.apple.TCC/TCC.db").path]
    }

    /// Ein einziger lesbarer Ort genügt als Nachweis. Gelesen wird nichts, nur geöffnet und geschlossen.
    static func isGranted(probing paths: [String]) -> Bool {
        paths.contains { path in
            let descriptor = open(path, O_RDONLY | O_CLOEXEC)
            guard descriptor >= 0 else { return false }
            close(descriptor)
            return true
        }
    }

    /// Bereiche, deren bloßes Lesen ohne Vollzugriff eine Abfrage oder einen Fehler auslöst.
    static func guardedPaths(_ places: Places) -> Set<String> {
        let inLibrary = [
            "Containers", "Group Containers", "Daemon Containers", "Mail", "Messages", "Safari", "Calendars",
            "Reminders", "HomeKit", "Cookies", "Suggestions", "Biome", "IdentityServices", "Metadata/CoreSpotlight",
            "Application Support/com.apple.TCC", "Application Support/AddressBook", "Application Support/CallHistoryDB",
            "Application Support/MobileSync", "Application Support/CloudDocs", "Mobile Documents", "CloudStorage",
            "Accounts", "Sharing", "PersonalizationPortrait", "StatusKit", "DoNotDisturb", "Trial", "IntelligencePlatform",
        ].map { places.library.appending(path: $0).path }
        let inHome = ["Pictures/Photos Library.photoslibrary", "Pictures/Fotos-Mediathek.photoslibrary",
                      "Music/Music", "Movies/TV"].map { places.home.appending(path: $0).path }
        return Set(inLibrary + inHome)
    }
}
