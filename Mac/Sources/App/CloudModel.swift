import Foundation
import Observation

enum CloudTab: Choice {
    case copies, all, files
    var title: String { switch self { case .copies: L("Copies", "Kopien"); case .all: L("All photos", "Alle Fotos"); case .files: L("Files", "Dateien") } }
}

extension CopyKind: Choice {
    var title: String { self == .photos ? L("Photo copies", "Foto-Kopien") : L("Video copies", "Video-Kopien") }
}

/// Zustand des Bereichs „iCloud“: die ganze Mediathek, ihre Kopien und was davon ausgewählt ist.
@Observable @MainActor
final class CloudModel {
    enum Stage {
        case none, review([LibraryPhoto]), working(Int), done(gone: Int, bytes: Int64?, stayed: Int), failed(String)
    }

    let library: any PhotoLibrary
    var tab = CloudTab.copies
    var copyKind = CopyKind.photos
    var arrangement = PhotoArrangement()
    let all = Scan<[LibraryPhoto]>()
    let copies = Scan<PhotoCopyResult>()
    /// Jede Ansicht hat ihre eigene Auswahl, sonst könnte „Alle Fotos“ die Fassung mitnehmen, die bei den Kopien bleiben soll.
    var selection: Set<String> = []
    var copySelection: Set<String> = []
    private(set) var isDenied = false
    private(set) var stage = Stage.none

    init(library: any PhotoLibrary) { self.library = library }

    // MARK: Suchen

    func load() {
        selection = []
        let library = library
        ask { self.all.start { try library.photos(meter: $0) } }
    }

    func compare() {
        copySelection = []
        let finder = PhotoCopyFinder(library: library)
        ask { self.copies.start { try await finder.scan(meter: $0) } }
    }

    private func ask(_ start: @escaping () -> Void) {
        Task {
            isDenied = !(await library.requestAccess())
            if !isDenied { start() }
        }
    }

    // MARK: Ansicht

    private struct Shown { let arrangement: PhotoArrangement; let source: ScanMeter; let count: Int; let photos: [LibraryPhoto]; let ids: Set<String>; let counts: [(filter: PhotoArrangement.Filter, count: Int)] }
    @ObservationIgnored private var cache: Shown?

    /// Die ganze Sammlung, gefiltert und sortiert. Neu gerechnet wird nur, wenn sich etwas ändert.
    private var current: Shown {
        let photos = all.value ?? [], wanted = fitting(arrangement, photos)
        if let cache, cache.arrangement == wanted, cache.source === all.meter, cache.count == photos.count { return cache }
        let shown = wanted.apply(to: photos), new = Shown(arrangement: wanted, source: all.meter, count: photos.count, photos: shown, ids: Set(shown.map(\.id)),
                                                               counts: PhotoArrangement.Filter.allCases.map { filter in (filter, photos.count(where: filter.matches)) })
        cache = new
        return new
    }
    var shown: [LibraryPhoto] { current.photos }
    /// Alle Filter, auch solche ohne Treffer, damit man sieht, was es gibt.
    var filterCounts: [(filter: PhotoArrangement.Filter, count: Int)] { current.counts }
    /// Was tatsächlich gilt. Weicht nur ab, wenn es zur Wahl nichts mehr gibt.
    var active: PhotoArrangement { current.arrangement }

    private func fitting(_ wish: PhotoArrangement, _ photos: [LibraryPhoto]) -> PhotoArrangement {
        var fit = wish
        if !photos.contains(where: { wish.filter.matches($0) }) { fit.filter = .all }
        let kind = photos.filter(fit.filter.matches), known = PhotoArrangement.orders(in: kind)
        if fit.period != .any, !kind.contains(where: { fit.period.matches($0) }) { fit.period = .any }
        if !known.contains(fit.order), !photos.isEmpty { fit.order = known.contains(.largest) ? .largest : .newest }
        return fit
    }

    // MARK: Auswahl

