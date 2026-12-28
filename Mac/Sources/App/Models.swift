import AppKit
import Observation
import SwiftUI

enum Screen: String, CaseIterable, Identifiable {
    case overview, guide, storage, cleanup, duplicates, cloud, apps, care, history
    var id: String { rawValue }
    var title: String {
        switch self {
        case .overview: L("Overview", "Übersicht")
        case .guide: L("Clean Up", "Bereinigen")
        case .storage: L("Storage", "Speicher")
        case .cleanup: L("Clean up by hand", "Einzeln aufräumen")
        case .duplicates: L("Duplicates", "Doppeltes")
        case .cloud: "iCloud"
        case .apps: L("Apps", "Programme")
        case .care: L("Maintenance", "Wartung")
        case .history: L("History", "Verlauf")
        }
    }
    var symbol: String {
        switch self {
        case .overview: "house"
        case .guide: "bubbles.and.sparkles"
        case .storage: "internaldrive"
        case .cleanup: "checklist"
        case .duplicates: "square.on.square"
        case .cloud: "icloud"
        case .apps: "square.grid.2x2"
        case .care: "wrench.adjustable"
        case .history: "clock.arrow.circlepath"
        }
    }
}

extension Screen {
    /// Eintrag in der Seitenleiste. „Geführt“ und „Einzeln“ sind zwei Ansichten von „Bereinigen“.
    var home: Screen { self == .cleanup ? .guide : self }
}
/// Eine Auswahl mit sichtbarem Namen in beiden Sprachen.
protocol Choice: CaseIterable, Hashable where AllCases: RandomAccessCollection { var title: String { get } }

enum CleanTab: Choice {
    case guided, single
    var title: String { switch self { case .guided: L("Guided", "Geführt"); case .single: L("One by one", "Einzeln") } }
}
enum StorageTab: Choice {
    case folders, kinds, large
    var title: String { switch self { case .folders: L("Folders", "Ordner"); case .kinds: L("File types", "Dateitypen"); case .large: L("Large files", "Große Dateien") } }
}
enum DuplicateTab: Choice {
    case exact, photos
    var title: String { switch self { case .exact: L("Identical files", "Gleiche Dateien"); case .photos: L("Similar photos", "Ähnliche Fotos") } }
}
enum AppsTab: Choice {
    case installed, startup
    var title: String { switch self { case .installed: L("Installed", "Installiert"); case .startup: L("Startup", "Autostart") } }
}
enum HistoryTab: Choice {
    case cleaned, space
    var title: String { switch self { case .cleaned: L("Cleaned up", "Aufgeräumt"); case .space: L("Free space", "Freier Speicher") } }
}

/// Ein abbrechbarer Suchlauf mit klaren Zuständen.
@Observable @MainActor
final class Scan<Value: Sendable> {
    enum State: Equatable { case idle, running, done, failed(String) }
    private(set) var state: State = .idle
    private(set) var meter = ScanMeter()
    var value: Value?
    private var task: Task<Void, Never>?

    func start(_ work: @escaping @Sendable (ScanMeter) async throws -> Value) {
        task?.cancel()
        let meter = ScanMeter()
        self.meter = meter
        state = .running
        value = nil
        task = Task {
            do {
                let result = try await inBackground { try await work(meter) }
                guard !Task.isCancelled else { return }
                value = result
                state = .done
            } catch is CancellationError {
                return
            } catch {
                guard !Task.isCancelled else { return }
                state = .failed(error.localizedDescription)
            }
        }
    }

    func cancel() {
        task?.cancel()
        task = nil
        state = .idle
    }

    func finish() async { await task?.value }
}

struct RemovalPlan {
    var title: Phrase
    var items: [RemovalItem]
    var hint: Phrase?
    var risk: Risk { items.map(\.risk).max() ?? .low }
    var bytes: Int64 { items.reduce(0) { $0 + $1.bytes } }
    var isFromCloud: Bool { items.contains { $0.scope == .cloudFile } }
}

@Observable @MainActor
final class AppModel {
    enum Flow {
        case none
        case review(RemovalPlan)
        case working(ScanMeter, total: Int, title: String)
        case finished(RemovalReport)
        case trash([TrashItem])
        case emptied(TrashReport)
    }

