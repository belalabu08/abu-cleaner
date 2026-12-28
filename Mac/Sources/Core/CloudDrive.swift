import Foundation

/// Eine Datei in iCloud Drive.
struct CloudFile: Identifiable, Hashable, Sendable {
    let url: URL
    /// Größe in iCloud, auch wenn auf dem Mac nichts davon liegt.
    let bytes: Int64
    /// Was die Datei gerade auf diesem Mac belegt.
    var localBytes: Int64
    let modified: Date
    let stamp: FileStamp
    /// Der Inhalt liegt (auch) auf diesem Mac.
    var isLocal: Bool
    let isUploaded: Bool
    let isShared: Bool
    var id: URL { url }
    var kind: FileKind { .of(url.pathExtension) }
    /// Nur was schon sicher in iCloud liegt, darf den Mac verlassen.
    var canOffload: Bool { isLocal && isUploaded }
}

struct CloudListing: Sendable {
    enum Access: Sendable { case ok, off, denied }
    var access = Access.ok
    var files: [CloudFile] = []
    /// Kleinere Dateien stehen nicht einzeln in der Liste.
    var small = 0
    var smallBytes: Int64 = 0
    /// Ordner, deren Inhalt auf diesem Mac nicht bekannt oder nicht lesbar ist, und Pakete wie Mediatheken.
    var skippedFolders = 0
    /// Gehören anderen und belegen deren Speicher.
    var foreign = 0
}

/// Was iCloud über eine einzelne Datei weiß.
struct CloudState: Sendable {
    var isInCloud = true
    var isLocal = true
    var isUploaded = true
    var isShared = false
    var isMine = true
}

protocol CloudProbe: Sendable {
    func state(of url: URL, info: stat) -> CloudState
    /// Entfernt nur die Fassung auf diesem Mac.
    func offload(_ url: URL) throws
}

struct SystemCloudProbe: CloudProbe {
    func state(of url: URL, info: stat) -> CloudState {
        let keys: Set<URLResourceKey> = [.isUbiquitousItemKey, .ubiquitousItemIsUploadedKey, .ubiquitousItemIsSharedKey, .ubiquitousSharedItemCurrentUserRoleKey]
        let values = try? url.resourceValues(forKeys: keys)
        return CloudState(isInCloud: values?.isUbiquitousItem ?? false, isLocal: info.st_flags & Walker.datalessFlag == 0, isUploaded: values?.ubiquitousItemIsUploaded ?? false,
                          isShared: values?.ubiquitousItemIsShared ?? false, isMine: values?.ubiquitousSharedItemCurrentUserRole != .participant)
    }
    func offload(_ url: URL) throws { try FileManager.default.evictUbiquitousItem(at: url) }
}

/// Für Demo und Tests: Eine Datei ohne belegten Platz gilt als „nur in iCloud“, der Name verrät den Rest.
struct SampleCloudProbe: CloudProbe {
    func state(of url: URL, info: stat) -> CloudState {
        CloudState(isInCloud: url.path.contains("/Mobile Documents/"), isLocal: info.st_blocks > 0, isUploaded: !url.path.contains("not uploaded"),
                   isShared: url.path.contains("/Shared"), isMine: !url.path.contains("/Shared with me"))
    }
    func offload(_ url: URL) throws {
        guard let old = FileStamp(url: url) else { throw Refusal.missing }
        let handle = try FileHandle(forWritingTo: url)
        defer { try? handle.close() }
        try handle.truncate(atOffset: 0)
        try handle.truncate(atOffset: UInt64(old.size))
        try? FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSince1970: old.modified)], ofItemAtPath: url.path)
    }
}

struct OffloadReport: Sendable {
    var done: Set<URL> = []
    var bytes: Int64 = 0
    var failed: [(name: String, reason: Phrase)] = []
}

/// Liest iCloud Drive, ohne etwas herunterzuladen.
struct CloudDrive: Sendable {
    let places: Places
    let probe: any CloudProbe
    static let minimumBytes: Int64 = 1_000_000

