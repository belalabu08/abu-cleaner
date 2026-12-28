import Foundation

/// Wofür etwas entfernt werden soll. Jeder Zweck hat eigene, enge Grenzen.
enum RemovalScope: String, Codable, Sendable {
    case cleanup        // Zwischenspeicher, Protokolle, Installationsdateien
    case personalFile   // Von der Person einzeln ausgewählte Datei
    case app            // Ein Programm
    case leftover       // Zugehörige Datei eines Programms
    case cloudFile      // Einzeln ausgewählte Datei in iCloud Drive
}

enum Refusal: Error, Equatable {
    case missing
    case changed
    case symlink
    case outsideAllowedArea
    case protectedLocation
    case insidePackage
    case appleItem
    case ownApp
    case twinMissing
    case companionMissing
    case notUploaded

    var reason: Phrase {
        switch self {
        case .missing: P("No longer exists.", "Ist nicht mehr vorhanden.")
        case .changed: P("Has changed since the scan, so it wasn’t touched. Please scan again.", "Wurde seit der Suche verändert und deshalb nicht angefasst. Bitte neu suchen.")
        case .symlink: P("Is only a link to another place, so it stays.", "Ist nur ein Verweis auf einen anderen Ort und bleibt deshalb liegen.")
        case .outsideAllowedArea: P("Is outside the areas Abu Cleaner is allowed to clean up.", "Liegt außerhalb der Bereiche, in denen Abu Cleaner aufräumen darf.")
        case .protectedLocation: P("Belongs to a protected folder.", "Gehört zu einem geschützten Ordner.")
        case .insidePackage: P("Is part of a media library or package and would be missing there.", "Ist Teil einer Mediathek oder eines Pakets und würde dort fehlen.")
        case .appleItem: P("Is part of macOS.", "Gehört zu macOS.")
        case .ownApp: P("Abu Cleaner can’t remove itself.", "Abu Cleaner kann sich nicht selbst entfernen.")
        case .twinMissing: P("The copy that should stay is no longer identical. To be safe, nothing was removed.", "Die Kopie, die bleiben soll, ist nicht mehr identisch. Zur Sicherheit wurde nichts entfernt.")
        case .companionMissing: P("The photo that should stay is gone. To be safe, nothing was removed.", "Das Foto, das bleiben soll, ist nicht mehr da. Zur Sicherheit wurde nichts entfernt.")
        case .notUploaded: P("Isn’t fully in iCloud yet, so it stays on this Mac.", "Liegt noch nicht vollständig in iCloud und bleibt deshalb auf dem Mac.")
        }
    }
}

/// Einzige Stelle, die entscheidet, ob etwas entfernt werden darf.
/// Grundsatz: Nur was ausdrücklich erlaubt ist, darf in den Papierkorb.
struct SafetyPolicy: Sendable {
    let places: Places
    var ownBundlePath: String? = Bundle.main.bundleURL.pathExtension == "app" ? Bundle.main.bundleURL.path : nil

    /// Ordner, deren direkte Einträge entfernt werden dürfen.
    static let cacheFolders = ["Library/Caches", "Library/Logs", "Library/Developer/Xcode/iOS DeviceSupport"]

    /// Genau diese Ordner dürfen als Ganzes entfernt werden.
    static let rebuildableFolders = [
        "Library/Developer/Xcode/DerivedData", "Library/Developer/CoreSimulator/Caches",
        ".npm/_cacache", ".gradle/caches", ".cargo/registry/cache",
        ".cache/pip", ".cache/uv", ".cache/yarn", ".cache/deno", ".cache/electron", ".cache/pre-commit",
    ]

    static let installerExtensions: Set<String> = ["dmg", "pkg", "mpkg", "xip"]
    static let partialExtensions: Set<String> = ["crdownload", "part", "partial", "opdownload"]