    static let shared = AppModel(places: .fromArguments())

    let places: Places
    let settings: AppSettings
    let policy: SafetyPolicy
    let history: HistoryStore
    let spaceHistory: SpaceHistory
    let service: RemovalService
    let monitor: SystemMonitor
    let guide = GuidedRun()
    let memory = MemoryModel()
    let cloud: CloudModel
    let cloudFiles: CloudFilesModel
    let network: NetworkModel

    var screen: Screen = .overview
    var storageTab = StorageTab.folders
    var duplicateTab = DuplicateTab.exact
    var appsTab = AppsTab.installed
    var historyTab = HistoryTab.cleaned
    var showsSettings = false
    var preview: URL?
    /// Von außen hereingegebene Dateien und Ordner, etwa per Drag and Drop oder aus dem Finder.
    var inspected: [URL] = []
    private(set) var hasFullAccess = false
    private(set) var volume: VolumeInfo?
    private(set) var historyEntries: [HistoryEntry] = []
    private(set) var spaceSamples: [SpaceSample] = []
    private(set) var flow: Flow = .none
    var alert: String?

    // Untersuchung des ganzen Macs
    private(set) var isAnalyzing = false
    private(set) var lastAnalysis: Date?
    private(set) var homeMap: StorageMap?
    private(set) var appsBytes: Int64 = 0
    private(set) var trash: [TrashItem]?
    private(set) var trashIsKnown = false
    private var analysisTask: Task<Void, Never>?

    // Speicherkarte eines Ordners
    let storage = Scan<StorageMap>()
    private(set) var storageRoot: URL
    var folderPath: [URL] = []
    var fileSelection: Set<URL> = []

    // Suchläufe
    let cleanup = Scan<[CleanupItem]>()
    var cleanupSelection: Set<URL> = []
    let duplicates = Scan<DuplicateResult>()
    var duplicateSelection: Set<URL> = []
    var duplicateFolder: URL
    var duplicateMinimum: Int64 = 1_000_000
    let photos = Scan<PhotoResult>()
    var photoSelection: Set<URL> = []

    // Programme
    private(set) var apps: [InstalledApp] = []
    private(set) var appSizes: [URL: Int64] = [:]
    private(set) var isLoadingApps = false
    var selectedApp: InstalledApp?
    let leftovers = Scan<[Leftover]>()
    var leftoverSelection: Set<URL> = []
    private(set) var startup: [StartupItem]?
    private var sizeTask: Task<Void, Never>?

    init(places: Places) {
        self.places = places
        Self.adoptOldHistory(places)
        settings = AppSettings(isDemo: places.isDemo)
        policy = SafetyPolicy(places: places)
        monitor = SystemMonitor(places: places)
        network = NetworkModel(isDemo: places.isDemo)
        cloud = CloudModel(library: places.isDemo ? SamplePhotoLibrary() : SystemPhotoLibrary())
        cloudFiles = CloudFilesModel(drive: CloudDrive(places: places, probe: places.isDemo ? SampleCloudProbe() : SystemCloudProbe()), policy: policy)
        history = HistoryStore(places: places)
        spaceHistory = SpaceHistory(places: places)
        let trasher: any Trasher = places.isDemo ? FolderTrasher(folder: places.trash) : SystemTrasher()
        service = RemovalService(policy: policy, trasher: trasher, history: history, helper: places.isDemo ? nil : FinderMover())
        storageRoot = places.home
        duplicateFolder = places.home
        guide.model = self
        readEnvironment()
        historyEntries = history.entries
        if let volume { spaceHistory.record(volume) }
        spaceSamples = spaceHistory.samples
    }

    /// Frühere Fassungen hießen „Ringel“ und „Lichtung“. Ihr Verlauf wird übernommen, damit Zurücklegen weiter klappt.
    private static func adoptOldHistory(_ places: Places) {
        let old = ["Ringel", "Lichtung"].map { places.library.appending(path: "Application Support/\($0)/verlauf.json") }
            .first { FileStamp(url: $0) != nil }
        let new = places.support.appending(path: "verlauf.json")
        guard let old, FileStamp(url: new) == nil else { return }
        try? FileManager.default.createDirectory(at: places.support, withIntermediateDirectories: true)
        try? FileManager.default.copyItem(at: old, to: new)
    }

