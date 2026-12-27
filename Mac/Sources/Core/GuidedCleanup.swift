import Foundation

/// Die beiden Varianten der geführten Bereinigung.
enum CleanMode: String, CaseIterable, Identifiable, Sendable {
    case quick, thorough
    var id: String { rawValue }
}

struct GuidedItem: Identifiable, Hashable, Sendable {
    enum Step: Hashable, Sendable {
        case move(RemovalItem)   // in den Papierkorb, lässt sich zurückholen
        case delete(TrashItem)   // liegt schon im Papierkorb, wird endgültig gelöscht
    }
    let step: Step
    let title: Phrase
    var note: Phrase?
    /// Vorausgewählt ist nur, was Programme selbst neu anlegen oder laden.
    let preselected: Bool

    var url: URL { switch step { case .move(let item): item.url; case .delete(let item): item.url } }
    var bytes: Int64 { switch step { case .move(let item): item.bytes; case .delete(let item): item.bytes } }
    var id: URL { url }
}

struct GuidedGroup: Identifiable, Sendable {
    enum Kind: String, CaseIterable, Sendable {
        case caches, logs, temporary, partials, developer, startup, installers, duplicates, trash

        var title: String {
            switch self {
            case .caches: L("Caches", "Zwischenspeicher")
            case .logs: L("Logs", "Protokolle")
            case .temporary: L("Temporary files", "Temporäre Dateien")
            case .partials: L("Unfinished downloads", "Abgebrochene Downloads")
            case .developer: L("Developer files", "Entwicklerdaten")
            case .startup: L("Startup leftovers", "Autostart-Reste")
            case .installers: L("Old installers", "Alte Installer")
            case .duplicates: L("Duplicate files", "Doppelte Dateien")
            case .trash: L("Trash", "Papierkorb")
            }
        }
        var explanation: String {
            switch self {
            case .caches: L("Apps recreate these themselves", "Legen Programme selbst neu an")
            case .logs: L("Old records", "Alte Aufzeichnungen")
            case .temporary: L("Untouched for a week", "Seit einer Woche unberührt")
            case .partials: L("Unfinished for a week", "Seit einer Woche unfertig")
            case .developer: L("Will be downloaded again, which can take a while", "Werden neu geladen, das kann dauern")
            case .startup: L("Their app is gone", "Das Programm dazu fehlt")
            case .installers: L("In “Downloads”, older than two weeks", "In „Downloads“, älter als zwei Wochen")
            case .duplicates: L("One copy always stays", "Eine Fassung bleibt immer")
            case .trash: L("Can’t be restored afterwards", "Lässt sich danach nicht zurückholen")
            }
        }
    }
    let kind: Kind
    let items: [GuidedItem]
    var id: Kind { kind }
    var bytes: Int64 { items.reduce(0) { $0 + $1.bytes } }
}

struct GuidedFindings: Sendable {
    var groups: [GuidedGroup] = []
    /// Programme, deren Daten außen vor bleiben, weil sie gerade laufen.
    var busyApps: [String] = []
    var busyBytes: Int64 = 0
    /// Die Zeit war um, oder ein Teil der Suche hat nicht geklappt.
    var isPartial = false
    var trashIsReadable = true

    var items: [GuidedItem] { groups.flatMap(\.items) }
    var preselection: Set<URL> { Set(items.filter(\.preselected).map(\.url)) }
}

struct GuidedReport: Sendable {
    var removal = RemovalReport()
    var trash = TrashReport()
    var wasStopped: Bool { removal.untouched + trash.untouched > 0 }
    var didAnything: Bool { !removal.removed.isEmpty || !trash.deleted.isEmpty }
}

/// Stellt aus den vorhandenen Suchläufen zusammen, was eine Variante anbietet. Liest nur.
struct GuidedScanner: Sendable {
    let places: Places
    /// So lange darf „Schnell“ neue Ordner beginnen.
    var quickLimit: TimeInterval = 20

