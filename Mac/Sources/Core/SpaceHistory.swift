import Foundation
import os

struct SpaceSample: Codable, Identifiable, Hashable, Sendable {
    var date: Date
    var available: Int64
    var total: Int64
    var id: Date { date }
}

/// Ein Messwert pro Tag, nur auf diesem Mac gespeichert.
final class SpaceHistory: Sendable {
    private let file: URL
    private let state: OSAllocatedUnfairLock<[SpaceSample]>
    static let limit = 400

    init(places: Places) {
        file = places.support.appending(path: "speicherverlauf.json")
        let loaded = (try? Data(contentsOf: file)).flatMap { try? JSONDecoder().decode([SpaceSample].self, from: $0) }
        state = OSAllocatedUnfairLock(initialState: loaded ?? [])
    }

    var samples: [SpaceSample] { state.withLock { $0 } }

    /// Der neueste Wert des Tages ersetzt den vorherigen.
    func record(_ volume: VolumeInfo, at date: Date = Date(), calendar: Calendar = .current) {
        let all = state.withLock { list -> [SpaceSample] in
            if let last = list.last, calendar.isDate(last.date, inSameDayAs: date) { list.removeLast() }
            list.append(SpaceSample(date: date, available: volume.available, total: volume.total))
            if list.count > Self.limit { list.removeFirst(list.count - Self.limit) }
            return list
        }
        try? FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try? JSONEncoder().encode(all).write(to: file, options: .atomic)
    }

    /// Veränderung gegenüber dem ältesten Wert der letzten Tage.
    static func change(in samples: [SpaceSample], days: Int, now: Date = Date()) -> (bytes: Int64, since: Date)? {
        let recent = samples.filter { now.timeIntervalSince($0.date) <= Double(days) * 86_400 }
        guard let first = recent.first, let last = recent.last, first != last else { return nil }
        return (last.available - first.available, first.date)
    }
}
