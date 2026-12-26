import AppKit
import SwiftUI

/// Zeit und Form aller Bewegungen. Bei „Bewegung reduzieren“ bleibt nur ein kurzes Überblenden.
@MainActor
enum Motion {
    static var isReduced: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }
    static var quick: Animation { isReduced ? .linear(duration: 0.1) : .spring(duration: 0.34, bounce: 0.18) }
    static var slow: Animation? { isReduced ? nil : .spring(duration: 0.9, bounce: 0.12) }
    /// Neue Inhalte steigen ein kleines Stück auf. Ohne Skalieren: Text müsste sonst für jedes Bild neu gerastert werden.
    static var arrive: AnyTransition {
        isReduced ? .opacity : .asymmetric(insertion: .opacity.combined(with: .offset(y: 14)), removal: .opacity.animation(.easeOut(duration: 0.1)))
    }
    /// Ein neuer Bereich kommt mit dem Licht aus der Seitenleiste.
    static var dawn: AnyTransition {
        isReduced ? .opacity : .asymmetric(insertion: .opacity.combined(with: .offset(x: -26)), removal: .opacity.combined(with: .offset(x: 18)).animation(.easeOut(duration: 0.12)))
    }
    /// Seitlicher Wechsel zwischen zwei Ebenen.
    static func push(_ edge: Edge) -> AnyTransition { isReduced ? .opacity : .move(edge: edge).combined(with: .opacity) }
    static func run(_ change: () -> Void) { withAnimation(quick, change) }
}

enum Brand {
    static let night = LinearGradient(colors: LightCore.night.map { Color(cgColor: $0) }, startPoint: .topLeading, endPoint: .bottomTrailing)
    /// Verlauf der Hauptaktion. Weiße Schrift bleibt auf beiden Enden gut lesbar.
    static let action = LinearGradient(colors: [Color(cgColor: LightCore.rgb(0x6A48F2)), Color(cgColor: LightCore.rgb(0x3D5BE8)), Color(cgColor: LightCore.rgb(0x0E7CBF))], startPoint: .leading, endPoint: .trailing)
    static let orbit = LinearGradient(colors: [Color(cgColor: LightCore.rgb(0x7F8CFF)), Color(cgColor: LightCore.rgb(0x36D6CC))], startPoint: .topLeading, endPoint: .bottomTrailing)
}

/// Nachtblaue Fläche mit weichem Lichtschein, für Seitenleiste, Übersicht, Einführung und Menüleiste.
struct NightSky: View {
    var body: some View {
        Brand.night.overlay {
            GeometryReader { area in
                let reach = max(area.size.width, area.size.height)
                RadialGradient(colors: [Color(cgColor: LightCore.rgb(0x6F7BFF, 0.26)), .clear], center: .topLeading, startRadius: 0, endRadius: reach * 0.7)
                RadialGradient(colors: [Color(cgColor: LightCore.rgb(0x36E0D0, 0.1)), .clear], center: .bottomTrailing, startRadius: 0, endRadius: reach * 0.6)
            }
        }
    }
}

/// Ruhende Fassung des Lichtraums für Blätter: dieselben Farben, ohne Bewegung.
struct Backdrop: View {
    @Environment(\.colorScheme) private var scheme
    var body: some View {
        let strength = scheme == .dark ? 0.32 : 0.5
        Tone.canvas.overlay {
            GeometryReader { area in
                let reach = max(area.size.width, area.size.height)
                glow(scheme == .dark ? 0x4C54F0 : 0xB4BBFF, strength, .topLeading, reach * 0.85)
                glow(scheme == .dark ? 0x0FA59E : 0xA4ECE6, strength * 0.8, .bottomTrailing, reach * 0.75)
                glow(scheme == .dark ? 0x8A35D8 : 0xFFD2B8, strength * 0.75, .topTrailing, reach * 0.6)
            }
        }
        .ignoresSafeArea()
    }
    private func glow(_ color: UInt32, _ strength: Double, _ center: UnitPoint, _ reach: CGFloat) -> some View {
        RadialGradient(colors: [Color(cgColor: LightCore.rgb(color, strength)), Color(cgColor: LightCore.rgb(color, 0))], center: center, startRadius: 0, endRadius: reach)
    }
}

enum Mood { case awake, searching, content }

/// Der Lichtkern als lebendes Zeichen: ruht, kreist beim Suchen und schließt die Bahn, wenn etwas fertig ist.
struct CoreMark: View {
    var mood = Mood.awake
    var size: CGFloat = 72
    /// Mit eigener dunkler Scheibe, wo der Hintergrund hell sein kann.
    var onDisc = true
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var closing: CGFloat = 0

