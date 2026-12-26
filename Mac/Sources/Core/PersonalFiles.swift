import Foundation

struct FoundFile: Identifiable, Hashable, Sendable {
    let url: URL
    let bytes: Int64
    let modified: Date
    let stamp: FileStamp
    /// Liegt in iCloud Drive: Entfernen wirkt auf allen Geräten.
    let isInCloud: Bool
    var id: URL { url }

    init(url: URL, info: stat) {
        self.url = url
        bytes = Int64(info.st_blocks) * 512
        modified = Date(timeIntervalSince1970: Double(info.st_mtimespec.tv_sec))
        stamp = FileStamp(info)
        isInCloud = PersonalFileFinder.isInCloud(url)
    }
}

/// Gemeinsame Regeln für die Suche in persönlichen Ordnern.
struct PersonalFileFinder: Sendable {
    let places: Places

    /// Ruft `found` für jede gewöhnliche, lokal vorhandene Datei auf. Versteckte Ordner,
    /// `~/Library`, Mediatheken und Pakete werden als Ganzes übersprungen.
    func files(in root: URL, minimumBytes: Int64, skipping folders: Set<String> = [], meter: ScanMeter,
               found: (URL, stat) -> Void) throws -> Int {
        try SafetyPolicy(places: places).checkSearchFolder(root)
        let real = URL(filePath: canonicalPath(root.path) ?? root.path)
        let library = canonicalPath(places.library.path) ?? places.library.path
        var pending = 0
        let result = Walker.walk(real) { entry in
            if entry.level > 0, entry.isHidden { return .skip }
            if entry.isDirectory {
                let path = entry.path
                if path == library || folders.contains(entry.name) { return .skip }
                if entry.level > 0, SafetyPolicy.isPackage(URL(filePath: path)) { return .skip }
                return .proceed
            }
            pending += 1
            if pending >= 200 {
                let count = pending, location = (entry.path as NSString).deletingLastPathComponent
                meter.update { $0.files += count; $0.location = location }
                pending = 0
            }
            let info = entry.info
            if info.st_flags & Walker.datalessFlag == 0, Int64(info.st_size) >= minimumBytes {
                found(URL(filePath: entry.path), info)
            }
            return .proceed
        }
        let rest = pending
        meter.update { $0.files += rest }
        try Task.checkCancellation()
        return result.unreadable
    }

    static func isInCloud(_ url: URL) -> Bool {
        (try? url.resourceValues(forKeys: [.isUbiquitousItemKey]).isUbiquitousItem) ?? false
    }
}
