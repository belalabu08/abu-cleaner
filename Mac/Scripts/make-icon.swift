// Zeichnet das App-Symbol aus Sources/Shared/LightCore.swift.
// Aufruf: make-icon <Zielordner.iconset>
import AppKit

@main struct MakeIcon {
    static func draw(_ pixels: Int) -> Data {
        let context = CGContext(data: nil, width: pixels, height: pixels, bitsPerComponent: 8, bytesPerRow: 0,
                                space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        let scale = CGFloat(pixels) / 1024
        context.scaleBy(x: scale, y: scale)
        // Gezeichnet wird von oben nach unten, wie überall im Zeichen.
        context.translateBy(x: 0, y: 1024); context.scaleBy(x: 1, y: -1)
        let tile = CGPath(roundedRect: CGRect(x: 100, y: 100, width: 824, height: 824), cornerWidth: 186, cornerHeight: 186, transform: nil)
        context.addPath(tile); context.clip()
        LightCore.gradient(context, LightCore.night, from: CGPoint(x: 200, y: 100), to: CGPoint(x: 824, y: 924))
        LightCore.glow(context, CGPoint(x: 260, y: 160), 620, [LightCore.rgb(0x6F7BFF, 0.34), LightCore.rgb(0x6F7BFF, 0)])
        let small = pixels <= 64
        LightCore.mark(in: context, center: CGPoint(x: 512, y: 512), size: small ? 620 : 540, detailed: !small)
        // Feine Lichtkante, damit die dunkle Fläche auf dunklem Grund nicht verschwindet.
        context.addPath(tile); context.setStrokeColor(LightCore.rgb(0xAFC0FF, 0.28)); context.setLineWidth(small ? 26 : 8); context.strokePath()
        return NSBitmapImageRep(cgImage: context.makeImage()!).representation(using: .png, properties: [:])!
    }
    static func main() throws {
        let folder = URL(fileURLWithPath: CommandLine.arguments[1])
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        for size in [16, 32, 128, 256, 512] {
            try draw(size).write(to: folder.appendingPathComponent("icon_\(size)x\(size).png"))
            try draw(size * 2).write(to: folder.appendingPathComponent("icon_\(size)x\(size)@2x.png"))
        }
    }
}
