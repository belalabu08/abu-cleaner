import CoreGraphics
import Foundation
import Vision

struct PhotoCopyGroup: Identifiable, Sendable {
    /// Das beste Foto steht vorn: Favorit, dann Auflösung, dann Größe.
    var photos: [LibraryPhoto]
    /// Alle Fotos sind Fassungen derselben Aufnahme. Sonst sind sie nur ähnlich.
    let isSameShot: Bool
    /// Was „Kopien auswählen“ nimmt: nie bloß Ähnliches, nie das beste Foto, nie Favoriten.
    var copies: Set<String> { isSameShot ? Set(photos.dropFirst().filter { !$0.isFavorite }.map(\.id)) : [] }
    var best: LibraryPhoto { photos[0] }
    var id: String { photos[0].id }
}

/// Fotos und Videos werden getrennt verglichen und getrennt gezeigt.
enum CopyKind: CaseIterable, Sendable { case photos, videos }

struct PhotoCopyResult: Sendable {
    struct Part: Sendable {
        var groups: [PhotoCopyGroup] = []
        var examined = 0
        /// Ohne Vorschaubild auf diesem Mac. Sie wurden nicht verglichen.
        var unseen = 0
    }
    var photos = Part(), videos = Part()
    subscript(kind: CopyKind) -> Part {
        get { kind == .photos ? photos : videos }
        set { if kind == .photos { photos = newValue } else { videos = newValue } }
    }
    var groups: [PhotoCopyGroup] { photos.groups + videos.groups }
}

/// Vergleicht die Mediathek nach demselben Verfahren wie `SimilarPhotoScanner`, nur mit Vorschaubildern statt Dateien.
struct PhotoCopyFinder: Sendable {
    let library: any PhotoLibrary

    func scan(meter: ScanMeter) async throws -> PhotoCopyResult {
        let all = try library.photos(meter: meter)
        // Bildschirmfotos ähneln einander schnell, ohne Kopien zu sein.
        let stills = all.filter { $0.kind == .photo || $0.kind == .live }, videos = all.filter { $0.kind == .video }
        let share = Double(stills.count) / Double(max(1, stills.count + videos.count))
        meter.update { $0.phase = P("Comparing photos", "Fotos vergleichen"); $0.files = 0; $0.fraction = 0 }
        var result = PhotoCopyResult()
        result.photos = try await compare(stills, meter: meter, from: 0, share: share)
        meter.update { $0.phase = P("Comparing videos", "Videos vergleichen"); $0.files = 0; $0.fraction = share }
        result.videos = try await compare(videos, meter: meter, from: share, share: 1 - share)
        return result
    }

    private func compare(_ items: [LibraryPhoto], meter: ScanMeter, from: Double, share: Double) async throws -> PhotoCopyResult.Part {
        let photos = items.sorted {
            if $0.isFavorite != $1.isFavorite { return $0.isFavorite }
            return $0.pixels != $1.pixels ? $0.pixels > $1.pixels : ($0.bytes ?? 0, $1.id) > ($1.bytes ?? 0, $0.id)
        }
        let hashes = try await each(photos, meter: meter, from: from, share: 0.6 * share) { photo in
            await library.thumbnail(photo.id, size: 160).flatMap(SimilarPhotoScanner.fingerprint)
        }
        var known: [LibraryPhoto] = [], looks: [SimilarPhotoScanner.Look] = []
        for (photo, hash) in zip(photos, hashes) {
            guard let hash else { continue }
            known.append(photo)
            looks.append(SimilarPhotoScanner.Look(hash: hash, ratio: Double(photo.width) / Double(max(1, photo.height))))
        }
        // Die genauere Prüfung braucht nur, was sich auf den ersten Blick ähnelt.
        let close = try SimilarPhotoScanner.lookalikes(looks).sorted(), candidates = close.map { known[$0] }
        let features = try await each(candidates, meter: meter, from: from + 0.6 * share, share: 0.35 * share) { photo -> Feature? in
            guard let image = await library.thumbnail(photo.id, size: 384) else { return nil }
            return await Self.feature(image)
        }
        let prints = Dictionary(uniqueKeysWithValues: zip(close, features))
        // Erst die Fassungen derselben Aufnahme, sonst gingen sie in einer Gruppe bloß ähnlicher Bilder unter.
        let same = try SimilarPhotoScanner.clusters(looks, accepts: { Self.isSameShot(known[$1.index], known[$0], $1) }, feature: { prints[$0]??.value }) { done in meter.update { $0.fraction = from + (0.95 + 0.02 * done) * share } }
        let alike = try SimilarPhotoScanner.clusters(looks, skipping: Set(same.joined().map(\.index)), accepts: { Self.isAlike(known[$1.index], known[$0], hash: looks[$0].hash) }, feature: { prints[$0]??.value }) { done in meter.update { $0.fraction = from + (0.97 + 0.03 * done) * share } }
        var result = PhotoCopyResult.Part(examined: known.count, unseen: photos.count - known.count)
        for (clusters, isSameShot) in [(same, true), (alike, false)] {
            for cluster in clusters { result.groups.append(PhotoCopyGroup(photos: cluster.map { known[$0.index] }, isSameShot: isSameShot)) }
        }
        func spare(_ group: PhotoCopyGroup) -> (Int64, Int) { (group.photos.dropFirst().reduce(0) { $0 + ($1.bytes ?? 0) }, group.photos.count) }
        // Sichere Kopien zuerst, darin das meiste Gesparte.
        result.groups.sort {
            if $0.isSameShot != $1.isSameShot { return $0.isSameShot }
            return spare($0) != spare($1) ? spare($0) > spare($1) : $0.id < $1.id
        }
        return result
    }

