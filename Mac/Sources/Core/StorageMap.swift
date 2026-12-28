import Foundation

enum FileKind: String, CaseIterable, Identifiable, Sendable {
    case video, photo, music, document, archive, other
    var id: String { rawValue }

    var title: String {
        switch self {
        case .video: "Videos"
        case .photo: L("Photos and images", "Fotos und Bilder")
        case .music: L("Music and audio", "Musik und Ton")
        case .document: L("Documents", "Dokumente")
        case .archive: L("Archives and installers", "Archive und Installationsdateien")
        case .other: L("Other", "Anderes")
        }
    }
    /// Für enge Stellen.
    var shortTitle: String {
        switch self {
        case .video, .document, .other: title
        case .photo: L("Images", "Bilder")
        case .music: L("Audio", "Ton")
        case .archive: L("Archives", "Archive")
        }
    }
    var symbol: String {
        switch self {
        case .video: "film"
        case .photo: "photo"
        case .music: "music.note"
        case .document: "doc.text"
        case .archive: "archivebox"
        case .other: "doc"
        }
    }

    static func of(_ ext: String) -> FileKind { table[ext.lowercased()] ?? .other }

    private static let table: [String: FileKind] = {
        let groups: [(FileKind, String)] = [
            (.video, "mov mp4 m4v avi mkv webm mpg mpeg wmv mts m2ts 3gp tvlibrary imovielibrary fcpbundle"),
            (.photo, "jpg jpeg png heic heif gif tif tiff bmp webp raw cr2 cr3 nef arw dng raf orf psd ai svg photoslibrary aplibrary lrlibrary"),
            (.music, "mp3 m4a wav aif aiff flac ogg wma aac caf band logicx musiclibrary"),
            (.document, "pdf doc docx pages odt rtf rtfd txt md xls xlsx numbers csv ppt pptx key epub html eml"),
            (.archive, "zip rar 7z tar gz tgz bz2 xz dmg pkg mpkg xip iso img sparsebundle sparseimage"),
        ]
        var table: [String: FileKind] = [:]
        for (kind, list) in groups { for ext in list.split(separator: " ") { table[String(ext)] = kind } }
        return table
    }()
}

struct FolderNode: Identifiable, Hashable, Sendable {
    let url: URL
    var bytes: Int64 = 0
    var files = 0
    /// Mediathek oder Programm: wird als ein Objekt gezeigt.
    var isPackage = false
    var children: [FolderNode] = []
    var id: URL { url }

    mutating func subtract(_ path: String, _ size: Int64) {
        guard path.hasPrefix(url.path + "/") else { return }
        bytes = max(0, bytes - size)
        if let index = children.firstIndex(where: { $0.url.path == path }) { files = max(0, files - children[index].files); children.remove(at: index) }
        else if let index = children.firstIndex(where: { path.hasPrefix($0.url.path + "/") }) {
            let before = children[index].files
            children[index].subtract(path, size)
            files = max(0, files - (before - children[index].files))
            children.sort { $0.bytes > $1.bytes }
        } else { files = max(0, files - 1) }
    }
}

struct KindUsage: Identifiable, Sendable {
    let kind: FileKind
    var bytes: Int64 = 0
    var files = 0
    var largest: [FoundFile] = []
    var id: FileKind { kind }
}

struct StorageMap: Sendable {
    var root: FolderNode
    var kinds: [KindUsage] = []
    /// Persönliche Dateien ab `StorageMapper.largeLimit`, größte zuerst.
    var largeFiles: [FoundFile] = []
    var unreadable = 0
    /// Bereiche, die ohne Vollzugriff bewusst ausgelassen wurden.
    var skippedProtected = false

    func usage(of category: StorageCategory, in places: Places) -> Int64 {
        let wanted = Set(category.folders(in: places).map(\.path))
        return root.children.filter { wanted.contains($0.url.path) }.reduce(0) { $0 + $1.bytes }
    }

    /// Nimmt Entferntes aus der Karte. Mit bekannter Größe schrumpfen auch die Ordner darüber.
    mutating func remove(_ gone: Set<String>, bytes: [String: Int64] = [:]) {
        for (path, size) in bytes where gone.contains(path) { root.subtract(path, size) }
        largeFiles.removeAll { gone.contains($0.url.path) }
        for index in kinds.indices {
            let lost = kinds[index].largest.filter { gone.contains($0.url.path) }
            kinds[index].largest.removeAll { gone.contains($0.url.path) }
            kinds[index].bytes -= lost.reduce(0) { $0 + $1.bytes }
            kinds[index].files -= lost.count
        }
    }
}

/// Liest einen Ordner genau einmal und leitet daraus Ordnergrößen, Dateitypen und große Dateien ab.
struct StorageMapper: Sendable {
    let places: Places
    static let largeLimit: Int64 = 50_000_000
    static let largestPerKind = 60