    /// Ordner in `~/Library`, in denen nach Resten eines Programms gesucht wird.
    static let leftoverFolders = [
        "Application Support", "Application Scripts", "Caches", "Containers", "Cookies", "Group Containers",
        "HTTPStorages", "LaunchAgents", "Logs", "Preferences", "Preferences/ByHost",
        "Saved Application State", "WebKit",
    ]

    func check(_ url: URL, scope: RemovalScope) throws {
        let given = url.standardizedFileURL
        guard let info = FileStamp(url: given) else { throw Refusal.missing }

        var raw = stat()
        if lstat(given.path, &raw) == 0, (raw.st_mode & S_IFMT) == S_IFLNK { throw Refusal.symlink }

        // Alle Regeln gelten für den tatsächlichen Ort, nicht für den angezeigten.
        guard let real = canonicalPath(given.path) else { throw Refusal.missing }
        let home = canonicalPath(places.home.path) ?? places.home.path

        switch scope {
        case .cleanup: try checkCleanup(real, home: home, isDirectory: info.isDirectory)
        case .personalFile: try checkPersonal(real, home: home, isDirectory: info.isDirectory)
        case .app: try checkApp(real)
        case .leftover: try checkLeftover(real, home: home)
        case .cloudFile: try checkCloud(real, home: home, isDirectory: info.isDirectory)
        }
    }

    // MARK: - Regeln je Zweck

    private func checkCleanup(_ path: String, home: String, isDirectory: Bool) throws {
        if let temporary = canonicalPath(places.temporary.path), let name = Self.relative(path, to: temporary) {
            guard !name.contains("/") else { throw Refusal.outsideAllowedArea }
            if Self.isApple(name) { throw Refusal.appleItem }
            return
        }
        guard let relative = Self.relative(path, to: home) else { throw Refusal.outsideAllowedArea }
        let parent = (relative as NSString).deletingLastPathComponent
        let name = (relative as NSString).lastPathComponent

        if Self.rebuildableFolders.contains(relative) { return }
        if Self.cacheFolders.contains(parent) {
            if Self.isApple(name) { throw Refusal.appleItem }
            return
        }
        if parent == "Downloads", !isDirectory {
            let ext = (name as NSString).pathExtension.lowercased()
            if Self.installerExtensions.contains(ext) || Self.partialExtensions.contains(ext) { return }
        }
        throw Refusal.outsideAllowedArea
    }

    private func checkPersonal(_ path: String, home: String, isDirectory: Bool) throws {
        guard !isDirectory else { throw Refusal.protectedLocation }
        try checkPersonalArea(path, home: home)
        if Self.enclosingPackage(of: path) != nil { throw Refusal.insidePackage }
    }

    /// Dokumente in iCloud Drive. Daten anderer Programme in iCloud sind gesperrt.
    private func checkCloud(_ path: String, home: String, isDirectory: Bool) throws {
        guard let relative = Self.relative(path, to: CloudDrive.containers(URL(filePath: home)).path) else {
            return try checkPersonal(path, home: home, isDirectory: isDirectory) // „Schreibtisch & Dokumente“
        }
        guard !isDirectory else { throw Refusal.protectedLocation }
        let parts = relative.split(separator: "/").map(String.init), inside: ArraySlice<String>
        if parts[0] == "com~apple~CloudDocs" { inside = parts.dropFirst() }
        else if CloudDrive.documentContainers[parts[0]] != nil, parts.count > 1, parts[1] == "Documents" { inside = parts.dropFirst(2) }
        else { throw Refusal.protectedLocation }
        if inside.isEmpty || inside.contains(where: { $0.hasPrefix(".") }) { throw Refusal.protectedLocation }
        if Self.enclosingPackage(of: path) != nil { throw Refusal.insidePackage }
    }

