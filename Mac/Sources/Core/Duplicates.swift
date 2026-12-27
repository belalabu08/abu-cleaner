import CryptoKit
import Foundation

struct DuplicateGroup: Identifiable, Sendable {
    let id: String
    let bytesEach: Int64
    var files: [FoundFile]
    /// Dateien, die sich den Speicher schon mit einer anderen Kopie teilen (APFS-Klone).
    var clones: Set<URL>
    /// Vorschlag, welche Kopie bleiben soll.
    var suggestedKeeper: URL

    /// Was das Entfernen dieser Dateien wirklich freigibt.
    func savings(removing selection: Set<URL>) -> Int64 {
        files.filter { selection.contains($0.url) && !clones.contains($0.url) }.reduce(0) { $0 + $1.bytes }
    }
}

struct DuplicateResult: Sendable {
    var groups: [DuplicateGroup] = []
    var unreadable = 0
}

struct DuplicateScanner: Sendable {
    let places: Places
    /// Ordner aus Softwareprojekten: Kopien darin sind gewollt.
    static let skippedFolders: Set<String> = ["node_modules", "Pods", "DerivedData", "venv", "site-packages"]

    func scan(root: URL, minimumBytes: Int64, meter: ScanMeter) throws -> DuplicateResult {
        meter.update { $0.phase = P("Listing files", "Dateien erfassen") }
        var bySize: [Int64: [(URL, stat)]] = [:]
        var seen = Set<String>()
        var unreadable = try PersonalFileFinder(places: places)
            .files(in: root, minimumBytes: max(1, minimumBytes), skipping: Self.skippedFolders, meter: meter) { url, info in
                // Harte Links sind dieselbe Datei, keine Kopie.
                if info.st_nlink > 1, !seen.insert("\(info.st_dev)-\(info.st_ino)").inserted { return }
                bySize[Int64(info.st_size), default: []].append((url, info))
            }

        let candidates = bySize.filter { $0.value.count > 1 }.sorted { $0.key > $1.key }
        let total = candidates.reduce(Int64(0)) { $0 + $1.key * Int64($1.value.count) }
        var done: Int64 = 0
        meter.update { $0.phase = P("Comparing contents", "Inhalte vergleichen"); $0.fraction = 0 }

        var groups: [DuplicateGroup] = []
        for (size, files) in candidates {
            var byEdges: [String: [(URL, stat)]] = [:]
            for file in files {
                try Task.checkCancellation()
                if let hash = ContentHash.edges(of: file.0, size: size) { byEdges[hash, default: []].append(file) }
                else { unreadable += 1 }
            }
            for alike in byEdges.values where alike.count > 1 {
                var byContent: [String: [(URL, stat)]] = [:]
                for file in alike {
                    let location = file.0.path
                    meter.update { $0.location = location }
                    if let hash = try ContentHash.full(of: file.0) { byContent[hash, default: []].append(file) }
                    else { unreadable += 1 }
                }
                for (hash, same) in byContent where same.count > 1 { groups.append(Self.group(hash, size, same)) }
            }
            done += size * Int64(files.count)
            let fraction = total > 0 ? Double(done) / Double(total) : 1
            meter.update { $0.fraction = fraction }
        }
        groups.sort { $0.bytesEach * Int64($0.files.count - 1) > $1.bytesEach * Int64($1.files.count - 1) }
        return DuplicateResult(groups: groups, unreadable: unreadable)
    }

    private static func group(_ hash: String, _ size: Int64, _ entries: [(URL, stat)]) -> DuplicateGroup {
        let files = entries.map { FoundFile(url: $0.0, info: $0.1) }.sorted { a, b in
            let left = keepScore(a), right = keepScore(b)
            if left != right { return left > right }
            if a.modified != b.modified { return a.modified < b.modified }
            return a.url.path < b.url.path
        }
        // Klone teilen sich denselben Datenstrom; nur das letzte Exemplar gibt Platz frei.
        var streams: [UInt64: Int] = [:]
        let identifiers = files.map { cloneIdentifier(of: $0.url) }
        for case let id? in identifiers { streams[id, default: 0] += 1 }
        let clones = zip(files, identifiers).compactMap { file, id in
            id.flatMap { streams[$0, default: 0] > 1 ? file.url : nil }
        }
        return DuplicateGroup(id: hash, bytesEach: size, files: files, clones: Set(clones),
                              suggestedKeeper: files[0].url)
    }

