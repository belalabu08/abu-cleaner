import AppKit
import Observation

struct MemoryApp: Identifiable, Equatable {
    let id: pid_t
    let name: String
    let path: String
    let bytes: Int64
}

/// RAM-Bereinigung und die Liste der größten Programme für das Menüleisten-Fenster.
@Observable @MainActor
final class MemoryModel {
    enum State: Equatable { case idle, running, done(MemoryReport), failed }
    enum Quitting: Equatable { case asking, waiting, stillOpen }

    private(set) var state = State.idle
    private(set) var apps: [MemoryApp] = []
    private(set) var quitting: [pid_t: Quitting] = [:]
    /// Gemessener Unterschied nach dem letzten beendeten Programm.
    private(set) var freedByQuitting: Int64?
    @ObservationIgnored var relief = MemoryRelief()
    @ObservationIgnored private var task: Task<Void, Never>?

    func clean() {
        guard state != .running else { return }
        state = .running
        let relief = relief
        task = Task {
            let report = try? await inBackground { try relief.run() }
            guard !Task.isCancelled else { return }
            state = (report ?? nil).map { .done($0) } ?? .failed
        }
    }

    /// Beim nächsten Öffnen beginnt alles frisch. Eine laufende Bereinigung endet zuerst.
    func forget() {
        if state != .running { state = .idle }
        quitting = quitting.filter { $0.value == .waiting }
        freedByQuitting = nil
    }

    func loadApps() async {
        let own = ProcessInfo.processInfo.processIdentifier
        let running = NSWorkspace.shared.runningApplications.filter {
            $0.activationPolicy == .regular && $0.processIdentifier != own && $0.bundleIdentifier != Bundle.main.bundleIdentifier && $0.bundleIdentifier != "com.apple.finder"
        }.compactMap { app in app.bundleURL.map { (app.processIdentifier, app.localizedName ?? $0.deletingPathExtension().lastPathComponent, $0.path) } }
        let list = try? await inBackground {
            let processes = ProcessMemory.all()
            return running.map { MemoryApp(id: $0.0, name: $0.1, path: $0.2, bytes: ProcessMemory.sum(processes, inside: $0.2)) }
                .filter { $0.bytes > 0 }.sorted { $0.bytes > $1.bytes }
        }
        guard let list, !Task.isCancelled else { return }
        apps = Array(list.prefix(6))
    }

    func ask(_ app: MemoryApp) { quitting = quitting.filter { $0.value != .asking }; quitting[app.id] = .asking }
    func keep(_ app: MemoryApp) { quitting[app.id] = nil }

    /// Beendet wie über das Menü des Programms. Bei Ungesichertem fragt das Programm selbst nach.
    func quit(_ app: MemoryApp) {
        guard quitting[app.id] == .asking, let running = NSRunningApplication(processIdentifier: app.id), running.bundleURL?.path == app.path else { return }
        let before = SystemReader.memory()?.used
        quitting[app.id] = .waiting
        freedByQuitting = nil
        running.terminate()
        Task {
            for step in 0..<40 where !running.isTerminated {
                try? await Task.sleep(for: .milliseconds(250))
                // Vermutlich wartet eine Rückfrage zum Sichern. Sie soll zu sehen sein.
                if step == 10, !running.isTerminated { running.activate() }
            }
            guard running.isTerminated else { quitting[app.id] = .stillOpen; return }
            quitting[app.id] = nil
            Motion.run { apps.removeAll { $0.id == app.id } }
            try? await Task.sleep(for: .seconds(1.5))
            if let before, let after = SystemReader.memory()?.used { freedByQuitting = max(0, before - after) }
            await loadApps()
        }
    }
}
