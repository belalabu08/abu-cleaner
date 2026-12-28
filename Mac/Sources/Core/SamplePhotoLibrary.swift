import CoreGraphics
import Foundation
import os

/// Erfundene Mediathek mit gezeichneten Bildern, für den Demo-Modus und die Prüfungen. Die echte Mediathek bleibt unberührt.
final class SamplePhotoLibrary: PhotoLibrary {
    enum Answer: Sendable { case yes, no, fails, keeps(String) }

    private struct Entry { let photo: LibraryPhoto; let scene: UInt64; let shift: Double }
    private let entries: OSAllocatedUnfairLock<[Entry]>
    private let allowed: Bool
    /// Womit die Rückfrage von macOS nachgestellt wird.
    private let answer: Answer

    init(allowed: Bool = true, answer: Answer = .yes, now: Date = Date()) {
        self.allowed = allowed
        self.answer = answer
        var state: UInt64 = 0x5DEE_CE66_D1CE_4E5B
        func random() -> Double { state ^= state << 13; state ^= state >> 7; state ^= state << 17; return Double(state % 10_000) / 10_000 }
        func ago(_ days: Double) -> Date { now.addingTimeInterval(-days * 86_400) }
        var all: [Entry] = []
        // Vier Gruppen: dreimal dieselbe Aufnahme in mehreren Größen, einmal nur ähnlich.
        for (id, scene, days, sizes) in [("a", 3, 143.0, [(4032, 3024), (2048, 1536), (1280, 960)]), ("c", 14, 402.0, [(4032, 3024), (1600, 1200)]), ("d", 27, 890.0, [(5712, 4284), (4032, 3024)])] as [(String, UInt64, Double, [(Int, Int)])] {
            for (index, size) in sizes.enumerated() {
                all.append(Entry(photo: LibraryPhoto(id: "\(id)\(index)", kind: .photo, taken: ago(days), width: size.0, height: size.1, bytes: Int64(size.0 * size.1) / 4), scene: scene, shift: 0))
            }
        }
        for index in 0..<3 { all.append(Entry(photo: LibraryPhoto(id: "b\(index)", kind: .photo, taken: ago(61).addingTimeInterval(Double(index) * 4), width: 4032, height: 3024, bytes: 3_100_000 - Int64(index) * 90_000), scene: 8, shift: Double(index) * 0.012)) }
        // Videos: eine Kopie, eine gekürzte Fassung davon und zweimal fast dasselbe an verschiedenen Tagen.
        for (id, scene, days, size, seconds, bytes) in [("v0", 41, 210.0, (3840, 2160), 94.0, 612_000_000), ("v1", 41, 210.0, (1920, 1080), 94.04, 148_000_000), ("t0", 41, 210.0, (3840, 2160), 31.0, 204_000_000),
                                                        ("w0", 53, 320.0, (3840, 2160), 18.2, 121_000_000), ("w1", 53, 318.0, (3840, 2160), 18.4, 119_000_000)] as [(String, UInt64, Double, (Int, Int), Double, Int64)] {
            all.append(Entry(photo: LibraryPhoto(id: id, kind: .video, taken: ago(days), width: size.0, height: size.1, seconds: seconds, bytes: bytes), scene: scene, shift: 0))
        }
        // Bunt gemischt, wie eine gewachsene Sammlung.
        for index in 0..<420 {
            let dice = random(), taken = index % 97 == 5 ? nil : ago(random() * 2_200 + 1), unknown = index % 41 == 7
            let kind: LibraryPhoto.Kind = dice < 0.2 ? .video : dice < 0.36 ? .screenshot : dice < 0.55 ? .live : .photo
            let seconds = kind == .video ? 4 + pow(random(), 3) * 1_500 : 0, size = kind == .video ? (3840, 2160) : kind == .screenshot ? (2880, 1800) : dice > 0.9 ? (2048, 1536) : (4032, 3024)
            let bytes = kind == .video ? seconds * (5_200_000 + random() * 1_800_000) : Double(size.0 * size.1) * (0.16 + random() * 0.14) * (kind == .live ? 1.8 : 1)
            all.append(Entry(photo: LibraryPhoto(id: String(format: "x%03d", index), kind: kind, taken: taken, width: size.0, height: size.1, seconds: seconds, bytes: unknown ? nil : Int64(bytes), isFavorite: index % 29 == 3), scene: 1_000 + UInt64(index), shift: 0))
        }
        entries = OSAllocatedUnfairLock(uncheckedState: all)
    }

    func requestAccess() async -> Bool { allowed }

    func photos(meter: ScanMeter) throws -> [LibraryPhoto] {
        let found = entries.withLockUnchecked { $0.map(\.photo) }, count = found.count
        meter.update { $0.files = count; $0.fraction = 1 }
        return found
    }

    func thumbnail(_ id: String, size: Int) async -> CGImage? {
        guard let entry = entries.withLockUnchecked({ $0.first { $0.photo.id == id } }) else { return nil }
        let ratio = Double(entry.photo.height) / Double(entry.photo.width)
        return Self.draw(entry.scene, shift: entry.shift, isScreenshot: entry.photo.kind == .screenshot, width: size, height: Int(Double(size) * ratio))
    }

