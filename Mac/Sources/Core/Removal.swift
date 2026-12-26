import Foundation
import os

struct RemovalItem: Identifiable, Hashable, Sendable {
    let url: URL
    let title: String
    let bytes: Int64
    let scope: RemovalScope
    let stamp: FileStamp
    var note: String?
    /// Bei Duplikaten: die Kopie, die bleibt und noch identisch sein muss.
    var twin: URL?
    /// Bei ähnlichen Fotos: ein Bild der Gruppe, das bleibt und noch da sein muss.
    var companion: URL?
    var risk: Risk = .medium
    /// Nur zur Anzeige. Entscheidet nie darüber, was entfernt wird.
    var about: Explanation?
    var id: URL { url }
}

/// Verschiebt etwas in den Papierkorb. Endgültig gelöscht wird nur beim ausdrücklichen Leeren (`TrashEmptier`).
protocol Trasher: Sendable {
    func trash(_ url: URL) throws -> URL
}

struct SystemTrasher: Trasher {
    func trash(_ url: URL) throws -> URL {
        var result: NSURL?
        try FileManager.default.trashItem(at: url, resultingItemURL: &result)
        return (result as URL?) ?? url
    }
}

/// Papierkorb des Demo-Modus und der Tests.
struct FolderTrasher: Trasher {
    let folder: URL
    func trash(_ url: URL) throws -> URL {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        var target = folder.appending(path: url.lastPathComponent)
        var counter = 2
        while FileManager.default.fileExists(atPath: target.path) {
            let base = url.deletingPathExtension().lastPathComponent
            let ext = url.pathExtension.isEmpty ? "" : "." + url.pathExtension
            target = folder.appending(path: "\(base) \(counter)\(ext)")
            counter += 1
        }
        try FileManager.default.moveItem(at: url, to: target)
        return target
    }
}

struct HistoryEntry: Codable, Identifiable, Hashable, Sendable {
    var id = UUID()
    var date: Date
    var title: String
    var originalPath: String
    var trashPath: String
    var bytes: Int64
    var stamp: FileStamp
    var restoredAt: Date?
    /// Alle Aktionen zwischen Start und Ende der App bilden eine Sitzung.
    var session: UUID?
    var emptiedAt: Date?

    var canRestore: Bool { restoredAt == nil && emptiedAt == nil }
}

/// Kurzer Bericht über alles, was in einer Sitzung aufgeräumt wurde.
struct SessionReport: Identifiable, Sendable {
    let id: String
    let date: Date
    let entries: [HistoryEntry]
    var moved: Int64 { entries.filter { $0.restoredAt == nil }.reduce(0) { $0 + $1.bytes } }
    var restored: Int { entries.count { $0.restoredAt != nil } }
    var freed: Int64 { entries.filter { $0.emptiedAt != nil }.reduce(0) { $0 + $1.bytes } }

    static func group(_ entries: [HistoryEntry]) -> [SessionReport] {
        var order: [String] = [], groups: [String: [HistoryEntry]] = [:]
        for entry in entries {
            // Einträge aus älteren Versionen kennen keine Sitzung und werden nach Tag gebündelt.
            let key = entry.session?.uuidString ?? "tag-\(Int(entry.date.timeIntervalSince1970 / 86_400))"
            if groups[key] == nil { order.append(key) }
            groups[key, default: []].append(entry)
        }
        return order.map { SessionReport(id: $0, date: groups[$0]!.map(\.date).min()!, entries: groups[$0]!) }
    }
}

/// Verlauf aller entfernten Objekte, lokal gespeichert.
final class HistoryStore: Sendable {
    private let file: URL
    private let state: OSAllocatedUnfairLock<[HistoryEntry]>
    static let limit = 2_000

    init(places: Places) {
        file = places.support.appending(path: "verlauf.json")
        let loaded: [HistoryEntry]
        if let data = try? Data(contentsOf: file) {
            if let entries = try? JSONDecoder().decode([HistoryEntry].self, from: data) { loaded = entries }
            else {
                // Beschädigten Verlauf aufheben statt überschreiben.
                try? FileManager.default.moveItem(at: file, to: file.appendingPathExtension("beschaedigt-\(Int(Date().timeIntervalSince1970))"))
                loaded = []
            }
        } else { loaded = [] }
        state = OSAllocatedUnfairLock(initialState: loaded)
    }

    var entries: [HistoryEntry] { state.withLock { $0 } }

    func add(_ entry: HistoryEntry) throws {
        let all = state.withLock { list -> [HistoryEntry] in
            list.insert(entry, at: 0)
            if list.count > Self.limit { list.removeLast(list.count - Self.limit) }
            return list
        }
        try save(all)
    }

    func markRestored(_ id: UUID, at date: Date) throws {
        let all = state.withLock { list -> [HistoryEntry] in
            if let index = list.firstIndex(where: { $0.id == id }) { list[index].restoredAt = date }
            return list
        }
        try save(all)
    }

    func markEmptied(_ paths: Set<String>, at date: Date) throws {
        let all = state.withLock { list -> [HistoryEntry] in
            for index in list.indices where list[index].canRestore && paths.contains(list[index].trashPath) { list[index].emptiedAt = date }
            return list
        }
        try save(all)
    }

    private func save(_ entries: [HistoryEntry]) throws {
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONEncoder().encode(entries).write(to: file, options: .atomic)
    }
}

struct RemovalFailure: Identifiable, Sendable {
    let item: RemovalItem
    let message: String
    /// macOS verlangt hier eine Freigabe, die der Finder einholen kann.
    let needsPermission: Bool
    var id: URL { item.url }
}