    /// Zwischenspeicher von Browsern: groß, schnell gefunden, unbedenklich.
    static let browserCaches: Set<String> = ["Google", "Firefox", "Mozilla", "BraveSoftware", "Microsoft Edge"]
    /// Enthält neben Zwischenspeicher auch die lokale Änderungsgeschichte von Projekten.
    static let delicateCaches: Set<String> = ["JetBrains"]

    func scan(_ mode: CleanMode, running: [RunningApp], includesDeveloper: Bool, meter: ScanMeter) throws -> GuidedFindings {
        var result = GuidedFindings()
        var lists: [GuidedGroup.Kind: [GuidedItem]] = [:]

        meter.update { $0.phase = P("Looking for unneeded files", "Überflüssige Dateien suchen") }
        var scanner = CleanupScanner(places: places)
        scanner.includesDeveloper = mode == .thorough && includesDeveloper
        if mode == .quick { scanner.deadline = Date().addingTimeInterval(quickLimit) } else { scanner.minimumBytes = 100_000 }
        var names: [String: String] = [:]
        for app in AppScanner(places: places).installed() where !app.bundleID.isEmpty { names[app.bundleID.lowercased()] = app.name }
        for item in try scanner.scan(running: running, names: names, meter: meter) {
            let name = item.url.lastPathComponent
            if name.lowercased().hasPrefix("app.abucleaner") { continue }
            if mode == .quick, item.kind == .caches, !CleanupScanner.looksLikeBundleID(name), !Self.browserCaches.contains(name) { continue }
            if let app = item.inUseBy {
                if !result.busyApps.contains(app) { result.busyApps.append(app) }
                result.busyBytes += item.bytes
                continue
            }
            let removal = RemovalItem(url: item.url, title: item.kind.label(for: item.title), bytes: item.bytes, scope: .cleanup, stamp: item.stamp, risk: item.risk, about: item.about)
            let isDelicate = item.kind == .caches && Self.delicateCaches.contains(name)
            lists[Self.kind(of: item.kind), default: []].append(GuidedItem(
                step: .move(removal), title: item.title,
                note: isDelicate ? P("May also contain your projects’ local history.", "Kann auch die lokale Änderungsgeschichte deiner Projekte enthalten.") : nil,
                preselected: item.kind != .installers && !isDelicate))
        }

        if scanner.isLate { result.isPartial = true } else {
            meter.update { $0.phase = P("Checking the Trash", "Papierkorb ansehen") }
            let trash = TrashEmptier(places: places).contents()
            result.trashIsReadable = trash != nil
            lists[.trash] = (trash ?? []).map { GuidedItem(step: .delete($0), title: Phrase($0.url.lastPathComponent), preselected: false) }
        }
        try Task.checkCancellation()

        if mode == .thorough {
            lists[.startup] = StartupScanner(places: places).scan().compactMap { item in
                // Auf einem nicht angeschlossenen Laufwerk fehlt das Programm nur gerade.
                guard item.canRemove, item.program?.hasPrefix("/Volumes/") == false, let stamp = FileStamp(url: item.url) else { return nil }
                let removal = RemovalItem(url: item.url, title: CleanupItem.loginItem(item.owner), bytes: stamp.size, scope: .leftover, stamp: stamp, risk: .low, about: .orphan(owner: item.owner, program: item.program))
                return GuidedItem(step: .move(removal), title: Phrase(item.owner), preselected: true)
            }
            let listed = Set(lists.values.joined().map(\.url.path))
            do {
                let found = try DuplicateScanner(places: places).scan(root: places.home, minimumBytes: 1_000_000, meter: meter)
                lists[.duplicates] = found.groups.flatMap { copies(in: $0, listed: listed) }
            } catch is CancellationError { throw CancellationError() } catch { result.isPartial = true }
        }
        try Task.checkCancellation()

        result.groups = GuidedGroup.Kind.allCases.compactMap { kind in
            guard let items = lists[kind], !items.isEmpty else { return nil }
            return GuidedGroup(kind: kind, items: items.sorted { $0.bytes > $1.bytes })
        }
        return result
    }