    func refreshEnvironment() {
        let hadAccess = hasFullAccess
        readEnvironment()
        // Was vorher gesperrt war, soll nach der Freigabe nicht als „Zugriff fehlt“ stehen bleiben.
        if hasFullAccess, !hadAccess { loadTrash() }
    }

    private func readEnvironment() {
        hasFullAccess = DiskAccess.isGranted(places)
        volume = VolumeInfo.read(for: places)
    }

    func open(_ screen: Screen) { self.screen = screen }

    // MARK: Untersuchung

    /// Liest nur: Speicherkarte, Aufräum-Kandidaten, Programme und Papierkorb in einem Durchgang.
    func analyze() {
        guard !isAnalyzing else { return }
        isAnalyzing = true
        refreshEnvironment()
        scanStorage(places.home)
        scanCleanup()
        loadApps()
        loadTrash()
        let folders = places.applicationFolders
        analysisTask = Task {
            let measured = try? await inBackground { folders.reduce(Int64(0)) { $0 + Walker.measure($1).bytes } }
            await storage.finish()
            if storageRoot == places.home, let value = storage.value { homeMap = value }
            await cleanup.finish()
            while isLoadingApps { try? await Task.sleep(for: .milliseconds(50)) }
            await sizeTask?.value
            guard !Task.isCancelled else { return }
            appsBytes = measured ?? 0
            isAnalyzing = false
            lastAnalysis = Date()
            if let volume { spaceHistory.record(volume); spaceSamples = spaceHistory.samples }
            SystemBridge.analysisFinished(self)
        }
    }

    func cancelAnalysis() {
        analysisTask?.cancel()
        storage.cancel()
        cleanup.cancel()
        isAnalyzing = false
    }

    var suggestions: [Suggestion] {
        guard lastAnalysis != nil else { return [] }
        return Advisor.suggestions(cleanup: visibleCleanup, map: homeMap, trash: trash, apps: apps, appSizes: appSizes)
    }

    func follow(_ suggestion: Suggestion) {
        switch suggestion.kind {
        case .rebuildable:
            cleanupSelection = Set(visibleCleanup.filter { $0.risk == .low }.map(\.url))
            screen = .cleanup
        case .installers: screen = .cleanup
        case .trash: screen = .care
        case .oldFiles:
            if storageRoot != places.home { scanStorage(places.home) }
            storageTab = .large
            screen = .storage
        case .unusedApps:
            appsTab = .installed
            screen = .apps
        }
    }

    func scanStorage(_ root: URL) {
        storageRoot = root
        folderPath = []
        fileSelection = []
        let mapper = StorageMapper(places: places), access = hasFullAccess
        storage.start { try mapper.scan(root: root, fullAccess: access, meter: $0) }
        if root == places.home {
            homeMap = nil
            Task {
                await storage.finish()
                if storageRoot == places.home, let value = storage.value { homeMap = value }
            }
        }
    }

    func usage(_ category: StorageCategory) -> Int64 {
        guard let homeMap else { return 0 }
        return homeMap.usage(of: category, in: places) + (category == .apps ? max(0, appsBytes - homeMap.usage(of: .apps, in: places)) : 0)
    }

    // MARK: Suchläufe

    var runningApps: [RunningApp] {
        if places.isDemo { return [RunningApp(bundleID: "com.example.rippleradio", name: "Ripple Radio")] }
        return NSWorkspace.shared.runningApplications.compactMap { app in
            guard let id = app.bundleIdentifier, app.activationPolicy != .prohibited else { return nil }
            return RunningApp(bundleID: id, name: app.localizedName ?? id)
        }
    }

    /// Im einfachen Modus fehlt, was Fachwissen braucht.
    var visibleCleanup: [CleanupItem] {
        (cleanup.value ?? []).filter { !settings.simpleMode || $0.kind != .developer }
    }

    /// Unsicher zugeordnete oder persönliche Reste zeigt der einfache Modus nicht an.
    var visibleLeftovers: [Leftover] {
        (leftovers.value ?? []).filter { !settings.simpleMode || $0.risk != .high }
    }

