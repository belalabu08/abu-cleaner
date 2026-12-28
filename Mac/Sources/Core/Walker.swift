import Foundation
import os

/// Fortschritt eines laufenden Scans. Die Oberfläche liest ihn regelmäßig ab.
final class ScanMeter: Sendable {
    struct Snapshot: Sendable {
        var files = 0
        var bytes: Int64 = 0
        var location = ""
        var phase: Phrase?
        var fraction: Double?
    }
    private let state = OSAllocatedUnfairLock(initialState: Snapshot())
    var snapshot: Snapshot { state.withLock { $0 } }
    func update(_ change: @Sendable (inout Snapshot) -> Void) { state.withLock { change(&$0) } }
}

/// Liest Ordnerbäume, ohne symbolischen Links oder anderen Laufwerken zu folgen
/// und ohne nur in der Cloud liegende Inhalte herunterzuladen.
enum Walker {
    static let datalessFlag: UInt32 = 0x4000_0000 // SF_DATALESS

    struct Entry {
        fileprivate let node: UnsafeMutablePointer<FTSENT>
        var info: stat { node.pointee.fts_statp.pointee }
        var isDirectory: Bool { Int32(node.pointee.fts_info) == FTS_D }
        var level: Int { Int(node.pointee.fts_level) }
        var path: String { String(cString: node.pointee.fts_path) }
        var name: String { (path as NSString).lastPathComponent }
        var isHidden: Bool { name.hasPrefix(".") || info.st_flags & UInt32(UF_HIDDEN) != 0 }
        var allocated: Int64 { Int64(info.st_blocks) * 512 }
    }
    enum Step { case proceed, skip }

    struct Result: Sendable {
        var unreadable = 0
        /// Ordner, deren Inhalt nur in der Cloud bekannt ist.
        var unlisted = 0
        var cancelled = false
    }

    @discardableResult
    static func walk(_ root: URL, leave: (Entry) -> Void = { _ in }, visit: (Entry) -> Step) -> Result {
        var result = Result()
        guard let rootPath = strdup(root.path) else { return result }
        defer { free(rootPath) }
        var arguments: [UnsafeMutablePointer<CChar>?] = [rootPath, nil]
        guard let stream = fts_open(&arguments, FTS_PHYSICAL | FTS_NOCHDIR | FTS_XDEV, nil) else {
            result.unreadable = 1
            return result
        }
        defer { fts_close(stream) }

        var counter = 0
        while let node = fts_read(stream) {
            counter += 1
            if counter % 256 == 0, Task.isCancelled {
                result.cancelled = true
                break
            }
            switch Int32(node.pointee.fts_info) {
            case FTS_D:
                let entry = Entry(node: node)
                let isUnlisted = entry.info.st_flags & datalessFlag != 0
                if isUnlisted { result.unlisted += 1 }
                if isUnlisted || visit(entry) == .skip {
                    node.pointee.fts_number = 1 // merkt sich: nie betreten, also auch nicht verlassen
                    fts_set(stream, node, FTS_SKIP)
                }
            case FTS_DP:
                if node.pointee.fts_number == 0 { leave(Entry(node: node)) }
            case FTS_F:
                _ = visit(Entry(node: node))
            case FTS_DNR:
                // Betreten, aber nicht lesbar: fts meldet dafür kein eigenes Verlassen.
                result.unreadable += 1
                leave(Entry(node: node))
            case FTS_ERR, FTS_NS:
                result.unreadable += 1
            default:
                break
            }
        }
        return result
    }

    struct Measure: Sendable {
        var bytes: Int64 = 0
        var files = 0
        var unreadable = 0
    }

    /// Tatsächlich belegter Platz. Harte Links zählen nur einmal.
    static func measure(_ url: URL, excluding: Set<String> = [], meter: ScanMeter? = nil) -> Measure {
        var total = Measure()
        var linked = Set<UInt64>()
        var pendingFiles = 0
        var pendingBytes: Int64 = 0
        func flush(_ location: String) {
            let files = pendingFiles, bytes = pendingBytes
            meter?.update { $0.files += files; $0.bytes += bytes; $0.location = location }
            pendingFiles = 0
            pendingBytes = 0
        }
        let result = walk(url) { entry in
            if entry.isDirectory {
                return !excluding.isEmpty && excluding.contains(entry.path) ? .skip : .proceed
            }
            let info = entry.info
            if info.st_nlink > 1, !linked.insert(UInt64(info.st_ino)).inserted { return .proceed }
            total.bytes += entry.allocated
            total.files += 1
            pendingFiles += 1
            pendingBytes += entry.allocated
            if pendingFiles >= 500 { flush((entry.path as NSString).deletingLastPathComponent) }
            return .proceed
        }
        flush(url.path)
        total.unreadable = result.unreadable
        return total
    }
}

/// Führt blockierende Arbeit im Hintergrund aus und reicht einen Abbruch weiter.
func inBackground<T: Sendable>(_ work: @escaping @Sendable () async throws -> T) async throws -> T {
    let task = Task.detached(priority: .userInitiated) {
        let value = try await work()
        try Task.checkCancellation()
        return value
    }
    return try await withTaskCancellationHandler { try await task.value } onCancel: { task.cancel() }
}

func directChildren(of folder: URL) -> [URL] {
    let names = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
    return names.sorted().map { folder.appending(path: $0) }
}