    /// Dieselbe Aufnahme: fast gleiches Bild und gleicher Zeitpunkt. Bei gleicher Auflösung könnten es zwei Auslöser kurz nacheinander sein, dann muss die Zeit genau stimmen.
    /// Bei Videos zählt das Vorschaubild, und die Länge muss passen: Ein gekürztes Video ist keine Kopie.
    static func isSameShot(_ photo: LibraryPhoto, _ best: LibraryPhoto, _ match: SimilarPhotoScanner.Match) -> Bool {
        guard let a = photo.taken, let b = best.taken, photo.kind != .video || abs(photo.seconds - best.seconds) <= 0.1 else { return false }
        let tolerance = photo.pixels == best.pixels ? 0.001 : 1
        return match.bits <= 4 && match.distance <= 0.12 && abs(a.timeIntervalSince(b)) < tolerance
    }

    /// Ähnliche Videos sind auch etwa gleich lang. Viele beginnen schwarz, dann sagt das Bild nichts und die Länge muss genau stimmen.
    static func isAlike(_ photo: LibraryPhoto, _ best: LibraryPhoto, hash: UInt64) -> Bool {
        photo.kind != .video || abs(photo.seconds - best.seconds) <= ((8...56).contains(hash.nonzeroBitCount) ? 0.5 : 0.05)
    }

    private struct Feature: @unchecked Sendable { let value: VNFeaturePrintObservation }

    /// Vision wartet beim Rechnen auf eigene Hintergrundarbeit. In den Threads der Aufgaben würde es sich bei mehreren Bildern zugleich selbst blockieren.
    private static let visionQueue = DispatchQueue(label: "app.abucleaner.vision", qos: .userInitiated, attributes: .concurrent)
    private static func feature(_ image: CGImage) async -> Feature? {
        await withCheckedContinuation { continuation in
            visionQueue.async { continuation.resume(returning: autoreleasepool { SimilarPhotoScanner.feature(image).map(Feature.init) }) }
        }
    }

    /// Je 24 Fotos zugleich, Ergebnis in alter Reihenfolge.
    private func each<Value: Sendable>(_ photos: [LibraryPhoto], meter: ScanMeter, from: Double, share: Double, _ work: @escaping @Sendable (LibraryPhoto) async -> Value?) async throws -> [Value?] {
        var result = [Value?](repeating: nil, count: photos.count)
        for start in stride(from: 0, to: photos.count, by: 24) {
            try Task.checkCancellation()
            let end = min(photos.count, start + 24)
            await withTaskGroup(of: (Int, Value?).self) { group in
                for index in start..<end { let photo = photos[index]; group.addTask { (index, await work(photo)) } }
                for await (index, value) in group { result[index] = value }
            }
            meter.update { $0.files = end; $0.fraction = from + share * Double(end) / Double(photos.count) }
        }
        return result
    }
}
