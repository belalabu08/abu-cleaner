import Foundation
import Observation

/// Zustand der Ansicht „Dateien“ in iCloud Drive.
@Observable @MainActor
final class CloudFilesModel {
    enum Stage { case none, review([CloudFile]), working(ScanMeter, Int), done(OffloadReport) }

    let drive: CloudDrive
    let policy: SafetyPolicy
    let scan = Scan<CloudListing>()
    var arrangement = CloudFileArrangement()
    var selection: Set<URL> = []
    private(set) var stage = Stage.none

    init(drive: CloudDrive, policy: SafetyPolicy) { self.drive = drive; self.policy = policy }

    func load() {
        selection = []
        let drive = drive
        scan.start { try drive.scan(meter: $0) }
    }

    /// Nach dem Zurücklegen stimmt die Liste nicht mehr.
    func forget() { scan.cancel(); scan.value = nil; selection = [] }

    // MARK: Ansicht

    var files: [CloudFile] { scan.value?.files ?? [] }
    /// Was tatsächlich gilt. Weicht nur ab, wenn es zur Wahl nichts mehr gibt.
    var active: CloudFileArrangement { arrangement.fitting(files) }
    var shown: [CloudFile] { active.apply(to: files) }

    /// Alles Ausgewählte, auch was der Filter gerade ausblendet.
    var chosen: [CloudFile] { CloudFileArrangement(order: active.order).apply(to: files.filter { selection.contains($0.url) }) }

    // MARK: Nur vom Mac entfernen

    func reviewOffload(_ files: [CloudFile]) {
        let ready = files.filter(\.canOffload)
        if !ready.isEmpty { stage = .review(ready) }
    }
    func close() { if case .working = stage { return }; stage = .none }

    func confirmOffload() {
        guard case .review(let files) = stage else { return }
        let meter = ScanMeter(), drive = drive, policy = policy
        stage = .working(meter, files.count)
        Task {
            let report = await Task.detached(priority: .userInitiated) { drive.offload(files, policy: policy, meter: meter) }.value
            if var listing = scan.value {
                for index in listing.files.indices where report.done.contains(listing.files[index].url) {
                    listing.files[index].isLocal = false
                    listing.files[index].localBytes = 0
                }
                scan.value = listing
            }
            selection.subtract(report.done)
            stage = .done(report)
        }
    }

    /// Nimmt überall Gelöschtes aus der Liste.
    func absorb(_ gone: Set<String>) {
        scan.value?.files.removeAll { gone.contains($0.url.path) }
        selection = selection.filter { !gone.contains($0.path) }
    }
}
