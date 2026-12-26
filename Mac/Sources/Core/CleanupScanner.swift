import Foundation

struct RunningApp: Hashable, Sendable {
    let bundleID: String
    let name: String
}

enum CleanupKind: String, CaseIterable, Identifiable, Sendable {
    case caches, logs, temporary, partials, installers, developer
    var id: String { rawValue }

    var title: String {
        switch self {
        case .caches: "Zwischenspeicher"
        case .logs: "Protokolle"
        case .temporary: "Temporäre Dateien"
        case .installers: "Installationsdateien"
        case .partials: "Abgebrochene Downloads"
        case .developer: "Entwicklerdaten"
        }
    }

    var explanation: String {
        switch self {
        case .caches: "Legen Programme selbst neu an"
        case .logs: "Alte Aufzeichnungen"
        case .temporary: "Seit einer Woche unberührt"
        case .installers: "In „Downloads“, älter als zwei Wochen"
        case .partials: "Seit einer Woche unfertig"
        case .developer: "Werden neu geladen, das kann dauern"
        }
    }

    /// Eindeutiger Name für Bestätigung und Verlauf.
    func label(for title: String) -> String {
        switch self {
        case .caches: "\(title): Zwischenspeicher"
        case .logs: "\(title): Protokolle"
        case .temporary: "\(title): temporär"
        case .developer: "\(title): Entwicklerdaten"
        case .installers, .partials: title
        }
    }

    var symbol: String {
        switch self {
        case .caches: "tray.full"
        case .logs: "text.alignleft"
        case .temporary: "hourglass"
        case .installers: "shippingbox"
        case .partials: "arrow.down.circle.dotted"
        case .developer: "hammer"
        }
    }
}

struct CleanupItem: Identifiable, Hashable, Sendable {
    let url: URL
    let kind: CleanupKind
    let title: String
    let bytes: Int64
    /// Unbedenklich genug für „Empfohlene auswählen“.
    let recommended: Bool
    /// Name des laufenden Programms, das diese Daten vermutlich gerade benutzt.
    let inUseBy: String?
    let stamp: FileStamp
    var id: URL { url }

    var risk: Risk {
        if inUseBy != nil { return .medium }
        return switch kind {
        case .caches: recommended ? .low : .medium
        case .logs, .temporary: .low
        case .partials, .installers, .developer: .medium
        }
    }
}

struct CleanupScanner: Sendable {
    let places: Places
    var minimumBytes: Int64 = 1_000_000
    var now = Date()
    var includesDeveloper = true
    /// Danach wird nichts Neues mehr angefangen. Was schon gefunden ist, bleibt gültig.
    var deadline: Date?
    var isLate: Bool { deadline.map { Date() >= $0 } ?? false }

    /// Bekannte Ordner ohne Bundle-Kennung. Unbekannte werden nicht angeboten.
    static let knownCaches: [String: String] = [
        "Homebrew": "Homebrew", "pip": "Python (pip)", "Yarn": "Yarn", "pnpm": "pnpm", "node-gyp": "node-gyp",
        "Google": "Google Chrome", "Firefox": "Firefox", "Mozilla": "Mozilla", "BraveSoftware": "Brave",
        "Microsoft Edge": "Microsoft Edge", "JetBrains": "JetBrains", "ms-playwright": "Playwright-Browser",
        "CocoaPods": "CocoaPods", "go-build": "Go", "electron": "Electron", "electron-builder": "Electron Builder",
        "typescript": "TypeScript",
    ]

    func scan(running: [RunningApp], names: [String: String] = [:], meter: ScanMeter) throws -> [CleanupItem] {
        var items: [CleanupItem] = []
        items += try downloads(meter: meter)
        items += try entries(in: "Library/Caches", kind: .caches, running: running, names: names, meter: meter)
        items += try entries(in: "Library/Logs", kind: .logs, running: running, names: names, meter: meter)
        items += try temporary(running: running, meter: meter)
        if includesDeveloper { items += try developer(running: running, meter: meter) }
        return items.sorted { $0.bytes > $1.bytes }
    }

    private func entries(in folder: String, kind: CleanupKind, running: [RunningApp],
                         names: [String: String], meter: ScanMeter) throws -> [CleanupItem] {
        var items: [CleanupItem] = []
        for url in directChildren(of: places.home.appending(path: folder)) {
            try Task.checkCancellation()
            if isLate { break }
            let name = url.lastPathComponent
            guard !name.hasPrefix("."), !SafetyPolicy.isApple(name) else { continue }
            let isIdentifier = Self.looksLikeBundleID(name)
            if kind == .caches, !isIdentifier, Self.knownCaches[name] == nil { continue }
            let title = names[name.lowercased()] ?? Self.knownCaches[name] ?? name
            let user = Self.user(of: name, title: title, running: running)
            let recommended = user == nil && (kind == .logs || isIdentifier)
            if let item = make(url, kind: kind, title: title, recommended: recommended, inUseBy: user, meter: meter) {
                items.append(item)
            }
        }
        return items
    }