    func previews(_ id: String, size: Int) -> AsyncStream<CGImage> {
        AsyncStream { continuation in
            let task = Task {
                for step in [48, size] { if let image = await thumbnail(id, size: step) { continuation.yield(image) } }
                continuation.finish()
            }
            continuation.onTermination = { _ in task.cancel() }
        }
    }

    func delete(_ ids: [String]) async throws -> Set<String> {
        try await Task.sleep(for: .milliseconds(300))
        var gone = Set(ids)
        switch answer {
        case .yes: break
        case .no: throw CancellationError()
        case .fails: throw CocoaError(.fileWriteUnknown)
        case .keeps(let id): gone.remove(id)
        }
        let doomed = gone
        entries.withLockUnchecked { $0.removeAll { doomed.contains($0.photo.id) } }
        return doomed
    }

    /// Sonne über Hügeln, bei Bildschirmfotos ein Fenster.
    static func draw(_ scene: UInt64, shift: Double = 0, isScreenshot: Bool = false, width: Int, height: Int) -> CGImage? {
        guard let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
        var state = scene &* 0x9E37_79B9_7F4A_7C15 | 1
        func random() -> Double { state ^= state << 13; state ^= state >> 7; state ^= state << 17; return Double(state % 1000) / 1000 }
        for _ in 0..<4 { _ = random() }
        func color(_ hue: Double, _ saturation: Double, _ brightness: Double) -> CGColor {
            func part(_ n: Double) -> Double { let k = (n + hue * 6).truncatingRemainder(dividingBy: 6); return brightness * (1 - saturation * max(0, min(k, 4 - k, 1))) }
            return CGColor(srgbRed: part(5), green: part(3), blue: part(1), alpha: 1)
        }
        let w = Double(width), h = Double(height), hue = random(), move = shift * w
        context.translateBy(x: 0, y: h); context.scaleBy(x: 1, y: -1)
        func sweep(_ from: CGColor, _ to: CGColor, to end: CGPoint) {
            context.drawLinearGradient(CGGradient(colorsSpace: nil, colors: [from, to] as CFArray, locations: nil)!, start: .zero, end: end, options: .drawsAfterEndLocation)
        }
        if isScreenshot {
            sweep(color(hue, 0.35, 0.8), color(random(), 0.4, 0.55), to: CGPoint(x: w, y: h))
            let window = CGRect(x: w * 0.12, y: h * 0.16, width: w * 0.76, height: h * 0.66)
            context.setFillColor(CGColor(gray: 1, alpha: 1)); context.fill(window)
            context.setFillColor(CGColor(gray: 0.78, alpha: 1))
            for line in 0..<5 { context.fill(CGRect(x: window.minX + w * 0.05, y: window.minY + h * (0.08 + Double(line) * 0.11), width: window.width * (0.35 + random() * 0.5), height: h * 0.04)) }
            return context.makeImage()
        }
        sweep(color(0.52 + hue * 0.2, 0.55, 0.88), color(0.03 + hue * 0.1, 0.35, 0.98), to: CGPoint(x: 0, y: h * 0.75))
        let radius = h * 0.09
        context.setFillColor(CGColor(srgbRed: 1, green: 0.95, blue: 0.8, alpha: 1))
        context.fillEllipse(in: CGRect(x: w * (0.2 + random() * 0.6) + move - radius, y: h * (0.2 + random() * 0.25) - radius, width: radius * 2, height: radius * 2))
        // Abwechslung, damit die Sammlung nicht nur aus Hügeln besteht.
        if scene >= 1_000, scene % 4 != 0 {
            for _ in 0..<(scene % 4 == 1 ? 9 : 7) {
                context.setFillColor(color(random(), 0.3 + random() * 0.4, 0.15 + random() * 0.8))
                let x = w * (random() * 1.1 - 0.1), size = h * (0.16 + random() * 0.42)
                if scene % 4 == 1 { context.fill(CGRect(x: x, y: h * (0.15 + random() * 0.7), width: size * 0.6, height: h)) } // Häuser
                else { context.fillEllipse(in: CGRect(x: x, y: h * (random() * 0.9 - 0.1), width: size, height: size)) } // Ballons
            }
            return context.makeImage()
        }
        let ground = 0.25 + random() * 0.4
        for layer in 0..<3 {
            let depth = Double(layer), base = h * (0.52 + depth * 0.15), a = random() * 6, b = 1 + random() * 2.4, tall = h * (0.16 - depth * 0.035)
            context.move(to: CGPoint(x: 0, y: h))
            for x in stride(from: 0, through: w + 2, by: 2) {
                let t = (x - move) / w * b * .pi
                context.addLine(to: CGPoint(x: x, y: base - tall * (sin(t + a) + 0.4 * sin(t * 2.7 + a * 2))))
            }
            context.addLine(to: CGPoint(x: w, y: h)); context.closePath()
            context.setFillColor(color(ground, 0.32 + depth * 0.12, 0.66 - depth * 0.17)); context.fillPath()
        }
        return context.makeImage()
    }
}
