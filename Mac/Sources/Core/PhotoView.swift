import Foundation

/// Was von der Sammlung zu sehen ist und in welcher Reihenfolge. Rechnet immer über die ganze Sammlung.
struct PhotoArrangement: Hashable, Sendable {
    enum Filter: CaseIterable, Sendable {
        case all, photos, videos, live, screenshots, favorites
        var title: String {
            switch self {
            case .all: L("Everything", "Alles")
            case .photos: L("Photos", "Fotos")
            case .videos: L("Videos", "Videos")
            case .live: L("Live Photos", "Live Photos")
            case .screenshots: L("Screenshots", "Bildschirmfotos")
            case .favorites: L("Favorites", "Favoriten")
            }
        }
        func matches(_ photo: LibraryPhoto) -> Bool {
            switch self {
            case .all: true
            case .photos: photo.kind == .photo || photo.kind == .live
            case .videos: photo.kind == .video
            case .live: photo.kind == .live
            case .screenshots: photo.kind == .screenshot
            case .favorites: photo.isFavorite
            }
        }
    }
    enum Period: Hashable, Sendable {
        case any, year(Int), undated
        var title: String {
            switch self {
            case .any: L("All years", "Alle Jahre")
            case .year(let year): String(year)
            case .undated: L("No date", "Ohne Datum")
            }
        }
        func matches(_ photo: LibraryPhoto) -> Bool { self == .any || self == Period(photo) }
        init(_ photo: LibraryPhoto) { self = photo.taken.map { .year(Calendar.current.component(.year, from: $0)) } ?? .undated }
    }
    enum Order: CaseIterable, Sendable {
        case largest, newest, oldest, longest, sharpest
        var title: String {
            switch self {
            case .largest: L("Largest first", "Größte zuerst")
            case .newest: L("Newest first", "Neueste zuerst")
            case .oldest: L("Oldest first", "Älteste zuerst")
            case .longest: L("Longest first", "Längste zuerst")
            case .sharpest: L("Highest resolution", "Höchste Auflösung")
            }
        }
        /// Höherer Wert steht weiter vorn. Ohne Wert kommt ein Foto immer ans Ende.
        fileprivate func value(_ photo: LibraryPhoto) -> Double? {
            switch self {
            case .largest: photo.bytes.map(Double.init)
            case .newest: photo.taken?.timeIntervalSinceReferenceDate
            case .oldest: photo.taken.map { -$0.timeIntervalSinceReferenceDate }
            case .longest: photo.kind == .video ? photo.seconds : nil
            case .sharpest: Double(photo.pixels)
            }
        }
    }

    var filter = Filter.all
    var period = Period.any
    var order = Order.largest

    func apply(to photos: [LibraryPhoto]) -> [LibraryPhoto] {
        let rows = photos.lazy.filter { filter.matches($0) && period.matches($0) }.map { (photo: $0, value: order.value($0)) }
        return rows.sorted { a, b in
            if a.value != b.value {
                guard let left = a.value else { return false }
                guard let right = b.value else { return true }
                return left > right
            }
            // Gleichstand: Neueres zuerst, danach fest nach Kennung, damit nichts springt.
            let left = a.photo.taken ?? .distantPast, right = b.photo.taken ?? .distantPast
            return left != right ? left > right : a.photo.id < b.photo.id
        }.map(\.photo)
    }

    /// Nur Filter, zu denen es auch etwas gibt.
    static func filters(in photos: [LibraryPhoto]) -> [(filter: Filter, count: Int)] {
        Filter.allCases.map { filter in (filter, photos.count(where: filter.matches)) }.filter { $0.filter == .all || $0.count > 0 }
    }
    static func periods(in photos: [LibraryPhoto]) -> [Period] {
        let found = Set(photos.map(Period.init)), years = found.compactMap { if case .year(let year) = $0 { year } else { nil } }
        return [.any] + years.sorted(by: >).map(Period.year) + (found.contains(.undated) ? [.undated] : [])
    }
    /// Größe und Länge nur dort, wo sie bekannt sind.
    static func orders(in photos: [LibraryPhoto]) -> [Order] {
        Order.allCases.filter { order in
            switch order {
            case .largest: photos.contains { $0.bytes != nil }
            case .longest: photos.contains { $0.kind == .video }
            default: true
            }
        }
    }
}