    /// Temporäres, an dem seit einer Woche nichts geschrieben wurde. macOS räumt hier auch selbst auf.
    private func temporary(running: [RunningApp], meter: ScanMeter) throws -> [CleanupItem] {
        let limit = now.timeIntervalSince1970 - 7 * 86_400
        var items: [CleanupItem] = []
        for url in directChildren(of: places.temporary) where !url.lastPathComponent.hasPrefix(".") {
            try Task.checkCancellation()
            if isLate { break }
            var newest = 0.0
            Walker.walk(url) { entry in
                newest = max(newest, Double(entry.info.st_mtimespec.tv_sec))
                return newest > limit ? .skip : .proceed
            }
            guard newest > 0, newest <= limit else { continue }
            let name = url.lastPathComponent
            let user = Self.user(of: name, title: name, running: running)
            if let item = make(url, kind: .temporary, title: name, recommended: user == nil, inUseBy: user, meter: meter) { items.append(item) }
        }
        return items
    }

    private func downloads(meter: ScanMeter) throws -> [CleanupItem] {
        var items: [CleanupItem] = []
        for url in directChildren(of: places.downloads) {
            try Task.checkCancellation()
            let ext = url.pathExtension.lowercased()
            let kind: CleanupKind
            let days: Double
            if SafetyPolicy.installerExtensions.contains(ext) { (kind, days) = (.installers, 14) }
            else if SafetyPolicy.partialExtensions.contains(ext) { (kind, days) = (.partials, 7) }
            else { continue }
            guard let stamp = FileStamp(url: url), !stamp.isDirectory,
                  now.timeIntervalSince1970 - stamp.modified > days * 86_400 else { continue }
            if let item = make(url, kind: kind, title: url.lastPathComponent, recommended: false, inUseBy: nil, meter: meter) {
                items.append(item)
            }
        }
        return items
    }

    private func developer(running: [RunningApp], meter: ScanMeter) throws -> [CleanupItem] {
        let titles = [
            "Library/Developer/Xcode/DerivedData": "Xcode: Zwischenergebnisse",
            "Library/Developer/CoreSimulator/Caches": "Simulator: Zwischenspeicher",
            ".npm/_cacache": "npm", ".gradle/caches": "Gradle", ".cargo/registry/cache": "Cargo",
            ".cache/pip": "pip", ".cache/uv": "uv", ".cache/yarn": "Yarn", ".cache/deno": "Deno",
            ".cache/electron": "Electron", ".cache/pre-commit": "pre-commit",
        ]
        let xcode = running.first { $0.bundleID == "com.apple.dt.Xcode" }?.name
        var items: [CleanupItem] = []
        for path in SafetyPolicy.rebuildableFolders {
            try Task.checkCancellation()
            let user = path.hasPrefix("Library/Developer") ? xcode : nil
            if let item = make(places.home.appending(path: path), kind: .developer, title: titles[path] ?? path,
                               recommended: false, inUseBy: user, meter: meter) { items.append(item) }
        }
        for url in directChildren(of: places.library.appending(path: "Developer/Xcode/iOS DeviceSupport")) {
            if let item = make(url, kind: .developer, title: "Gerätedaten \(url.lastPathComponent)",
                               recommended: false, inUseBy: xcode, meter: meter) { items.append(item) }
        }
        return items
    }

    private func make(_ url: URL, kind: CleanupKind, title: String, recommended: Bool,
                      inUseBy: String?, meter: ScanMeter) -> CleanupItem? {
        // Was die Sicherheitsprüfung ablehnen würde, wird gar nicht erst angeboten.
        guard let stamp = FileStamp(url: url),
              (try? SafetyPolicy(places: places).check(url, scope: .cleanup)) != nil else { return nil }
        let bytes = Walker.measure(url, meter: meter).bytes
        guard bytes >= minimumBytes else { return nil }
        return CleanupItem(url: url, kind: kind, title: title, bytes: bytes, recommended: recommended,
                           inUseBy: inUseBy, stamp: stamp)
    }

    static func looksLikeBundleID(_ name: String) -> Bool {
        let parts = name.split(separator: ".", omittingEmptySubsequences: false)
        return parts.count >= 3 && parts.allSatisfy { !$0.isEmpty } && !name.contains(" ")
    }

    static func user(of folder: String, title: String, running: [RunningApp]) -> String? {
        let name = folder.lowercased()
        return running.first { app in
            let id = app.bundleID.lowercased()
            if id.isEmpty { return false }
            if name == id || name.hasPrefix(id + ".") || id.hasPrefix(name + ".") { return true }
            if app.name.lowercased() == name || app.name == title { return true }
            return !name.contains(".") && id.split(separator: ".").contains { $0 == name }
        }?.name
    }
}