    func scanCleanup() {
        cleanupSelection = []
        let scanner = CleanupScanner(places: places), running = runningApps, places = places
        cleanup.start { meter in
            var names: [String: String] = [:]
            for app in AppScanner(places: places).installed() where !app.bundleID.isEmpty { names[app.bundleID.lowercased()] = app.name }
            return try scanner.scan(running: running, names: names, meter: meter)
        }
    }

    func scanDuplicates() {
        duplicateSelection = []
        let scanner = DuplicateScanner(places: places), root = duplicateFolder, minimum = duplicateMinimum
        duplicates.start { try scanner.scan(root: root, minimumBytes: minimum, meter: $0) }
    }

    func scanPhotos() {
        photoSelection = []
        let scanner = SimilarPhotoScanner(places: places), root = duplicateFolder
        photos.start { try scanner.scan(root: root, meter: $0) }
    }

    /// Fragt nach einem Ordner und lehnt geschützte Orte mit einer Erklärung ab.
    func chooseFolder(_ apply: (URL) -> Void) {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.prompt = L("Look at this folder", "Diesen Ordner ansehen")
        panel.directoryURL = places.home
        guard panel.runModal() == .OK, let url = panel.url else { return }
        if isSearchable(url) { apply(url) }
    }

    func isSearchable(_ url: URL) -> Bool {
        if (try? policy.checkSearchFolder(url)) != nil { return true }
        alert = L("“\(url.lastPathComponent)” can’t be scanned. Choose a folder in your home folder or on an external drive.", "„\(url.lastPathComponent)“ kann nicht untersucht werden. Wähle einen Ordner in deinem Benutzerordner oder auf einem externen Laufwerk.")
        return false
    }

    // MARK: Papierkorb

    func loadTrash() {
        let emptier = TrashEmptier(places: places)
        Task {
            trash = (try? await inBackground { emptier.contents() }) ?? nil
            trashIsKnown = true
        }
    }

    /// Liest den Inhalt neu ein und zeigt ihn, bevor irgendetwas gelöscht werden kann.
    func reviewTrash() {
        let emptier = TrashEmptier(places: places)
        Task {
            trash = (try? await inBackground { emptier.contents() }) ?? nil
            trashIsKnown = true
            if let trash, !trash.isEmpty { flow = .trash(trash) }
        }
    }

    func confirmEmptying() {
        guard case .trash(let items) = flow else { return }
        let meter = ScanMeter(), emptier = TrashEmptier(places: places)
        flow = .working(meter, total: items.count, title: L("Emptying Trash", "Papierkorb wird geleert"))
        Task {
            let report = await Task.detached { emptier.delete(items, meter: meter) }.value
            try? history.markEmptied(report.deleted, at: Date())
            trashChanged()
            flow = .emptied(report)
        }
    }

    /// Nach jedem endgültigen Löschen: Verlauf, freier Platz und Papierkorb neu einlesen.
    func trashChanged() {
        historyEntries = history.entries
        refreshEnvironment()
        if let volume { spaceHistory.record(volume); spaceSamples = spaceHistory.samples }
        loadTrash()
    }

    // MARK: Autostart

    func loadStartup() {
        let scanner = StartupScanner(places: places), appScanner = AppScanner(places: places)
        Task { startup = (try? await inBackground { scanner.scan(apps: appScanner.installed()) }) ?? [] }
    }

    func setPaused(_ item: StartupItem, _ pause: Bool) {
        guard item.canPause else { return }
        let command = StartupScanner.command(pause: pause, label: item.label), demo = places.isDemo
        Task {
            do {
                try await inBackground { if !demo { try CommandRunner.run(command) } }
                if let index = startup?.firstIndex(where: { $0.id == item.id }) { startup?[index].isPaused = pause }
            } catch { alert = L("That didn’t work: \(error.localizedDescription)", "Das hat nicht geklappt: \(error.localizedDescription)") }
        }
    }

    func reviewOrphan(_ item: StartupItem) {
        guard item.canRemove, let stamp = FileStamp(url: item.url) else { return }
        review(RemovalPlan(title: P("Remove this leftover entry?", "Verwaisten Eintrag entfernen?"), items: [
            RemovalItem(url: item.url, title: CleanupItem.loginItem(item.owner), bytes: Int64(stamp.size), scope: .leftover, stamp: stamp,
                        note: P("The app it belongs to is gone. This entry leads nowhere.", "Das zugehörige Programm gibt es nicht mehr. Der Eintrag läuft ins Leere."), risk: .low,
                        about: .orphan(owner: item.owner, program: item.program))]))
    }

