import AppKit
import Observation

extension CleanMode {
    var title: String { self == .quick ? L("Quick", "Schnell") : L("Deep", "Gründlich") }
    var symbol: String { self == .quick ? "bolt" : "wand.and.rays" }
    var summary: String {
        switch self {
        case .quick: L("Usually under 30 seconds", "Meist unter 30 Sekunden")
        case .thorough: L("Finds more, takes a few minutes", "Findet mehr, dauert Minuten")
        }
    }
}

/// Ablauf der geführten Bereinigung: wählen, suchen, ansehen und bestätigen, Ergebnis.
@Observable @MainActor
final class GuidedRun {
    enum Step { case choose, search, clean(ScanMeter, total: Int), done }

    private(set) var step = Step.choose
    private(set) var mode = CleanMode.quick
    let scan = Scan<GuidedFindings>()
    var selection: Set<URL> = []
    private(set) var report = GuidedReport()
    /// Ergebnis von „Platz freigeben“.
    private(set) var released: TrashReport?
    private(set) var isStopping = false
    private(set) var isReleasing = false
    @ObservationIgnored weak var model: AppModel?
    @ObservationIgnored private var task: Task<GuidedReport, Never>?

    var isCleaning: Bool { if case .clean = step { true } else { isReleasing } }
    var isBusy: Bool { isCleaning || scan.state == .running }
    var findings: GuidedFindings { scan.value ?? GuidedFindings() }
    var chosen: [GuidedItem] { findings.items.filter { selection.contains($0.url) } }
    /// Aufgeräumtes, das noch im Papierkorb liegt.
    var restorable: [HistoryEntry] {
        let ids = Set(report.removal.removed.map(\.id))
        return (model?.historyEntries ?? []).filter { ids.contains($0.id) && $0.canRestore }
    }

    func start(_ mode: CleanMode) {
        guard let model, !isBusy else { return }
        self.mode = mode
        report = GuidedReport()
        released = nil
        selection = []
        step = .search
        let scanner = GuidedScanner(places: model.places), running = model.runningApps, developer = !model.settings.simpleMode
        scan.start { try scanner.scan(mode, running: running, includesDeveloper: developer, meter: $0) }
        Task {
            await scan.finish()
            if scan.state == .done { selection = findings.preselection }
        }
    }

    /// Zurück zur Auswahl der Variante. Bricht eine laufende Suche ab.
    func reset() {
        guard !isCleaning else { return }
        scan.cancel()
        scan.value = nil
        selection = []
        step = .choose
    }

    /// Einziger Weg zum Entfernen, nur über den Knopf unter der Liste.
    func confirm() {
        guard let model, case .search = step, scan.state == .done, !chosen.isEmpty else { return }
        let items = chosen, meter = ScanMeter(), running = model.runningApps
        let cleaner = GuidedCleaner(service: model.service, emptier: TrashEmptier(places: model.places))
        isStopping = false
        step = .clean(meter, total: items.count)
        let work = Task.detached(priority: .userInitiated) { cleaner.run(items, running: running, meter: meter) }
        task = work
        Task {
            report = await work.value
            model.absorb(report.removal)
            if !report.trash.deleted.isEmpty { model.trashChanged() }
            scan.value = nil
            selection = []
            step = .done
        }
    }

    /// Hält nach dem laufenden Objekt an. Was schon erledigt ist, steht im Ergebnis.
    func stop() {
        isStopping = true
        task?.cancel()
    }

    func undo() {
        guard let model, !isBusy else { return }
        model.restore(restorable)
        if restorable.isEmpty { reset() }
    }

    /// Löscht das eben Aufgeräumte endgültig, nach eigener Bestätigung.
    func release() {
        guard let model, !isBusy, !restorable.isEmpty else { return }
        let entries = restorable, cleaner = GuidedCleaner(service: model.service, emptier: TrashEmptier(places: model.places))
        isReleasing = true
        Task {
            released = await Task.detached(priority: .userInitiated) { cleaner.release(entries, meter: ScanMeter()) }.value
            isReleasing = false
            model.trashChanged()
        }
    }
}
