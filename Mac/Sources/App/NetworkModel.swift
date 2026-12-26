import Foundation
import Network
import Observation

/// Netzwerktest für das Menüleisten-Fenster. Läuft nur auf Klick, nie von allein.
@Observable @MainActor
final class NetworkModel {
    enum State: Equatable { case idle, asking, running, done(NetworkReport), failed(NetworkFailure) }

    private(set) var state = State.idle
    var isRunning: Bool { state == .running }
    @ObservationIgnored private let isDemo: Bool
    @ObservationIgnored private var task: Task<Void, Never>?
    @ObservationIgnored private var path: NWPathMonitor?
    /// Ergebnisse eines abgebrochenen Laufs dürfen den nächsten nicht überschreiben.
    @ObservationIgnored private var run = 0

    init(isDemo: Bool) { self.isDemo = isDemo }

    /// `evenIfCostly`: Im Hotspot fragt der Test zuerst, weil er viel Datenvolumen verbraucht.
    func start(evenIfCostly: Bool = false) {
        guard !isRunning else { return }
        run += 1
        let current = run
        state = .running
        if isDemo, !Self.wish.contains("echt") { return rehearse(current, evenIfCostly) }
        let monitor = NWPathMonitor()
        path = monitor
        monitor.pathUpdateHandler = { [weak self] path in
            let isOnline = path.status != .unsatisfied, isCostly = path.isExpensive || path.isConstrained
            Task { @MainActor in self?.pathChanged(current, isOnline: isOnline, isCostly: isCostly && !evenIfCostly) }
        }
        monitor.start(queue: .global(qos: .userInitiated))
    }

    /// Meldet sich sofort nach dem Start und danach bei jeder Änderung, also auch, wenn die Verbindung mittendrin abreißt.
    private func pathChanged(_ current: Int, isOnline: Bool, isCostly: Bool) {
        guard current == run, isRunning else { return }
        if !isOnline { return finish(current, .failed(.offline)) }
        if isCostly { return finish(current, .asking) }
        guard task == nil else { return }
        task = Task {
            do { finish(current, .done(try await inBackground { try NetworkTest().run() })) }
            catch let failure as NetworkFailure { finish(current, .failed(failure)) }
            catch { finish(current, .idle) }
        }
    }

    private func finish(_ current: Int, _ result: State) {
        guard current == run else { return }
        run += 1
        path?.cancel(); path = nil
        task?.cancel(); task = nil
        Motion.run { state = result }
    }

    func cancel() { if isRunning { finish(run, .idle) } }

    /// Beim nächsten Öffnen kann das Netz ein anderes sein. Ein laufender Test endet zuerst.
    func forget() { if !isRunning { state = .idle } }

    private static var wish: String { CommandLine.arguments.firstIndex(of: "--netz").flatMap { CommandLine.arguments.dropFirst($0 + 1).first } ?? "" }

    /// Demo ohne Internet: „--netz schwach“, „mittel“, „gut“, „hotspot“, „offline“, „server“ oder „fehler“. „echt“ misst wirklich.
    private func rehearse(_ current: Int, _ evenIfCostly: Bool) {
        let result: State = switch Self.wish {
        case "schwach": .done(NetworkReport(down: 3.1e6, up: 0.8e6, delay: 96, signal: -83, isWireless: true))
        case "mittel": .done(NetworkReport(down: 180e6, up: 2.4e6, delay: 31, signal: -58, isWireless: true))
        case "gut": .done(NetworkReport(down: 61e6, up: 12e6, delay: 24))
        case "hotspot" where !evenIfCostly: .asking
        case "offline": .failed(.offline)
        case "server": .failed(.unreachable)
        case "fehler": .failed(.failed)
        default: .done(NetworkReport(down: 314e6, up: 88e6, delay: 18, signal: -52, isWireless: true))
        }
        let isShort = result == .asking || result == .failed(.offline)
        task = Task {
            try? await Task.sleep(for: .seconds(isShort ? 0.1 : 3))
            if !Task.isCancelled { finish(current, result) }
        }
    }
}