    var body: some View {
        let inner = onDisc ? size * 0.7 : size
        Group {
            if mood == .searching && !reduceMotion { OrbitingCore(size: inner, detailed: size > 40) }
            else { PosedCore(closing: closing, detailed: size > 40) }
        }
        .frame(width: inner, height: inner)
        .frame(width: size, height: size)
        .background { if onDisc { Circle().fill(Brand.night) } }
        .overlay { if onDisc { Circle().strokeBorder(Color(cgColor: LightCore.rgb(0xAFC0FF, 0.22)), lineWidth: 1) } }
        .onAppear { settle() }
        .onChange(of: mood) { settle() }
        .accessibilityHidden(true)
    }

    private func settle() {
        let target: CGFloat = mood == .content ? 1 : 0
        withAnimation(reduceMotion ? nil : .smooth(duration: 0.9).delay(0.1)) { closing = target }
    }
}

private struct PosedCore: View, @preconcurrency Animatable {
    var closing: CGFloat
    let detailed: Bool
    var animatableData: CGFloat { get { closing } set { closing = newValue } }
    var body: some View {
        Canvas { context, area in
            context.withCGContext { LightCore.mark(in: $0, center: CGPoint(x: area.width / 2, y: area.height / 2), size: area.width, closing: closing, detailed: detailed) }
        }
    }
}

/// Kreisender Lichtkern. Jede Ebene wird einmal gezeichnet und danach von Core Animation bewegt.
/// Jedes Bild neu zu zeichnen hätte einen ganzen CPU-Kern beschäftigt.
private struct OrbitingCore: NSViewRepresentable {
    let size: CGFloat
    let detailed: Bool
    func makeNSView(context: Context) -> Orbits { Orbits(size: size, detailed: detailed) }
    func updateNSView(_ view: Orbits, context: Context) {}
    func sizeThatFits(_ proposal: ProposedViewSize, nsView: Orbits, context: Context) -> CGSize? { CGSize(width: size, height: size) }

    final class Orbits: NSView {
        private var moving: [(layer: CALayer, animation: CAAnimation)] = []
        override var isFlipped: Bool { true }

        init(size: CGFloat, detailed: Bool) {
            super.init(frame: CGRect(x: 0, y: 0, width: size, height: size))
            wantsLayer = true
            let center = CGPoint(x: size / 2, y: size / 2)
            add(size, detailed ? nil : Self.turn(seconds: 1.6)) { LightCore.orbit(in: $0, center: center, size: size, detailed: detailed) }
            if detailed {
                add(size, Self.turn(seconds: 5)) { LightCore.track(0, in: $0, center: center, size: size) }
                add(size, Self.turn(seconds: -3.4)) { LightCore.track(1, in: $0, center: center, size: size) }
            }
            let pulse = CABasicAnimation(keyPath: "opacity")
            pulse.fromValue = 0.72; pulse.toValue = 1; pulse.duration = 1.1; pulse.autoreverses = true
            pulse.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
            add(size, pulse) { LightCore.light(in: $0, center: center, size: size, detailed: detailed) }
        }
        required init?(coder: NSCoder) { nil }

        private static func turn(seconds: Double) -> CABasicAnimation {
            let turn = CABasicAnimation(keyPath: "transform.rotation.z")
            turn.byValue = seconds > 0 ? 2 * Double.pi : -2 * Double.pi
            turn.duration = abs(seconds)
            return turn
        }

        private func add(_ size: CGFloat, _ animation: CAAnimation?, _ draw: (CGContext) -> Void) {
            let scale: CGFloat = 2, pixels = Int((size * scale).rounded(.up))
            guard let context = CGContext(data: nil, width: pixels, height: pixels, bitsPerComponent: 8, bytesPerRow: 0,
                                          space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return }
            context.translateBy(x: 0, y: CGFloat(pixels)); context.scaleBy(x: scale, y: -scale)
            draw(context)
            let part = CALayer()
            part.frame = CGRect(x: 0, y: 0, width: size, height: size)
            part.contents = context.makeImage(); part.contentsScale = scale
            layer?.addSublayer(part)
            if let animation {
                animation.repeatCount = .infinity
                // 30 Bilder je Sekunde genügen für die ruhige Bewegung.
                animation.preferredFrameRateRange = CAFrameRateRange(minimum: 15, maximum: 30, preferred: 30)
                moving.append((part, animation))
            }
        }

        /// Ebenen verlieren ihre Bewegung, sobald die Ansicht das Fenster verlässt.
        override func viewDidMoveToWindow() {
            for (layer, animation) in moving { layer.removeAllAnimations(); if window != nil { layer.add(animation, forKey: "bewegung") } }
        }
    }
}