    static func containers(_ home: URL) -> URL { home.appending(path: "Library/Mobile Documents") }
    static func main(_ home: URL) -> URL { containers(home).appending(path: "com~apple~CloudDocs") }
    /// Nur Ordner, in denen Apples Programme Dokumente ablegen. Fremde Programme könnten ohne ihre Dateien nicht mehr laufen.
    static let documentContainers = ["com~apple~Pages": "Pages", "com~apple~Numbers": "Numbers", "com~apple~Keynote": "Keynote", "com~apple~Preview": "Preview", "com~apple~TextEdit": "TextEdit",
                                     "com~apple~QuickTimePlayerX": "QuickTime Player"]
    /// Ordner in iCloud und ihr Name im Finder.
    static let names = ["com~apple~CloudDocs": "iCloud Drive"].merging(documentContainers.map { ("\($0)/Documents", $1) }) { a, _ in a }

    func scan(meter: ScanMeter) throws -> CloudListing {
        var listing = CloudListing()
        let drive = Self.main(places.home)
        guard FileStamp(url: drive) != nil else { listing.access = .off; return listing }
        // Hier fragt macOS beim ersten Mal nach dem Zugriff.
        guard (try? FileManager.default.contentsOfDirectory(atPath: drive.path)) != nil else { listing.access = .denied; return listing }

        var roots: [String] = []
        let apps = Self.documentContainers.keys.sorted().map { Self.containers(places.home).appending(path: "\($0)/Documents") }
        // „Schreibtisch & Dokumente“ liegen im Benutzerordner, wenn sie mit iCloud abgeglichen werden.
        let personal = ["Desktop", "Documents"].map { places.home.appending(path: $0) }.filter { isInCloud($0) }
        for folder in [drive] + apps + personal {
            guard let path = canonicalPath(folder.path), !roots.contains(where: { path == $0 || path.hasPrefix($0 + "/") }) else { continue }
            roots.append(path)
        }
        for root in roots { try read(URL(filePath: root), into: &listing, meter: meter) }
        return listing
    }

    private func isInCloud(_ url: URL) -> Bool {
        var info = stat()
        return stat(url.path, &info) == 0 && probe.state(of: url, info: info).isInCloud
    }

    private func read(_ root: URL, into listing: inout CloudListing, meter: ScanMeter) throws {
        var found = listing, pending = 0
        let result = Walker.walk(root) { entry in
            if entry.level > 0, entry.isHidden { return .skip }
            if entry.isDirectory {
                if entry.level > 0, SafetyPolicy.isPackage(URL(filePath: entry.path)) { found.skippedFolders += 1; return .skip }
                return .proceed
            }
            pending += 1
            if pending >= 200 {
                let count = pending, location = (entry.path as NSString).deletingLastPathComponent
                meter.update { $0.files += count; $0.location = location }
                pending = 0
            }
            let info = entry.info, size = Int64(info.st_size)
            guard size >= Self.minimumBytes else { found.small += 1; found.smallBytes += size; return .proceed }
            let url = URL(filePath: entry.path), state = probe.state(of: url, info: info)
            guard state.isInCloud else { return .proceed }
            guard state.isMine else { found.foreign += 1; return .proceed }
            found.files.append(CloudFile(url: url, bytes: size, localBytes: entry.allocated, modified: Date(timeIntervalSince1970: Double(info.st_mtimespec.tv_sec)),
                                         stamp: FileStamp(info), isLocal: state.isLocal, isUploaded: state.isUploaded, isShared: state.isShared))
            return .proceed
        }
        let rest = pending
        meter.update { $0.files += rest }
        try Task.checkCancellation()
        found.skippedFolders += result.unreadable + result.unlisted
        listing = found
    }