    /// Gilt für Dateien und für Ordner, die durchsucht werden sollen.
    private func checkPersonalArea(_ path: String, home: String) throws {
        if let relative = Self.relative(path, to: home) {
            let first = relative.split(separator: "/").first.map(String.init) ?? ""
            if first.hasPrefix(".") { throw Refusal.protectedLocation }
            if first.lowercased() == "library" { throw Refusal.protectedLocation }
            return
        }
        if path == home { return }
        let parts = path.split(separator: "/")
        if parts.count >= 2, parts[0] == "Volumes" {
            if parts.dropFirst(2).contains(where: { $0.hasPrefix(".") }) { throw Refusal.protectedLocation }
            return
        }
        if parts.count >= 2, parts[0] == "Users", parts[1] == "Shared" { return }
        throw Refusal.outsideAllowedArea
    }

    /// Darf dieser Ordner nach großen oder doppelten Dateien durchsucht werden?
    func checkSearchFolder(_ url: URL) throws {
        guard let real = canonicalPath(url.path) else { throw Refusal.missing }
        try checkPersonalArea(real, home: canonicalPath(places.home.path) ?? places.home.path)
        if Self.isPackage(URL(filePath: real)) || Self.enclosingPackage(of: real) != nil { throw Refusal.insidePackage }
    }

    private func checkApp(_ path: String) throws {
        guard path.hasSuffix(".app") else { throw Refusal.outsideAllowedArea }
        if let ownBundlePath, canonicalPath(ownBundlePath) == path { throw Refusal.ownApp }
        let allowed = places.applicationFolders.compactMap { canonicalPath($0.path) }.contains { folder in
            guard let relative = Self.relative(path, to: folder) else { return false }
            let parts = relative.split(separator: "/")
            // Direkt im Programme-Ordner oder in genau einem Unterordner, nie in einer anderen App.
            return parts.count <= 2 && !parts.dropLast().contains { $0.hasSuffix(".app") }
        }
        guard allowed else { throw Refusal.outsideAllowedArea }
        if let id = Bundle(url: URL(filePath: path))?.bundleIdentifier, Self.isApple(id) { throw Refusal.appleItem }
    }

    private func checkLeftover(_ path: String, home: String) throws {
        guard let relative = Self.relative(path, to: home + "/Library") else { throw Refusal.outsideAllowedArea }
        let parent = (relative as NSString).deletingLastPathComponent
        let name = (relative as NSString).lastPathComponent
        guard Self.leftoverFolders.contains(parent) else { throw Refusal.outsideAllowedArea }
        // „Preferences/ByHost“ ist selbst ein Suchordner und kein Rest.
        if Self.leftoverFolders.contains(relative) { throw Refusal.protectedLocation }
        if Self.isApple(name) { throw Refusal.appleItem }
    }

    // MARK: - Hilfen

    static func isApple(_ identifier: String) -> Bool {
        let id = identifier.lowercased()
        return id == "com.apple" || id.hasPrefix("com.apple.") || id.hasPrefix("group.com.apple.")
            || id.hasPrefix("systemgroup.com.apple.")
    }

    static func relative(_ path: String, to base: String) -> String? {
        path.hasPrefix(base + "/") ? String(path.dropFirst(base.count + 1)) : nil
    }

    static func isPackage(_ url: URL) -> Bool {
        guard !url.pathExtension.isEmpty else { return false }
        if packageExtensions.contains(url.pathExtension.lowercased()) { return true }
        return (try? url.resourceValues(forKeys: [.isPackageKey]).isPackage) ?? false
    }

    /// Feste Liste, damit Mediatheken auch ohne installierte Programme erkannt werden.
    static let packageExtensions: Set<String> = [
        "app", "photoslibrary", "musiclibrary", "tvlibrary", "imovielibrary", "fcpbundle", "logicx", "band",
        "bundle", "framework", "plugin", "utm", "vmwarevm", "pvm", "sparsebundle", "xcodeproj", "backupdb",
        "aplibrary", "lrdata", "lrlibrary", "rtfd", "pages", "numbers", "key",
    ]

    static func enclosingPackage(of path: String) -> URL? {
        var url = URL(filePath: path).deletingLastPathComponent()
        while url.path != "/" {
            if isPackage(url) { return url }
            url.deleteLastPathComponent()
        }
        return nil
    }
}
