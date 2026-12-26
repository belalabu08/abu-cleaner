import Foundation

/// Ergebnis einer RAM-Bereinigung: zwei Messungen, nichts Geschätztes.
struct MemoryReport: Equatable, Sendable {
    var before: Int64
    var after: Int64
    /// macOS meldete schon vorher Speicherdruck. Dann hilft nur, Programme zu beenden.
    var wasUnderPressure = false
    var freed: Int64 { max(0, before - after) }
    /// Kleinere Unterschiede entstehen auch von allein.
    var isNoticeable: Bool { freed >= 100_000_000 }
}

/// Bittet macOS um Speicher und gibt ihn sofort zurück. Dafür wirft macOS entbehrliche Puffer weg und
/// komprimiert, was Programme gerade nicht benutzen. Es wird kein Programm beendet und keine Datei gelöscht.
struct MemoryRelief: Sendable {
    /// Höchstens ein Viertel des Arbeitsspeichers, nie mehr als 4 GB.
    var limit = min(Int64(ProcessInfo.processInfo.physicalMemory) / 4, 4 << 30)
    var block = 64 << 20
    /// Pause je Block, damit macOS nachkommt und ein Stopp rechtzeitig greift.
    var pause: TimeInterval = 0.03
    var settle: TimeInterval = 1.6
    var swapAllowance: UInt64 = 64 << 20

    func run() throws -> MemoryReport? {
        guard let before = SystemReader.memory() else { return nil }
        if Self.pressure > 1 { return MemoryReport(before: before.used, after: before.used, wasUnderPressure: true) }
        try borrow()
        // Erst wenn sich die Zähler beruhigt haben, ist der Vergleich ehrlich.
        Thread.sleep(forTimeInterval: settle)
        try Task.checkCancellation()
        guard let after = SystemReader.memory() else { return nil }
        return MemoryReport(before: before.used, after: after.used)
    }

    private func borrow() throws {
        var blocks: [UnsafeMutableRawPointer] = []
        defer { for start in blocks { munmap(start, block) } }
        let page = Int(getpagesize()), swap = Self.swapUsed
        while Int64(blocks.count + 1) * Int64(block) <= limit {
            try Task.checkCancellation()
            // Auslagern auf das Laufwerk wäre langsamer als vorher, deshalb ist dort Schluss.
            guard Self.pressure <= 1, Self.swapUsed <= swap + swapAllowance else { return }
            guard let start = mmap(nil, block, PROT_READ | PROT_WRITE, MAP_ANON | MAP_PRIVATE, -1, 0), start != MAP_FAILED else { return }
            blocks.append(start)
            for offset in stride(from: 0, to: block, by: page) { start.storeBytes(of: UInt64(offset) | 1, toByteOffset: offset, as: UInt64.self) }
            Thread.sleep(forTimeInterval: pause)
        }
    }

    /// Speicherdruck laut macOS: 1 normal, 2 erhöht, 4 kritisch.
    static var pressure: Int32 { read("kern.memorystatus_vm_pressure_level", Int32(1)) }
    static var swapUsed: UInt64 { read("vm.swapusage", xsw_usage()).xsu_used }

    private static func read<Value>(_ name: String, _ fallback: Value) -> Value {
        var value = fallback, size = MemoryLayout<Value>.size
        return sysctlbyname(name, &value, &size, nil, 0) == 0 ? value : fallback
    }
}

/// Speicher je Programm, wie ihn die Aktivitätsanzeige zählt.
enum ProcessMemory {
    /// Pfad und Belegung aller Prozesse, die dieses Benutzerkonto lesen darf.
    static func all() -> [(path: String, bytes: Int64)] {
        var pids = [pid_t](repeating: 0, count: 8192)
        let count = Int(proc_listallpids(&pids, Int32(pids.count * MemoryLayout<pid_t>.size)))
        guard count > 0 else { return [] }
        return pids.prefix(min(count, pids.count)).compactMap { pid in
            var info = rusage_info_v4()
            let status = withUnsafeMutablePointer(to: &info) {
                $0.withMemoryRebound(to: rusage_info_t?.self, capacity: 1) { proc_pid_rusage(pid, RUSAGE_INFO_V4, $0) }
            }
            var path = [CChar](repeating: 0, count: 4096)
            let length = proc_pidpath(pid, &path, UInt32(path.count))
            guard status == 0, length > 0 else { return nil }
            return (String(decoding: path.prefix(Int(length)).map { UInt8(bitPattern: $0) }, as: UTF8.self), Int64(info.ri_phys_footprint))
        }
    }

    /// Hilfsprozesse liegen im Programmpaket und zählen zu ihrem Programm.
    static func sum(_ processes: [(path: String, bytes: Int64)], inside bundle: String) -> Int64 {
        processes.reduce(0) { $0 + ($1.path.hasPrefix(bundle + "/") ? $1.bytes : 0) }
    }
}