    // MARK: Von außen geöffnet

    func inspect(_ urls: [URL]) {
        let files = urls.filter(\.isFileURL)
        guard !files.isEmpty else { return }
        guard case .none = flow else { alert = L("Close the open window first.", "Schließe zuerst das offene Fenster."); return }
        settings.introDone = true
        showsSettings = false
        inspected = files
    }

    func openApp(at url: URL) {
        appsTab = .installed
        screen = .apps
        let path = url.resolvingSymlinksInPath().path
        Task {
            loadApps()
            while isLoadingApps { try? await Task.sleep(for: .milliseconds(50)) }
            if let app = apps.first(where: { $0.url.resolvingSymlinksInPath().path == path }) { select(app) }
            else { alert = L("“\(url.deletingPathExtension().lastPathComponent)” isn’t in the “Applications” folder, or it’s part of macOS.", "„\(url.deletingPathExtension().lastPathComponent)“ liegt nicht im Ordner „Programme“ oder gehört zu macOS.") }
        }
    }

    // MARK: Programme

    func loadApps() {
        guard !isLoadingApps else { return }
        isLoadingApps = true
        let scanner = AppScanner(places: places)
        Task {
            apps = (try? await inBackground { scanner.installed() }) ?? []
            isLoadingApps = false
            if let selected = selectedApp, !apps.contains(selected) { select(nil) }
            sizeTask?.cancel()
            let pending = apps.filter { appSizes[$0.url] == nil }
            sizeTask = Task {
                for app in pending {
                    guard let size = try? await inBackground({ Walker.measure(app.url).bytes }), !Task.isCancelled else { return }
                    appSizes[app.url] = size
                }
            }
        }
    }

    func select(_ app: InstalledApp?) {
        selectedApp = app
        leftoverSelection = []
        leftovers.cancel()
        leftovers.value = nil
        guard let app else { return }
        let scanner = AppScanner(places: places), all = apps
        leftovers.start { try scanner.leftovers(of: app, among: all, meter: $0) }
    }

    func isRunning(_ app: InstalledApp) -> Bool {
        if places.isDemo { return app.bundleID == "com.example.rippleradio" }
        return NSWorkspace.shared.runningApplications.contains { $0.bundleURL?.standardizedFileURL.path == app.url.standardizedFileURL.path }
    }

    func quit(_ app: InstalledApp) {
        for running in NSWorkspace.shared.runningApplications where running.bundleURL?.standardizedFileURL.path == app.url.standardizedFileURL.path {
            running.terminate()
        }
    }

    // MARK: Entfernen

    func review(_ plan: RemovalPlan) {
        guard !plan.items.isEmpty, !isBlockedByRunningApp(plan) else { return }
        flow = .review(plan)
    }

    private func isBlockedByRunningApp(_ plan: RemovalPlan) -> Bool {
        guard let app = selectedApp, plan.items.contains(where: { $0.scope == .app && $0.url == app.url }), isRunning(app) else { return false }
        alert = L("“\(app.name)” is still running. Quit it, then try again.", "„\(app.name)“ läuft noch. Beende das Programm und versuche es dann erneut.")
        return true
    }

    func closeFlow() { flow = .none }

    func confirmRemoval() {
        guard case .review(let plan) = flow else { return }
        // Das Programm könnte inzwischen gestartet worden sein.
        if isBlockedByRunningApp(plan) {
            flow = .none
            return
        }
        let meter = ScanMeter(), service = service
        flow = .working(meter, total: plan.items.count, title: L("Moving to the Trash", "Wird in den Papierkorb gelegt"))
        Task {
            let report = await Task.detached(priority: .userInitiated) {
                service.remove(plan.items) { done in meter.update { $0.files = done } }
            }.value
            finish(report)
        }
    }

