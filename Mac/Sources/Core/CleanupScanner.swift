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
        case .caches: L("Caches", "Zwischenspeicher")
        case .logs: L("Logs", "Protokolle")
        case .temporary: L("Temporary files", "Temporäre Dateien")
        case .installers: L("Installers", "Installationsdateien")
        case .partials: L("Unfinished downloads", "Abgebrochene Downloads")
        case .developer: L("Developer files", "Entwicklerdaten")
        }
    }

    var explanation: String {
        switch self {
        case .caches: L("Apps recreate these themselves", "Legen Programme selbst neu an")
        case .logs: L("Old records", "Alte Aufzeichnungen")
        case .temporary: L("Untouched for a week", "Seit einer Woche unberührt")
        case .installers: L("In “Downloads”, older than two weeks", "In „Downloads“, älter als zwei Wochen")
        case .partials: L("Unfinished for a week", "Seit einer Woche unfertig")
        case .developer: L("Will be downloaded again, which can take a while", "Werden neu geladen, das kann dauern")
        }
    }

    /// Eindeutiger Name für Bestätigung und Verlauf.
    func label(for title: Phrase) -> Phrase {
        switch self {
        case .caches: P("\(title): cache", "\(title): Zwischenspeicher")
        case .logs: P("\(title): logs", "\(title): Protokolle")
        case .temporary: P("\(title): temporary", "\(title): temporär")
        case .developer: P("\(title): developer files", "\(title): Entwicklerdaten")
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
    let title: Phrase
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

extension CleanupItem {
    /// Erkennt die Bezeichnungen, die Abu Cleaner selbst vergibt, in ihrer deutschen Fassung wieder. Dateinamen bleiben, wie sie sind.
    static func phrase(from german: String) -> Phrase {
        let fixed = CleanupScanner.developerTitles.values.map { $0 } + CleanupScanner.knownCaches.values.map { $0 }
        func known(_ text: String) -> Phrase { fixed.first { $0.german == text } ?? deviceSupport(from: text) ?? Phrase(text) }
        for kind in CleanupKind.allCases {
            let ending = kind.label(for: Phrase("")).german
            if !ending.isEmpty, german.hasSuffix(ending), german.count > ending.count { return kind.label(for: known(String(german.dropLast(ending.count)))) }
        }
        // Reste eines Programms: „Name: Bereich“.
        for area in ["Application Support", "Application Scripts", "Caches", "Containers", "Group Containers", "Cookies", "LaunchAgents", "Logs", "Saved Application State", "Preferences"].map(AppScanner.title(of:)) {
            let ending = ": " + area.german
            if german.hasSuffix(ending), german.count > ending.count { return Phrase(String(german.dropLast(ending.count)) + ": ") + area }
        }
        let startup = loginItem("").german
        if german.hasPrefix(startup) { return loginItem(String(german.dropFirst(startup.count))) }
        return known(german)
    }

    static func deviceSupport(_ version: String) -> Phrase { P("Device support \(version)", "Gerätedaten \(version)") }
    static func loginItem(_ owner: String) -> Phrase { P("Login item: \(owner)", "Autostart: \(owner)") }

    private static func deviceSupport(from text: String) -> Phrase? {
        let start = deviceSupport("").german
        return text.hasPrefix(start) ? deviceSupport(String(text.dropFirst(start.count))) : nil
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
    static let knownCaches: [String: Phrase] = [
        "Homebrew": Phrase("Homebrew"), "pip": Phrase("Python (pip)"), "Yarn": Phrase("Yarn"), "pnpm": Phrase("pnpm"), "node-gyp": Phrase("node-gyp"),
        "Google": Phrase("Google Chrome"), "Firefox": Phrase("Firefox"), "Mozilla": Phrase("Mozilla"), "BraveSoftware": Phrase("Brave"),
        "Microsoft Edge": Phrase("Microsoft Edge"), "JetBrains": Phrase("JetBrains"), "ms-playwright": P("Playwright browsers", "Playwright-Browser"),
        "CocoaPods": Phrase("CocoaPods"), "go-build": Phrase("Go"), "electron": Phrase("Electron"), "electron-builder": Phrase("Electron Builder"),
        "typescript": Phrase("TypeScript"),
    ]

    static let developerTitles: [String: Phrase] = [
        "Library/Developer/Xcode/DerivedData": P("Xcode: build files", "Xcode: Zwischenergebnisse"),
        "Library/Developer/CoreSimulator/Caches": P("Simulator: cache", "Simulator: Zwischenspeicher"),
        ".npm/_cacache": Phrase("npm"), ".gradle/caches": Phrase("Gradle"), ".cargo/registry/cache": Phrase("Cargo"),
        ".cache/pip": Phrase("pip"), ".cache/uv": Phrase("uv"), ".cache/yarn": Phrase("Yarn"), ".cache/deno": Phrase("Deno"),
        ".cache/electron": Phrase("Electron"), ".cache/pre-commit": Phrase("pre-commit"),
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
            let title = names[name.lowercased()] .map { Phrase($0) } ?? Self.knownCaches[name] ?? Phrase(name)
            let user = Self.user(of: name, title: title.german, running: running)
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
            if let item = make(url, kind: .temporary, title: Phrase(name), recommended: user == nil, inUseBy: user, meter: meter) { items.append(item) }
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
            if let item = make(url, kind: kind, title: Phrase(url.lastPathComponent), recommended: false, inUseBy: nil, meter: meter) {
                items.append(item)
            }
        }
        return items
    }

    private func developer(running: [RunningApp], meter: ScanMeter) throws -> [CleanupItem] {
        let xcode = running.first { $0.bundleID == "com.apple.dt.Xcode" }?.name
        var items: [CleanupItem] = []
        for path in SafetyPolicy.rebuildableFolders {
            try Task.checkCancellation()
            let user = path.hasPrefix("Library/Developer") ? xcode : nil
            if let item = make(places.home.appending(path: path), kind: .developer, title: Self.developerTitles[path] ?? Phrase(path),
                               recommended: false, inUseBy: user, meter: meter) { items.append(item) }
        }
        for url in directChildren(of: places.library.appending(path: "Developer/Xcode/iOS DeviceSupport")) {
            if let item = make(url, kind: .developer, title: CleanupItem.deviceSupport(url.lastPathComponent),
                               recommended: false, inUseBy: xcode, meter: meter) { items.append(item) }
        }
        return items
    }

    private func make(_ url: URL, kind: CleanupKind, title: Phrase, recommended: Bool,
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
