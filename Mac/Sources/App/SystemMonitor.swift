import AppKit
import Observation

/// Misst nur, solange das Menüleisten-Fenster offen ist.
@Observable @MainActor
final class SystemMonitor {
    private(set) var cpu: Double?
    private(set) var memory: MemoryReading?
    private(set) var network: NetworkRate?
    private(set) var battery: BatteryReading?
    private(set) var volume: VolumeInfo?
    private(set) var heat = ProcessInfo.ThermalState.nominal

    @ObservationIgnored private let places: Places
    @ObservationIgnored private var isOpen = false
    @ObservationIgnored private var isAsleep = false
    @ObservationIgnored private var loop: Task<Void, Never>?
    @ObservationIgnored private var lastCPU: CPUTicks?
    @ObservationIgnored private var lastNetwork: (counters: NetworkCounters, at: ContinuousClock.Instant)?
    @ObservationIgnored private var lastVolume: ContinuousClock.Instant?

    init(places: Places) {
        self.places = places
        let center = NSWorkspace.shared.notificationCenter
        for (name, asleep) in [(NSWorkspace.screensDidSleepNotification, true), (NSWorkspace.screensDidWakeNotification, false),
                               (NSWorkspace.sessionDidResignActiveNotification, true), (NSWorkspace.sessionDidBecomeActiveNotification, false)] {
            center.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.isAsleep = asleep; self?.restart() }
            }
        }
    }

    func setOpen(_ open: Bool) {
        guard open != isOpen else { return }
        isOpen = open
        restart()
    }

    private var wanted: Set<Metric> { isOpen && !isAsleep ? Set(Metric.allCases) : [] }

    private func restart() {
        loop?.cancel()
        loop = nil
        // Nach einer Pause wäre der Unterschied zum alten Stand ein Mittelwert über die ganze Pause.
        lastCPU = nil
        lastNetwork = nil
        guard !wanted.isEmpty else { return }
        loop = Task { [weak self] in
            self?.measure()
            // CPU und Netzwerk brauchen zwei Stände, deshalb folgt der zweite schnell.
            try? await Task.sleep(for: .milliseconds(600))
            while !Task.isCancelled {
                guard let self else { return }
                self.measure()
                try? await Task.sleep(for: .seconds(2), tolerance: .milliseconds(400))
            }
        }
    }

    private func measure() {
        let wanted = wanted, now = ContinuousClock.now
        if wanted.contains(.cpu) {
            let ticks = SystemReader.cpu()
            if let ticks, let lastCPU { set(\.cpu, ticks.share(since: lastCPU)) } else if ticks == nil { set(\.cpu, nil) }
            lastCPU = ticks
        }
        if wanted.contains(.memory) { set(\.memory, SystemReader.memory()) }
        if wanted.contains(.network) {
            let counters = SystemReader.network()
            if let counters, let lastNetwork {
                let passed = lastNetwork.at.duration(to: now).components
                set(\.network, counters.rate(since: lastNetwork.counters, seconds: Double(passed.seconds) + Double(passed.attoseconds) / 1e18))
            } else if counters == nil { set(\.network, nil) }
            lastNetwork = counters.map { ($0, now) }
        }
        if wanted.contains(.battery) { set(\.battery, SystemReader.battery()) }
        if wanted.contains(.storage), lastVolume.map({ $0.duration(to: now) > .seconds(55) }) ?? true {
            set(\.volume, VolumeInfo.read(for: places))
            lastVolume = now
        }
        if isOpen { set(\.heat, ProcessInfo.processInfo.thermalState) }
    }

    /// Unveränderte Werte lösen kein Neuzeichnen aus.
    private func set<Value: Equatable>(_ path: ReferenceWritableKeyPath<SystemMonitor, Value>, _ value: Value) {
        if self[keyPath: path] != value { self[keyPath: path] = value }
    }
}

extension Double {
    var asPercent: String { L("\(Int((self * 100).rounded()))%", "\(Int((self * 100).rounded())) %") }
    /// Übertragungsrate, unter 1 kB/s als Ruhe.
    var asRate: String {
        switch self {
        case ..<1000: "0 kB/s"
        case ..<999_500: "\(Int((self / 1000).rounded())) kB/s"
        default: "\((self / 1_000_000).formatted(.number.precision(.fractionLength(self < 99_500_000 ? 1 : 0)).locale(Language.current.locale))) MB/s"
        }
    }
}
extension Int64 {
    var asShortSize: String {
        self >= 1_000_000_000_000 ? "\((Double(self) / 1e12).formatted(.number.precision(.fractionLength(1)).locale(Language.current.locale))) TB" : self >= 1_000_000_000 ? "\(self / 1_000_000_000) GB" : "\(self / 1_000_000) MB"
    }    /// Arbeitsspeicher zählt wie in „Über diesen Mac“ in 1024er-Schritten.
    var asMemory: String {
        let value = Double(self) / 1_073_741_824
        return value < 1 ? "\(Int((value * 1024).rounded())) MB" : "\(value.formatted(.number.precision(.fractionLength(value == value.rounded() ? 0 : 1)).locale(Language.current.locale))) GB"
    }
}
