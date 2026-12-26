import Foundation

struct TrashItem: Identifiable, Hashable, Sendable {
    let url: URL
    let bytes: Int64
    let stamp: FileStamp
    var id: URL { url }
}

struct TrashReport: Sendable {
    var deleted: Set<String> = []
    var bytes: Int64 = 0
    var failed = 0
    /// Nach einem Abbruch nicht mehr angefasst.
    var untouched = 0
}

/// Die einzige Stelle, an der endgültig gelöscht wird: genau die Objekte aus dem Papierkorb,
/// die vorher angezeigt und bestätigt wurden. Später Hinzugekommenes bleibt liegen.
struct TrashEmptier: Sendable {
    let places: Places

    /// `nil`, wenn macOS das Lesen des Papierkorbs nicht erlaubt.
    func contents() -> [TrashItem]? {
        guard FileStamp(url: places.trash) != nil else { return [] }
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: places.trash.path) else { return nil }
        return names.filter { $0 != ".DS_Store" }.compactMap { name in
            let url = places.trash.appending(path: name)
            return FileStamp(url: url).map { TrashItem(url: url, bytes: Walker.measure(url).bytes, stamp: $0) }
        }.sorted { $0.bytes > $1.bytes }
    }

    func delete(_ items: [TrashItem], meter: ScanMeter? = nil) -> TrashReport {
        var report = TrashReport()
        guard let trash = canonicalPath(places.trash.path) else { return report }
        for (index, item) in items.enumerated() {
            if Task.isCancelled { report.untouched = items.count - index; break }
            let parent = canonicalPath(item.url.deletingLastPathComponent().path)
            guard parent == trash, item.url.lastPathComponent != "..", FileStamp(url: item.url) == item.stamp,
                  (try? FileManager.default.removeItem(at: item.url)) != nil else { report.failed += 1; continue }
            report.deleted.insert(item.url.path)
            report.bytes += item.bytes
            let done = report.deleted.count
            meter?.update { $0.files = done }
        }
        return report
    }
}