struct RemovalReport: Sendable {
    var removed: [HistoryEntry] = []
    var failed: [RemovalFailure] = []
    var historyProblem = false
    /// Nach einem Abbruch nicht mehr angefasst.
    var untouched = 0
    var bytes: Int64 { removed.reduce(0) { $0 + $1.bytes } }
}

enum RestoreProblem: LocalizedError {
    case gone, occupied, replaced
    var errorDescription: String? {
        switch self {
        case .gone: "Das Objekt liegt nicht mehr im Papierkorb, oder Abu Cleaner darf ihn nicht lesen. Schau im Finder nach."
        case .occupied: "Am ursprünglichen Ort liegt inzwischen etwas mit demselben Namen. Es wurde nichts überschrieben."
        case .replaced: "Im Papierkorb liegt unter diesem Namen inzwischen etwas anderes. Bitte im Finder prüfen."
        }
    }
}

struct RemovalService: Sendable {
    let policy: SafetyPolicy
    let trasher: any Trasher
    let history: HistoryStore
    var session = UUID()

    func remove(_ items: [RemovalItem], progress: (@Sendable (Int) -> Void)? = nil) -> RemovalReport {
        var report = RemovalReport()
        let doomed = Set(items.map(\.url))
        // Programme zuerst: Bleibt eines liegen, dürfen seine Einstellungen nicht verschwinden.
        let ordered = items.filter { $0.scope == .app } + items.filter { $0.scope != .app }
        for (index, item) in ordered.enumerated() {
            // Abbruch wirkt zwischen zwei Objekten, nie mitten in einem.
            if Task.isCancelled { report.untouched = ordered.count - index; break }
            progress?(index)
            if item.scope == .leftover, let blocked = report.failed.first(where: { $0.item.scope == .app }) {
                report.failed.append(Self.skipped(item, because: blocked))
                continue
            }
            do {
                try verify(item, doomed: doomed)
                let destination = try trasher.trash(item.url)
                record(item, at: destination, in: &report)
            } catch {
                report.failed.append(Self.failure(item, error))
            }
        }
        if report.untouched == 0 { progress?(items.count) }
        return report
    }

    /// Alle Prüfungen unmittelbar vor dem Verschieben.
    func verify(_ item: RemovalItem, doomed: Set<URL> = []) throws {
        try policy.check(item.url, scope: item.scope)
        guard FileStamp(url: item.url) == item.stamp else { throw Refusal.changed }
        if let twin = item.twin {
            guard twin != item.url, !doomed.contains(twin),
                  let twinStamp = FileStamp(url: twin), !twinStamp.isSameObject(as: item.stamp),
                  ContentHash.identical(twin, item.url) else { throw Refusal.twinMissing }
        }
        if let companion = item.companion {
            guard companion != item.url, !doomed.contains(companion), let stamp = FileStamp(url: companion),
                  !stamp.isSameObject(as: item.stamp) else { throw Refusal.companionMissing }
        }
    }

    func record(_ item: RemovalItem, at destination: URL, in report: inout RemovalReport) {
        let entry = HistoryEntry(date: Date(), title: item.title, originalPath: item.url.path,
                                 trashPath: destination.path, bytes: item.bytes, stamp: item.stamp, session: session)
        report.removed.append(entry)
        do { try history.add(entry) } catch { report.historyProblem = true }
    }

    func restore(_ entry: HistoryEntry) throws {
        let source = URL(filePath: entry.trashPath), target = URL(filePath: entry.originalPath)
        guard let current = FileStamp(url: source) else { throw RestoreProblem.gone }
        guard current.inode == entry.stamp.inode, current.isDirectory == entry.stamp.isDirectory else { throw RestoreProblem.replaced }
        guard FileStamp(url: target) == nil else { throw RestoreProblem.occupied }
        try FileManager.default.createDirectory(at: target.deletingLastPathComponent(), withIntermediateDirectories: true)
        try FileManager.default.moveItem(at: source, to: target)
        try? history.markRestored(entry.id, at: Date())
    }

    static func skipped(_ item: RemovalItem, because app: RemovalFailure) -> RemovalFailure {
        RemovalFailure(item: item, message: "Blieb liegen, weil „\(app.item.title)“ nicht entfernt werden konnte.",
                       needsPermission: app.needsPermission)
    }

    static func failure(_ item: RemovalItem, _ error: Error) -> RemovalFailure {
        if let refusal = error as? Refusal {
            return RemovalFailure(item: item, message: refusal.localizedDescription, needsPermission: false)
        }
        let problem = error as NSError
        let underlying = problem.userInfo[NSUnderlyingErrorKey] as? NSError
        let codes = [problem, underlying].compactMap { $0 }
        let denied = codes.contains {
            ($0.domain == NSCocoaErrorDomain && [NSFileWriteNoPermissionError, NSFileReadNoPermissionError].contains($0.code))
                || ($0.domain == NSPOSIXErrorDomain && [Int(EPERM), Int(EACCES)].contains($0.code))
        }
        let message: String
        if denied { message = "macOS erlaubt Abu Cleaner den Zugriff hier nicht." }
        else if codes.contains(where: { $0.domain == NSCocoaErrorDomain && $0.code == NSFeatureUnsupportedError }) {
            message = "Dieses Laufwerk hat keinen Papierkorb. Abu Cleaner löscht nichts endgültig, deshalb bleibt es liegen."
        } else { message = problem.localizedDescription }
        return RemovalFailure(item: item, message: message, needsPermission: denied)
    }
}
