import CoreGraphics
import Foundation
import ImageIO
import Vision

struct PhotoFile: Identifiable, Hashable, Sendable {
    let file: FoundFile
    let width: Int
    let height: Int
    let taken: String?
    var url: URL { file.url }
    var id: URL { file.url }
    var pixels: Int { width * height }
}

struct PhotoGroup: Identifiable, Sendable {
    var photos: [PhotoFile]
    /// Höchste Auflösung, danach größte Datei. Nur ein Hinweis, keine Vorauswahl.
    var best: URL
    var id: URL { photos.first?.url ?? best }
}

struct PhotoResult: Sendable {
    var groups: [PhotoGroup] = []
    var examined = 0
    var unreadable = 0
}

/// Findet Serienaufnahmen und bearbeitete Fassungen desselben Bildes, vollständig auf diesem Mac.
/// Zwei unabhängige Verfahren müssen übereinstimmen; im Zweifel wird nichts gemeldet.
struct SimilarPhotoScanner: Sendable {
    let places: Places
    static let formats: Set<String> = ["jpg", "jpeg", "png", "heic", "heif", "tif", "tiff", "webp"]
    static let hashDistance = 14
    static let visionDistance: Float = 0.38

    private struct Candidate: Sendable {
        let photo: PhotoFile
        let hash: UInt64
        var ratio: Double { Double(photo.width) / Double(max(1, photo.height)) }
    }

    func scan(root: URL, meter: ScanMeter) throws -> PhotoResult {
        meter.update { $0.phase = P("Listing photos", "Fotos erfassen") }
        var found: [(URL, stat)] = []
        var seenContent = Set<String>()
        var result = PhotoResult()
        result.unreadable = try PersonalFileFinder(places: places)
            .files(in: root, minimumBytes: 25_000, skipping: DuplicateScanner.skippedFolders, meter: meter) { url, info in
                if Self.formats.contains(url.pathExtension.lowercased()) { found.append((url, info)) }
            }
        result.examined = found.count
        meter.update { $0.phase = P("Comparing photos", "Fotos vergleichen"); $0.fraction = 0 }

        var candidates: [Candidate] = []
        let total = found.count
        for start in stride(from: 0, to: total, by: 32) {
            try Task.checkCancellation()
            let batch = Array(found[start..<min(total, start + 32)])
            let slots = Slots<Candidate>(batch.count)
            DispatchQueue.concurrentPerform(iterations: batch.count) { index in
                autoreleasepool { slots.set(index, Self.describe(batch[index].0, batch[index].1)) }
            }
            candidates += slots.values
            let fraction = Double(start + batch.count) / Double(total) * 0.8
            let location = batch.last!.0.path
            meter.update { $0.fraction = fraction; $0.location = location }
        }
        // Exakte Kopien gehören zu den Duplikaten und werden hier nur einmal betrachtet.
        candidates = candidates.filter {
            let size = $0.photo.file.stamp.size
            guard let hash = ContentHash.edges(of: $0.photo.url, size: size) else { return false }
            return seenContent.insert("\(size)-\(hash)").inserted
        }.sorted { $0.photo.pixels != $1.photo.pixels ? $0.photo.pixels > $1.photo.pixels : $0.photo.file.bytes > $1.photo.file.bytes }

        var used = Set<Int>()
        var prints: [Int: VNFeaturePrintObservation] = [:]
        func feature(_ index: Int) -> VNFeaturePrintObservation? {
            if let known = prints[index] { return known }
            guard let image = Self.thumbnail(candidates[index].photo.url, size: 384) else { return nil }
            let request = VNGenerateImageFeaturePrintRequest()
            try? VNImageRequestHandler(cgImage: image).perform([request])
            prints[index] = request.results?.first
            return prints[index]
        }
        for seed in candidates.indices where !used.contains(seed) {
            try Task.checkCancellation()
            var members = [seed]
            for other in candidates.indices.dropFirst(seed + 1) where !used.contains(other) {
                let a = candidates[seed], b = candidates[other]
                guard (a.hash ^ b.hash).nonzeroBitCount <= Self.hashDistance, abs(a.ratio - b.ratio) < 0.05 * a.ratio else { continue }
                var distance: Float = .infinity
                autoreleasepool {
                    if let left = feature(seed), let right = feature(other) { try? left.computeDistance(&distance, to: right) }
                }
                // Flächige Bilder ohne Struktur sehen für beide Verfahren schnell gleich aus.
                let flat = !(8...56).contains(a.hash.nonzeroBitCount)
                if distance <= (flat ? 0.12 : Self.visionDistance) { members.append(other) }
            }
            if members.count > 1 {
                used.formUnion(members)
                let photos = members.map { candidates[$0].photo }
                result.groups.append(PhotoGroup(photos: photos, best: photos[0].url))
            }
            prints[seed] = nil
            let fraction = 0.8 + 0.2 * Double(seed + 1) / Double(candidates.count)
            meter.update { $0.fraction = fraction }
        }
        result.groups.sort { a, b in
            a.photos.dropFirst().reduce(0) { $0 + $1.file.bytes } > b.photos.dropFirst().reduce(0) { $0 + $1.file.bytes }
        }
        return result
    }

    private static func describe(_ url: URL, _ info: stat) -> Candidate? {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              let width = properties[kCGImagePropertyPixelWidth] as? Int, let height = properties[kCGImagePropertyPixelHeight] as? Int,
              min(width, height) >= 200, let image = thumbnail(url, size: 160), let hash = fingerprint(image) else { return nil }
        let turned = (properties[kCGImagePropertyOrientation] as? Int ?? 1) >= 5
        let exif = properties[kCGImagePropertyExifDictionary] as? [CFString: Any]
        let photo = PhotoFile(file: FoundFile(url: url, info: info), width: turned ? height : width, height: turned ? width : height,
                              taken: exif?[kCGImagePropertyExifDateTimeOriginal] as? String)
        return Candidate(photo: photo, hash: hash)
    }

    static func thumbnail(_ url: URL, size: Int) -> CGImage? {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        return CGImageSourceCreateThumbnailAtIndex(source, 0, [
            kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceThumbnailMaxPixelSize: size,
        ] as CFDictionary)
    }

    /// Helligkeitsverlauf auf 9×8 Feldern: unempfindlich gegen Größe, Kompression und leichte Farbänderungen.
    static func fingerprint(_ image: CGImage) -> UInt64? {
        var pixels = [UInt8](repeating: 0, count: 72)
        let drawn = pixels.withUnsafeMutableBytes { buffer -> Bool in
            guard let context = CGContext(data: buffer.baseAddress, width: 9, height: 8, bitsPerComponent: 8, bytesPerRow: 9,
                                          space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return false }
            context.interpolationQuality = .high
            context.draw(image, in: CGRect(x: 0, y: 0, width: 9, height: 8))
            return true
        }
        guard drawn else { return nil }
        var hash: UInt64 = 0
        for y in 0..<8 { for x in 0..<8 { hash = hash << 1 | (pixels[y * 9 + x] > pixels[y * 9 + x + 1] ? 1 : 0) } }
        return hash
    }
}

/// Sammelt Ergebnisse paralleler Schritte in fester Reihenfolge.
private final class Slots<Value: Sendable>: @unchecked Sendable {
    private let lock = NSLock()
    private var storage: [Value?]
    init(_ count: Int) { storage = Array(repeating: nil, count: count) }
    func set(_ index: Int, _ value: Value?) { lock.withLock { storage[index] = value } }
    var values: [Value] { lock.withLock { storage.compactMap { $0 } } }
}
