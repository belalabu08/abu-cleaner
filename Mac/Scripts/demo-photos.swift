import CoreGraphics
import Foundation
import ImageIO

/// Zeichnet eine zufällige, aber wiederholbare Szene.
func picture(seed: UInt64, width: Int = 1200, height: Int = 800, tint: CGFloat = 0, shift: CGFloat = 0, quality: Double = 0.9) -> Data {
    var state = seed &* 0x9E37_79B9_7F4A_7C15 | 1
    func random() -> CGFloat { state ^= state << 13; state ^= state >> 7; state ^= state << 17; return CGFloat(state % 1000) / 1000 }
    let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
                            space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)!
    context.scaleBy(x: CGFloat(width) / 1200, y: CGFloat(height) / 800)
    context.setFillColor(CGColor(srgbRed: random(), green: random(), blue: random(), alpha: 1))
    context.fill(CGRect(x: 0, y: 0, width: 1200, height: 800))
    for _ in 0..<26 {
        context.setFillColor(CGColor(srgbRed: min(1, random() + tint), green: random(), blue: random(), alpha: 1))
        let box = CGRect(x: random() * 1100 - 50 + shift, y: random() * 700 - 50, width: 60 + random() * 330, height: 60 + random() * 330)
        random() > 0.5 ? context.fillEllipse(in: box) : context.fill(box)
    }
    let data = NSMutableData()
    let target = CGImageDestinationCreateWithData(data, "public.jpeg" as CFString, 1, nil)!
    CGImageDestinationAddImage(target, context.makeImage()!, [kCGImageDestinationLossyCompressionQuality: quality] as CFDictionary)
    CGImageDestinationFinalize(target)
    return data as Data
}

let folder = URL(fileURLWithPath: CommandLine.arguments[1])
func save(_ name: String, _ data: Data, daysAgo: Double) {
    let url = folder.appendingPathComponent(name)
    try! data.write(to: url)
    try! FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -daysAgo * 86_400)], ofItemAtPath: url.path)
}
save("Mountain lake.jpg", picture(seed: 11, width: 4800, height: 3200), daysAgo: 200)
save("Mountain lake small.jpg", picture(seed: 11, width: 1200, height: 800, quality: 0.7), daysAgo: 190)
save("Mountain lake 2.jpg", picture(seed: 11, width: 4200, height: 2800, tint: 0.05, shift: 6), daysAgo: 200)
for seed in 20..<26 { save("Pattern \(seed).jpg", picture(seed: UInt64(seed)), daysAgo: 90) }
