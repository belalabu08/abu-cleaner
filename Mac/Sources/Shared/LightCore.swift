import CoreGraphics

/// Das Zeichen von Abu Cleaner: ein Lichtkern in einer offenen Bahn.
/// Eine Zeichnung für App-Symbol, Oberfläche, Menüleiste und Widget. Koordinaten laufen von oben nach unten.
enum LightCore {
    static func rgb(_ value: UInt32, _ alpha: CGFloat = 1) -> CGColor {
        CGColor(srgbRed: CGFloat(value >> 16 & 0xFF) / 255, green: CGFloat(value >> 8 & 0xFF) / 255, blue: CGFloat(value & 0xFF) / 255, alpha: alpha)
    }
    static let night = [rgb(0x1E2256), rgb(0x0A0B20)]
    static let orbit = [rgb(0x8491FF), rgb(0x3E45A6), rgb(0x36E0D0)]

    /// Farbiges Zeichen. `detailed` lässt in kleinen Größen die feinen Bahnen weg.
    /// `closing` schließt die Bahn: 0 ist das Logo, 1 ein voller Kreis.
    static func mark(in context: CGContext, center: CGPoint, size: CGFloat, closing: CGFloat = 0, detailed: Bool = true) {
        orbit(in: context, center: center, size: size, closing: closing, detailed: detailed)
        if detailed { for index in 0...1 { track(index, in: context, center: center, size: size) } }
        light(in: context, center: center, size: size, detailed: detailed)
    }

    static func orbit(in context: CGContext, center: CGPoint, size: CGFloat, closing: CGFloat = 0, detailed: Bool) {
        let unit = size / 2
        context.saveGState()
        defer { context.restoreGState() }
        context.setLineCap(.round)
        arc(context, center, 0.84 * unit, from: -20 - 15 * closing, to: 285 + 40 * closing)
        context.setLineWidth((detailed ? 0.26 : 0.3) * unit)
        context.replacePathWithStrokedPath()
        context.clip()
        gradient(context, detailed ? orbit : [rgb(0x8F9BFF), rgb(0x5A63D8), rgb(0x36E0D0)],
                 from: CGPoint(x: center.x - unit * 0.8, y: center.y - unit * 0.8), to: CGPoint(x: center.x + unit * 0.8, y: center.y + unit * 0.8))
    }

    /// Feine Bahn, 0 außen und 1 innen.
    static func track(_ index: Int, in context: CGContext, center: CGPoint, size: CGFloat) {
        let unit = size / 2
        context.setLineCap(.round)
        context.setStrokeColor(rgb(0xAFC0FF, 0.55))
        context.setLineWidth(max(0.6, 0.024 * unit))
        arc(context, center, (index == 0 ? 0.58 : 0.42) * unit, from: index == 0 ? 120 : -60, to: index == 0 ? 400 : 200)
        context.strokePath()
    }

    static func light(in context: CGContext, center: CGPoint, size: CGFloat, detailed: Bool) {
        let unit = size / 2
        context.saveGState()
        defer { context.restoreGState() }
        glow(context, center, 0.68 * unit, [rgb(0xFFE3A6, 0.85), rgb(0xFF9F5A, 0.34), rgb(0xFF9F5A, 0)])
        let core = (detailed ? 0.23 : 0.32) * unit
        context.addEllipse(in: CGRect(x: center.x - core, y: center.y - core, width: 2 * core, height: 2 * core)); context.clip()
        glow(context, center, core * 1.15, [rgb(0xFFFFFF), rgb(0xFFF3DC), rgb(0xFFDFA6)])
    }

    /// Einfarbige Fassung für die Menüleiste und getönte Widgets.
    static func glyph(in context: CGContext, center: CGPoint, size: CGFloat, color: CGColor = rgb(0)) {
        let unit = size / 2
        context.setLineCap(.round); context.setStrokeColor(color); context.setFillColor(color)
        context.setLineWidth(0.27 * unit)
        arc(context, center, 0.84 * unit, from: -20, to: 285); context.strokePath()
        context.fillEllipse(in: CGRect(x: center.x - 0.34 * unit, y: center.y - 0.34 * unit, width: 0.68 * unit, height: 0.68 * unit))
    }

    static func gradient(_ context: CGContext, _ colors: [CGColor], from: CGPoint, to: CGPoint) {
        guard let gradient = CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB), colors: colors as CFArray, locations: nil) else { return }
        context.drawLinearGradient(gradient, start: from, end: to, options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
    }
    static func glow(_ context: CGContext, _ center: CGPoint, _ radius: CGFloat, _ colors: [CGColor]) {
        guard let gradient = CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB), colors: colors as CFArray, locations: nil) else { return }
        context.drawRadialGradient(gradient, startCenter: center, startRadius: 0, endCenter: center, endRadius: radius, options: [])
    }
    /// Winkel in Grad, im Uhrzeigersinn ab rechts.
    private static func arc(_ context: CGContext, _ center: CGPoint, _ radius: CGFloat, from: CGFloat, to: CGFloat) {
        context.beginPath()
        context.addArc(center: center, radius: radius, startAngle: from * .pi / 180, endAngle: to * .pi / 180, clockwise: false)
    }
}