    /// Lässt macOS die nötige Freigabe einholen, statt Rechte zu umgehen.
    func retryWithFinder(_ report: RemovalReport) {
        let blocked = report.failed.count(where: \.needsPermission), meter = ScanMeter(), service = service
        flow = .working(meter, total: blocked, title: L("Finder is moving it", "Der Finder verschiebt"))
        Task {
            finish(await Task.detached(priority: .userInitiated) { service.retry(report) { done in meter.update { $0.files = done } } }.value)
        }
    }

    private func finish(_ report: RemovalReport) {
        absorb(report)
        flow = .finished(report)
    }

    /// Nimmt Entferntes aus allen angezeigten Ergebnissen.
    func absorb(_ report: RemovalReport) {
        let gone = Set(report.removed.map { URL(filePath: $0.originalPath).path })
        func isGone(_ url: URL) -> Bool { gone.contains(url.path) }
        cleanup.value?.removeAll { isGone($0.url) }
        cleanupSelection = cleanupSelection.filter { !isGone($0) }
        let sizes = Dictionary(report.removed.map { (URL(filePath: $0.originalPath).path, $0.macBytes) }, uniquingKeysWith: max)
        storage.value?.remove(gone, bytes: sizes)
        homeMap?.remove(gone, bytes: sizes)
        fileSelection = fileSelection.filter { !isGone($0) }
        if var result = photos.value {
            for index in result.groups.indices {
                result.groups[index].photos.removeAll { isGone($0.url) }
                if isGone(result.groups[index].best), let first = result.groups[index].photos.first { result.groups[index].best = first.url }
            }
            result.groups.removeAll { $0.photos.count < 2 }
            photos.value = result
        }
        photoSelection = photoSelection.filter { !isGone($0) }
        if var result = duplicates.value {
            for index in result.groups.indices { result.groups[index].files.removeAll { isGone($0.url) } }
            result.groups.removeAll { $0.files.count < 2 }
            duplicates.value = result
        }
        duplicateSelection = duplicateSelection.filter { !isGone($0) }
        cloudFiles.absorb(gone)
        leftovers.value?.removeAll { isGone($0.url) }
        leftoverSelection = leftoverSelection.filter { !isGone($0) }
        if apps.contains(where: { isGone($0.url) }) { loadApps() }
        historyEntries = history.entries
        if startup != nil { loadStartup() }
        loadTrash()
        refreshEnvironment()
    }

    func restore(_ entries: [HistoryEntry]) {
        var problems: [String] = [], locked: [HistoryEntry] = []
        for entry in entries {
            do { try service.restore(entry) }
            catch Obstacle.owner where !places.isDemo { locked.append(entry) }
            catch { problems.append("\(entry.name): \(error.localizedDescription)") }
        }
        restored(entries.count - problems.count - locked.count, problems)
        guard !locked.isEmpty else { return }
        // Der Finder fragt nach dem Passwort. Solange bleibt die App bedienbar.
        let service = service, waiting = locked
        Task {
            let late = await Task.detached(priority: .userInitiated) {
                waiting.compactMap { entry -> String? in
                    do { try service.restore(entry, asksFinder: true); return nil } catch { return "\(entry.name): \(error.localizedDescription)" }
                }
            }.value
            restored(waiting.count - late.count, late)
        }
    }

    private func restored(_ count: Int, _ problems: [String]) {
        historyEntries = history.entries
        if !problems.isEmpty { alert = problems.prefix(4).joined(separator: "\n\n") }
        // Alte Ergebnisse stimmen nach dem Zurücklegen nicht mehr.
        if count > 0 {
            cleanup.cancel(); cleanup.value = nil
            storage.cancel(); storage.value = nil
            duplicates.cancel(); duplicates.value = nil
            photos.cancel(); photos.value = nil
            cloudFiles.forget()
            loadTrash()
            if startup != nil { loadStartup() }
            if !apps.isEmpty { loadApps() }
        }
        refreshEnvironment()
    }

    /// Bericht der laufenden Sitzung, sofern schon etwas entfernt wurde.
    var currentReport: SessionReport? {
        SessionReport.group(historyEntries.filter { $0.session == service.session }).first
    }

    func openTrash() { NSWorkspace.shared.open(places.trash) }
    func reveal(_ url: URL) { NSWorkspace.shared.activateFileViewerSelecting([url]) }

    func openSettings(_ address: String) {
        if let url = URL(string: address) { NSWorkspace.shared.open(url) }
    }
}