    /// Kopien, deren Entfernen wirklich Platz bringt. Das vorgeschlagene Original wird nie angeboten.
    private func copies(in group: DuplicateGroup, listed: Set<String>) -> [GuidedItem] {
        // Steht eine Fassung schon in einem anderen Bereich, könnte sonst auch die letzte verschwinden.
        guard !group.files.contains(where: { listed.contains($0.url.path) }) else { return [] }
        return group.files.compactMap { file in
            guard file.url != group.suggestedKeeper, !group.clones.contains(file.url), !file.isInCloud else { return nil }
            var removal = RemovalItem(url: file.url, title: Phrase(file.url.lastPathComponent), bytes: file.bytes, scope: .personalFile, stamp: file.stamp)
            removal.twin = group.suggestedKeeper
            removal.risk = .low
            removal.about = .file(file.url, isInCloud: false, twin: group.suggestedKeeper.lastPathComponent)
            return GuidedItem(step: .move(removal), title: Phrase(file.url.lastPathComponent),
                              note: P("Stays: \(group.suggestedKeeper.shortPath(home: places.home))", "Bleibt erhalten: \(group.suggestedKeeper.shortPath(home: places.home))"), preselected: false)
        }
    }

    private static func kind(of kind: CleanupKind) -> GuidedGroup.Kind {
        switch kind {
        case .caches: .caches
        case .logs: .logs
        case .temporary: .temporary
        case .partials: .partials
        case .installers: .installers
        case .developer: .developer
        }
    }
}

/// Führt genau das aus, was bestätigt wurde: erst verschieben, dann Papierkorb-Objekte löschen.
struct GuidedCleaner: Sendable {
    let service: RemovalService
    let emptier: TrashEmptier

    func run(_ items: [GuidedItem], running: [RunningApp], meter: ScanMeter) -> GuidedReport {
        var report = GuidedReport(), moves: [RemovalItem] = [], deletions: [TrashItem] = [], started: [RemovalFailure] = []
        for item in items {
            switch item.step {
            case .delete(let trash): deletions.append(trash)
            case .move(let removal):
                // Zwischen Suche und Bestätigung kann ein Programm gestartet worden sein.
                if removal.scope == .cleanup, let app = Self.user(of: item, running: running) {
                    started.append(RemovalFailure(item: removal, message: P("\(app) has started running and may be using this data.", "\(app) läuft inzwischen und benutzt diese Daten vielleicht.")))
                } else { moves.append(removal) }
            }
        }
        report.removal = service.remove(moves) { done in meter.update { $0.files = done } }
        report.removal.failed += started
        let moved = moves.count, second = ScanMeter()
        meter.update { $0.files = moved }
        report.trash = emptier.delete(deletions, meter: second)
        try? service.history.markEmptied(report.trash.deleted, at: Date())
        return report
    }

    /// Löscht das eben Aufgeräumte endgültig. Alles andere im Papierkorb bleibt unberührt.
    func release(_ entries: [HistoryEntry], meter: ScanMeter) -> TrashReport {
        let restorable = Set(service.history.entries.filter(\.canRestore).map(\.id))
        let items = entries.filter { restorable.contains($0.id) }
            .map { TrashItem(url: URL(filePath: $0.trashPath), bytes: $0.bytes, stamp: $0.stamp) }
        let report = emptier.delete(items, meter: meter)
        try? service.history.markEmptied(report.deleted, at: Date())
        return report
    }

    private static func user(of item: GuidedItem, running: [RunningApp]) -> String? {
        if item.url.path.contains("/Library/Developer/") { return running.first { $0.bundleID == "com.apple.dt.Xcode" }?.name }
        return CleanupScanner.user(of: item.url.lastPathComponent, title: item.title.german, running: running)
    }
}
