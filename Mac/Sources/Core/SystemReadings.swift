import Foundation
import IOKit.ps

/// Werte, die der Systemmonitor kennt. Ohne GPU: macOS dokumentiert keine Gesamtauslastung, und der interne Zähler
/// lag im Vergleich mit Metal-Zeitstempeln weit daneben (16 % GPU-Zeit, gemeldet 79 %).
enum Metric: String, CaseIterable, Identifiable, Sendable {
    case cpu, memory, storage, network, battery
    var id: String { rawValue }

    var title: String {
        switch self {
        case .cpu: "CPU"
        case .memory: "RAM"
        case .storage: L("Storage space", "Speicherplatz")
        case .network: L("Network", "Netzwerk")
        case .battery: L("Battery", "Akku")
        }
    }
}

struct MemoryReading: Equatable, Sendable {
    var used: Int64
    var total: Int64
    var share: Double { total > 0 ? Double(used) / Double(total) : 0 }
}

struct NetworkRate: Equatable, Sendable {
    var down: Double
    var up: Double
}

struct BatteryReading: Equatable, Sendable {
    var percent: Int
    var isCharging: Bool
    var isPluggedIn: Bool
    /// Restlaufzeit laut macOS. `nil`, solange macOS noch rechnet.
    var minutesLeft: Int?
}

/// Zählerstände der CPU seit dem Start. Aussagekräftig ist nur der Unterschied zweier Stände.
struct CPUTicks: Equatable, Sendable {
    var user: UInt32, system: UInt32, idle: UInt32, nice: UInt32

    func share(since old: CPUTicks) -> Double? {
        // Die Zähler laufen über, daher Rechnen mit Überlauf.
        let busy = UInt64(user &- old.user) + UInt64(system &- old.system) + UInt64(nice &- old.nice)
        let all = busy + UInt64(idle &- old.idle)
        return all > 0 ? Double(busy) / Double(all) : nil
    }
}

/// Übertragene Bytes je Netzwerkanschluss.
struct NetworkCounters: Equatable, Sendable {
    var links: [UInt16: Link] = [:]
    struct Link: Equatable, Sendable { var received: UInt64; var sent: UInt64 }

    func rate(since old: NetworkCounters, seconds: Double) -> NetworkRate? {
        guard seconds > 0 else { return nil }
        var down = 0.0, up = 0.0
        for (index, now) in links {
            // Neu verbundene oder zurückgesetzte Anschlüsse zählen erst ab dem nächsten Mal.
            guard let before = old.links[index],
                  let received = Self.difference(now.received, before.received, seconds: seconds),
                  let sent = Self.difference(now.sent, before.sent, seconds: seconds) else { continue }
            down += received
            up += sent
        }
        return NetworkRate(down: down / seconds, up: up / seconds)
    }

    /// macOS gibt Apps die Zähler nur mit 32 Bit, sie beginnen also nach 4 GB wieder bei null.
    /// Ein Rücksprung gilt nur dann als Überlauf, wenn die Menge mit 10 Gbit/s überhaupt möglich wäre.
    private static func difference(_ now: UInt64, _ before: UInt64, seconds: Double) -> Double? {
        if now >= before { return Double(now - before) }
        guard before <= UInt64(UInt32.max) else { return nil }
        let wrapped = Double(now + (1 << 32) - before)
        return wrapped <= seconds * 1.25e9 ? wrapped : nil
    }
}