    /// Alles Ausgewählte, auch was der Filter gerade ausblendet, in der gewählten Reihenfolge.
    var chosen: [LibraryPhoto] { PhotoArrangement(order: active.order).apply(to: (all.value ?? []).filter { selection.contains($0.id) }) }
    /// Ausgewählt, aber vom Filter gerade ausgeblendet.
    var hiddenCount: Int { selection.subtracting(current.ids).count }
    var isEverythingShownChosen: Bool { current.ids.isSubset(of: selection) }
    func chooseShown() { selection.formUnion(current.ids) }

    /// Gruppen des gewählten Bereichs. Auswählen und Löschen betreffen immer nur, was hier zu sehen ist.
    var copyGroups: [PhotoCopyGroup] { copies.value?[copyKind].groups ?? [] }
    var chosenCopies: [LibraryPhoto] { copyGroups.flatMap(\.photos).filter { copySelection.contains($0.id) } }
    /// Nur Fassungen derselben Aufnahme, nie bloß Ähnliches.
    func chooseCopies() { clearCopies(); for group in copyGroups { copySelection.formUnion(group.copies) } }
    func clearCopies() { copySelection.subtract(copyGroups.flatMap(\.photos).map(\.id)) }
    /// Das letzte freie Foto einer Gruppe bleibt immer.
    func isKept(_ photo: LibraryPhoto, in group: PhotoCopyGroup) -> Bool {
        !copySelection.contains(photo.id) && group.photos.count { !copySelection.contains($0.id) } == 1
    }
    func toggleCopy(_ photo: LibraryPhoto, in group: PhotoCopyGroup) {
        if !isKept(photo, in: group) { copySelection.formSymmetricDifference([photo.id]) }
    }

    /// Bekannte Größe der sicheren Kopien, für die Seitenleiste.
    var spareBytes: Int64 { (copies.value?.groups ?? []).reduce(0) { sum, group in sum + group.photos.filter { group.copies.contains($0.id) }.reduce(0) { $0 + ($1.bytes ?? 0) } } }

    // MARK: Löschen

    func review(_ photos: [LibraryPhoto]) { if !photos.isEmpty { stage = .review(photos) } }
    func close() { if case .working = stage { return }; stage = .none }

    /// Löscht genau das, was die Rückfrage gezeigt hat.
    func confirm() {
        guard case .review(let photos) = stage else { return }
        stage = .working(photos.count)
        let library = library
        Task {
            do {
                let gone = try await library.delete(photos.map(\.id))
                absorb(gone)
                let removed = photos.filter { gone.contains($0.id) }
                stage = .done(gone: removed.count, bytes: Self.bytes(removed), stayed: photos.count - removed.count)
            } catch is CancellationError {
                stage = .review(photos) // Die Rückfrage von macOS wurde abgelehnt, nichts ist passiert.
            } catch { stage = .failed(error.localizedDescription) }
        }
    }

    private func absorb(_ gone: Set<String>) {
        guard !gone.isEmpty else { return }
        all.value?.removeAll { gone.contains($0.id) }
        selection.subtract(gone)
        if var result = copies.value {
            for kind in CopyKind.allCases {
                for index in result[kind].groups.indices { result[kind].groups[index].photos.removeAll { gone.contains($0.id) } }
                result[kind].groups.removeAll { $0.photos.count < 2 }
            }
            copies.value = result
        }
        let left = Set((copies.value?.groups ?? []).flatMap(\.photos).map(\.id))
        copySelection.formIntersection(left)
        // Es bleibt weiter in jeder Gruppe eine Fassung übrig, auch wenn „Alle Fotos“ die bisherige gelöscht hat.
        for group in copies.value?.groups ?? [] where group.photos.allSatisfy({ copySelection.contains($0.id) }) { copySelection.remove(group.best.id) }
    }

    /// Summe der bekannten Größen, `nil` wenn keine bekannt ist.
    static func bytes(_ photos: [LibraryPhoto]) -> Int64? {
        let known = photos.compactMap(\.bytes)
        return known.isEmpty ? nil : known.reduce(0, +)
    }
}