    /// Je höher, desto eher ist es das Original.
    private static func keepScore(_ file: FoundFile) -> Int {
        let path = file.url.path.lowercased()
        let name = file.url.deletingPathExtension().lastPathComponent.lowercased()
        var score = 0
        if path.contains("/downloads/") { score -= 2 }
        if path.contains("/desktop/") { score -= 1 }
        if name.contains("kopie") || name.contains("copy") || name.range(of: #"\(\d+\)$| \d$"#, options: .regularExpression) != nil {
            score -= 3
        }
        return score
    }

    /// Kennung des APFS-Datenstroms. Gleiche Kennung heißt: gemeinsamer Speicher.
    static func cloneIdentifier(of url: URL) -> UInt64? {
        var request = attrlist()
        request.bitmapcount = UInt16(ATTR_BIT_MAP_COUNT)
        request.forkattr = 0x0000_0100 // ATTR_CMNEXT_CLONEID
        var buffer = [UInt8](repeating: 0, count: 32)
        let status = getattrlist(url.path, &request, &buffer, buffer.count, 0x0000_0020) // FSOPT_ATTR_CMN_EXTENDED
        guard status == 0 else { return nil }
        let id = buffer.withUnsafeBytes { $0.loadUnaligned(fromByteOffset: 4, as: UInt64.self) }
        return id == 0 ? nil : id
    }
}

enum ContentHash {
    private static let chunk = 1 << 20

    static func edges(of url: URL, size: Int64) -> String? {
        guard let handle = try? FileHandle(forReadingFrom: url) else { return nil }
        defer { try? handle.close() }
        var hasher = SHA256()
        guard let head = try? handle.read(upToCount: 65_536) else { return nil }
        hasher.update(data: head)
        if size > 131_072 {
            guard (try? handle.seek(toOffset: UInt64(size) - 65_536)) != nil,
                  let tail = try? handle.read(upToCount: 65_536) else { return nil }
            hasher.update(data: tail)
        }
        return hex(hasher.finalize())
    }

    static func full(of url: URL) throws -> String? {
        guard let handle = try? FileHandle(forReadingFrom: url) else { return nil }
        defer { try? handle.close() }
        _ = fcntl(handle.fileDescriptor, F_NOCACHE, 1)
        var hasher = SHA256()
        do {
            while try autoreleasepool(invoking: {
                guard let data = try handle.read(upToCount: chunk), !data.isEmpty else { return false }
                hasher.update(data: data)
                return true
            }) { try Task.checkCancellation() }
        } catch is CancellationError { throw CancellationError() } catch { return nil }
        return hex(hasher.finalize())
    }

    /// Vergleicht Byte für Byte, unmittelbar bevor eine Kopie entfernt wird.
    static func identical(_ first: URL, _ second: URL) -> Bool {
        guard let a = try? FileHandle(forReadingFrom: first), let b = try? FileHandle(forReadingFrom: second) else { return false }
        defer { try? a.close(); try? b.close() }
        while true {
            let step: Bool? = autoreleasepool {
                guard let left = try? a.read(upToCount: chunk) ?? Data(),
                      let right = try? b.read(upToCount: chunk) ?? Data(), left == right else { return nil }
                return !left.isEmpty
            }
            guard let more = step else { return false }
            if !more { return true }
        }
    }

    private static func hex(_ digest: SHA256.Digest) -> String { digest.map { String(format: "%02x", $0) }.joined() }
}