/// Liest einzelne Werte über dokumentierte Schnittstellen. Gibt `nil` zurück, wenn macOS keinen Wert liefert.
enum SystemReader {
    static func cpu() -> CPUTicks? {
        var info = host_cpu_load_info()
        var count = mach_msg_type_number_t(MemoryLayout<host_cpu_load_info>.stride / MemoryLayout<integer_t>.stride)
        let host = mach_host_self()
        defer { mach_port_deallocate(mach_task_self_, host) }
        let result = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) { host_statistics(host, HOST_CPU_LOAD_INFO, $0, &count) }
        }
        guard result == KERN_SUCCESS else { return nil }
        let ticks = info.cpu_ticks
        return CPUTicks(user: ticks.0, system: ticks.1, idle: ticks.2, nice: ticks.3)
    }

    /// Belegt heißt hier: Speicher der Programme, fest reservierter und komprimierter Speicher.
    /// Zwischengespeicherte Dateien zählen nicht, weil macOS sie sofort hergibt.
    static func memory() -> MemoryReading? {
        var info = vm_statistics64()
        var count = mach_msg_type_number_t(MemoryLayout<vm_statistics64>.stride / MemoryLayout<integer_t>.stride)
        let host = mach_host_self()
        defer { mach_port_deallocate(mach_task_self_, host) }
        let result = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) { host_statistics64(host, HOST_VM_INFO64, $0, &count) }
        }
        var page: vm_size_t = 0
        guard result == KERN_SUCCESS, host_page_size(host, &page) == KERN_SUCCESS else { return nil }
        let apps = Int64(info.internal_page_count) - Int64(info.purgeable_count)
        let pages = max(0, apps) + Int64(info.wire_count) + Int64(info.compressor_page_count)
        let total = Int64(ProcessInfo.processInfo.physicalMemory)
        return MemoryReading(used: min(total, pages * Int64(page)), total: total)
    }

    /// Nur WLAN und Ethernet. VPN-Tunnel laufen darüber und würden sonst doppelt zählen.
    static func network() -> NetworkCounters? {
        var query: [Int32] = [CTL_NET, PF_ROUTE, 0, 0, NET_RT_IFLIST2, 0]
        var length = 0
        guard sysctl(&query, 6, nil, &length, nil, 0) == 0, length > 0 else { return nil }
        length += 4096
        var buffer = [UInt8](repeating: 0, count: length)
        guard sysctl(&query, 6, &buffer, &length, nil, 0) == 0 else { return nil }
        var counters = NetworkCounters()
        buffer.withUnsafeBytes { raw in
            var offset = 0
            while offset + MemoryLayout<if_msghdr>.size <= length {
                let header = raw.loadUnaligned(fromByteOffset: offset, as: if_msghdr.self)
                guard header.ifm_msglen > 0 else { return }
                if Int32(header.ifm_type) == RTM_IFINFO2, offset + MemoryLayout<if_msghdr2>.size <= length {
                    let link = raw.loadUnaligned(fromByteOffset: offset, as: if_msghdr2.self)
                    var name = [CChar](repeating: 0, count: Int(IF_NAMESIZE))
                    if Int32(link.ifm_data.ifi_type) == IFT_ETHER, if_indextoname(UInt32(link.ifm_index), &name) != nil,
                       name[0] == 101, name[1] == 110 { // „en…“
                        counters.links[link.ifm_index] = .init(received: link.ifm_data.ifi_ibytes, sent: link.ifm_data.ifi_obytes)
                    }
                }
                offset += Int(header.ifm_msglen)
            }
        }
        return counters
    }

    /// `nil` auf Macs ohne Akku.
    static func battery() -> BatteryReading? {
        guard let snapshot = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let sources = IOPSCopyPowerSourcesList(snapshot)?.takeRetainedValue() as? [CFTypeRef] else { return nil }
        for source in sources {
            guard let info = IOPSGetPowerSourceDescription(snapshot, source)?.takeUnretainedValue() as? [String: Any],
                  info[kIOPSTypeKey] as? String == kIOPSInternalBatteryType,
                  let current = info[kIOPSCurrentCapacityKey] as? Int, let full = info[kIOPSMaxCapacityKey] as? Int, full > 0 else { continue }
            let charging = info[kIOPSIsChargingKey] as? Bool ?? false
            let plugged = info[kIOPSPowerSourceStateKey] as? String == kIOPSACPowerValue
            let minutes = info[charging ? kIOPSTimeToFullChargeKey : kIOPSTimeToEmptyKey] as? Int ?? -1
            return BatteryReading(percent: min(100, current * 100 / full), isCharging: charging, isPluggedIn: plugged,
                                  minutesLeft: minutes > 0 && (charging || !plugged) ? minutes : nil)
        }
        return nil
    }
}