    func scan(root: URL, fullAccess: Bool, meter: ScanMeter) throws -> StorageMap {
        try SafetyPolicy(places: places).checkSearchFolder(root)
        let real = URL(filePath: canonicalPath(root.path) ?? root.path)
        let library = canonicalPath(places.library.path) ?? places.library.path
        let guarded = fullAccess ? [] : DiskAccess.guardedPaths(places)

        var stack = [FolderNode(url: real)]
        var kinds: [FileKind: KindUsage] = [:]
        var large: [(URL, stat, Int64)] = []
        var linked = Set<UInt64>()
        var packageLevel: Int?          // Tiefe des Pakets, in dem wir gerade sind
        var privateLevel: Int?          // Tiefe eines versteckten Ordners oder von ~/Library
        var skipped = false
        var pendingFiles = 0, pendingBytes: Int64 = 0

        func flush(_ location: String) {
            let files = pendingFiles, bytes = pendingBytes
            meter.update { $0.files += files; $0.bytes += bytes; $0.location = location }
            pendingFiles = 0; pendingBytes = 0
        }
        /// Kleine Unterordner gehen im Elternordner auf, damit die Karte übersichtlich bleibt.
        func close() {
            var node = stack.removeLast()
            node.children.sort { $0.bytes > $1.bytes }
            if let level = packageLevel, stack.count == level {
                packageLevel = nil
                if privateLevel == nil { note(FileKind.of(node.url.pathExtension), node.bytes) }
            }
            if let level = privateLevel, stack.count == level { privateLevel = nil }
            guard !stack.isEmpty else { stack = [node]; return }
            let parent = stack.count - 1
            stack[parent].bytes += node.bytes
            stack[parent].files += node.files
            if packageLevel == nil, node.bytes >= 1_000_000 || (stack.count == 1 && node.bytes > 0) { stack[parent].children.append(node) }
        }
        func note(_ kind: FileKind, _ bytes: Int64) {
            kinds[kind, default: KindUsage(kind: kind)].bytes += bytes
            kinds[kind, default: KindUsage(kind: kind)].files += 1
        }

        let result = Walker.walk(real, leave: { while $0.level > 0, stack.count > $0.level { close() } }) { entry in
            if entry.isDirectory {
                if entry.level == 0 { return .proceed }
                let path = entry.path
                if guarded.contains(path) { skipped = true; return .skip }
                if privateLevel == nil, path == library || entry.isHidden { privateLevel = stack.count }
                let url = URL(filePath: path)
                var node = FolderNode(url: url)
                if packageLevel == nil, SafetyPolicy.isPackage(url) {
                    packageLevel = stack.count
                    node.isPackage = true
                }
                stack.append(node)
                return .proceed
            }
            let info = entry.info
            if info.st_nlink > 1, !linked.insert(UInt64(info.st_ino)).inserted { return .proceed }
            let bytes = entry.allocated
            stack[stack.count - 1].bytes += bytes
            stack[stack.count - 1].files += 1
            pendingFiles += 1; pendingBytes += bytes
            if pendingFiles >= 500 { flush((entry.path as NSString).deletingLastPathComponent) }
            guard packageLevel == nil, privateLevel == nil, !entry.isHidden, bytes > 0 else { return .proceed }
            let url = URL(filePath: entry.path)
            let kind = FileKind.of(url.pathExtension)
            note(kind, bytes)
            if bytes >= 1_000_000 { large.append((url, info, bytes)) }
            return .proceed
        }
        flush(real.path)
        try Task.checkCancellation()

        large.sort { $0.2 > $1.2 }
        var map = StorageMap(root: stack[0], unreadable: result.unreadable, skippedProtected: skipped)
        map.root.children.sort { $0.bytes > $1.bytes }
        for (url, info, bytes) in large {
            let kind = FileKind.of(url.pathExtension)
            let room = kinds[kind]!.largest.count < Self.largestPerKind
            guard room || bytes >= Self.largeLimit else { continue }
            let file = FoundFile(url: url, info: info)
            if room { kinds[kind]!.largest.append(file) }
            if bytes >= Self.largeLimit { map.largeFiles.append(file) }
        }
        map.kinds = kinds.values.sorted { $0.bytes > $1.bytes }
        return map
    }

    /// Die größten Dateien direkt in einem Ordner, für die Ordneransicht.
    func files(directlyIn folder: URL, limit: Int = 30) -> [FoundFile] {
        directChildren(of: folder).compactMap { url -> FoundFile? in
            var info = stat()
            guard lstat(url.path, &info) == 0, (info.st_mode & S_IFMT) == S_IFREG, !url.lastPathComponent.hasPrefix("."),
                  info.st_blocks > 0 else { return nil }
            return FoundFile(url: url, info: info)
        }.sorted { $0.bytes > $1.bytes }.prefix(limit).map { $0 }
    }
}