    /// Entfernt die Fassungen auf dem Mac. Kurz vorher wird jede Datei noch einmal geprüft.
    func offload(_ files: [CloudFile], policy: SafetyPolicy, meter: ScanMeter? = nil) -> OffloadReport {
        var report = OffloadReport()
        for (index, file) in files.enumerated() {
            meter?.update { $0.files = index }
            do {
                try policy.check(file.url, scope: .cloudFile)
                var info = stat()
                guard lstat(file.url.path, &info) == 0 else { throw Refusal.missing }
                guard FileStamp(info) == file.stamp else { throw Refusal.changed }
                let state = probe.state(of: file.url, info: info), before = Int64(info.st_blocks) * 512
                guard state.isInCloud, state.isUploaded else { throw Refusal.notUploaded }
                if state.isLocal { try probe.offload(file.url) }
                // Gezählt wird, was wirklich frei geworden ist.
                let after = lstat(file.url.path, &info) == 0 ? Int64(info.st_blocks) * 512 : before
                report.done.insert(file.url)
                report.bytes += max(0, before - after)
            } catch {
                report.failed.append((file.url.lastPathComponent, (error as? Refusal)?.reason ?? Phrase((error as NSError).localizedDescription)))
            }
        }
        return report
    }
}

/// Was von iCloud Drive zu sehen ist und in welcher Reihenfolge. Rechnet immer über alle gefundenen Dateien.
struct CloudFileArrangement: Hashable, Sendable {
    enum Place: CaseIterable, Sendable {
        case any, mac, cloudOnly
        var title: String {
            switch self {
            case .any: L("Everywhere", "Überall")
            case .mac: L("Also on this Mac", "Auch auf dem Mac")
            case .cloudOnly: L("Only in iCloud", "Nur in iCloud")
            }
        }
        var shortTitle: String { switch self { case .any: title; case .mac: "Mac"; case .cloudOnly: "iCloud" } }
        func matches(_ file: CloudFile) -> Bool { self == .any || (self == .mac) == file.isLocal }
    }
    enum Order: CaseIterable, Sendable {
        case largest, newest, oldest, name
        var title: String {
            switch self {
            case .largest: L("Largest first", "Größte zuerst")
            case .newest: L("Newest first", "Neueste zuerst")
            case .oldest: L("Oldest first", "Älteste zuerst")
            case .name: L("By name", "Nach Name")
            }
        }
    }
    /// `nil` zeigt alle Arten.
    var kind: FileKind?
    var place = Place.any
    var order = Order.largest

    func apply(to files: [CloudFile]) -> [CloudFile] {
        files.filter { (kind == nil || $0.kind == kind) && place.matches($0) }.sorted { a, b in
            switch order {
            case .largest: if a.bytes != b.bytes { return a.bytes > b.bytes }
            case .newest: if a.modified != b.modified { return a.modified > b.modified }
            case .oldest: if a.modified != b.modified { return a.modified < b.modified }
            case .name:
                let order = a.url.lastPathComponent.localizedStandardCompare(b.url.lastPathComponent)
                if order != .orderedSame { return order == .orderedAscending }
            }
            return a.url.path < b.url.path
        }
    }

    /// Nur Arten, zu denen es auch etwas gibt.
    static func kinds(in files: [CloudFile]) -> [(kind: FileKind, count: Int)] {
        let counts = Dictionary(grouping: files, by: \.kind).mapValues(\.count)
        return FileKind.allCases.compactMap { kind in counts[kind].map { (kind, $0) } }
    }
    static func places(in files: [CloudFile]) -> [Place] { Place.allCases.filter { place in place == .any || files.contains(where: place.matches) } }

    /// Passt die Wahl an, wenn es dazu nichts mehr gibt.
    func fitting(_ files: [CloudFile]) -> CloudFileArrangement {
        var fit = self
        if let kind, !files.contains(where: { $0.kind == kind }) { fit.kind = nil }
        let left = files.filter { fit.kind == nil || $0.kind == fit.kind }
        if !left.contains(where: place.matches) { fit.place = .any }
        return fit
    }
}
