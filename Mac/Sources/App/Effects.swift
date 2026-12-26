import SwiftUI

/// Bausteine der Bewegung. Alles läuft einmal und endet; im Ruhezustand bewegt sich nichts.
extension View {
    /// Teile eines Bereichs steigen kurz nacheinander ein. Bedienbar sind sie sofort.
    func arrives(_ index: Int = 0) -> some View { modifier(Arrival(index: index)) }
    /// Karten heben sich unter dem Zeiger leicht an.
    func lifts(_ isHovered: Bool) -> some View {
        scaleEffect(isHovered && !Motion.isReduced ? 1.015 : 1)
            .shadow(color: Tone.accent.opacity(isHovered ? 0.22 : 0), radius: isHovered ? 16 : 0, y: isHovered ? 6 : 0)
            .animation(Motion.quick, value: isHovered)
    }
}

private struct Arrival: ViewModifier {
    let index: Int
    @State private var isHere = false
    func body(content: Content) -> some View {
        let still = isHere || Motion.isReduced
        content.opacity(isHere ? 1 : 0).offset(y: still ? 0 : 18)
            .onAppear {
                withAnimation(Motion.isReduced ? .linear(duration: 0.1) : .spring(duration: 0.45, bounce: 0.22).delay(Double(min(index, 8)) * 0.04)) { isHere = true }
            }
    }
}

struct PressStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.scaleEffect(configuration.isPressed && !Motion.isReduced ? 0.96 : 1).opacity(configuration.isPressed ? 0.85 : 1)
            .animation(.spring(duration: 0.25, bounce: 0.4), value: configuration.isPressed)
    }
}

/// Zählt einmal hoch und bleibt dann beim echten Wert.
struct CountUp: View {
    let value: Int64
    var format: (Int64) -> String = { $0.asSize }
    @State private var progress = 0.0
    var body: some View {
        Counter(progress: progress, value: value, format: format).monospacedDigit()
            .onAppear { withAnimation(Motion.isReduced ? nil : .easeOut(duration: 0.8)) { progress = 1 } }
            .accessibilityElement().accessibilityLabel(format(value))
    }
    private struct Counter: View, @preconcurrency Animatable {
        var progress: Double
        let value: Int64
        let format: (Int64) -> String
        var animatableData: Double { get { progress } set { progress = newValue } }
        var body: some View { Text(format(progress >= 1 ? value : Int64(Double(value) * progress))) }
    }
}

/// Zwei Lichtringe laufen einmal nach außen, wenn etwas geschafft ist.
struct Ripple: View {
    let size: CGFloat
    @State private var isOut = false
    var body: some View {
        ZStack {
            if !Motion.isReduced {
                ForEach(0..<2) { index in
                    Circle().stroke(Brand.orbit, lineWidth: isOut ? 0.5 : 5).frame(width: size, height: size)
                        .scaleEffect(isOut ? 1.9 : 0.8).opacity(isOut ? 0 : 0.8)
                        .animation(.easeOut(duration: 1).delay(Double(index) * 0.16), value: isOut)
                }
            }
        }
        .allowsHitTesting(false).accessibilityHidden(true).onAppear { isOut = true }
    }
}

/// Lichtpunkte, von Core Animation bewegt: nach innen beim Aufräumen, einmal nach außen beim Abschluss.
struct Sparks: NSViewRepresentable {
    enum Flow { case inward, burst }
    let flow: Flow
    func makeNSView(context: Context) -> Field { Field(flow: flow) }
    func updateNSView(_ view: Field, context: Context) {}

    final class Field: NSView {
        private let emitter = CAEmitterLayer()
        private let flow: Flow
        override var isFlipped: Bool { true }

        init(flow: Flow) {
            self.flow = flow
            super.init(frame: .zero)
            wantsLayer = true
            guard !Motion.isReduced else { return }
            layer?.addSublayer(emitter)
            emitter.emitterShape = .circle
            emitter.renderMode = .additive
            emitter.emitterCells = [0x8F9BFF, 0x36E0D0, 0xFFD08A].map(cell)
        }
        required init?(coder: NSCoder) { nil }
        override func hitTest(_ point: NSPoint) -> NSView? { nil }

        override func layout() {
            super.layout()
            let reach = min(bounds.width, bounds.height) / 2
            guard reach > 0, emitter.frame != bounds else { return }
            emitter.frame = bounds
            emitter.emitterPosition = CGPoint(x: bounds.midX, y: bounds.midY)
            let radius = flow == .inward ? reach : reach * 0.3
            emitter.emitterSize = CGSize(width: radius * 2, height: radius * 2)
            emitter.emitterMode = .outline
            for cell in emitter.emitterCells ?? [] {
                // Weg = Geschwindigkeit × Lebensdauer: nach innen bis kurz vor den Kern.
                cell.velocity = flow == .inward ? -reach * 0.75 / 0.9 : reach * 0.8
                cell.velocityRange = reach * (flow == .inward ? 0.15 : 0.5)
            }
        }

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            guard window != nil, !Motion.isReduced else { emitter.birthRate = 0; return }
            emitter.beginTime = CACurrentMediaTime()
            emitter.birthRate = 1
            if flow == .burst { DispatchQueue.main.asyncAfter(deadline: .now() + 0.22) { [weak self] in self?.emitter.birthRate = 0 } }
        }

        private func cell(_ color: UInt32) -> CAEmitterCell {
            let cell = CAEmitterCell()
            cell.contents = Self.dot
            cell.color = LightCore.rgb(color)
            cell.birthRate = flow == .inward ? 16 : 90
            cell.lifetime = 0.9
            cell.lifetimeRange = 0.2
            cell.scale = 0.2
            cell.scaleRange = 0.1
            cell.scaleSpeed = -0.12
            cell.alphaSpeed = flow == .inward ? -0.4 : -1.1
            return cell
        }

        private static let dot: CGImage? = {
            guard let context = CGContext(data: nil, width: 32, height: 32, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                                          bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
            LightCore.glow(context, CGPoint(x: 16, y: 16), 16, [LightCore.rgb(0xFFFFFF), LightCore.rgb(0xFFFFFF, 0.6), LightCore.rgb(0xFFFFFF, 0)])
            return context.makeImage()
        }()
    }
}

/// Großer Lichtkern mit passender Umgebung: saugt beim Arbeiten Licht ein und feiert das Ende.
struct Stage: View {
    let mood: Mood
    var size: CGFloat = 130
    var onDisc = true
    var words = LightState.Words.below
    @Environment(\.light) private var light
    var body: some View {
        ZStack {
            if mood == .searching { Sparks(flow: .inward).frame(width: size * 1.7, height: size * 1.7) }
            if mood == .content { Ripple(size: size); Sparks(flow: .burst).frame(width: size * 2, height: size * 2) }
            CoreMark(mood: mood, size: size * (onDisc && light != nil ? 0.7 : 1), onDisc: onDisc && light == nil)
        }
        .frame(width: size, height: size)
        .lightCore(mood, disc: onDisc, words: words)
    }
}

extension View {
    /// Macht diese Stelle zur Lichtquelle des Raums.
    func lightCore(_ mood: Mood, disc: Bool, words: LightState.Words) -> some View { modifier(CoreSource(mood: mood, disc: disc, words: words)) }
}

private struct CoreSource: ViewModifier {
    let mood: Mood
    let disc: Bool
    let words: LightState.Words
    @Environment(\.light) private var light
    @Environment(\.place) private var place
    @State private var id = UUID()
    @State private var frame = CGRect.zero
    func body(content: Content) -> some View {
        if let light {
            content.onGeometryChange(for: CGRect.self) { $0.frame(in: .lightRoom) } action: { frame = $0; report(light) }
                .onChange(of: mood) { report(light); if mood == .content { light.celebrate() } }
                .onAppear { if mood == .content { light.celebrate() } }
                .onDisappear { light.core(id, nil) }
        } else { content }
    }
    private func report(_ light: LightState) {
        guard frame.width > 1 else { return }
        light.core(id, .init(center: CGPoint(x: frame.midX, y: frame.midY), radius: frame.width / 2, disc: disc ? frame.width * 0.62 : 0, energy: mood == .searching ? 1 : 0, words: words), in: place)
    }
}

/// Dateisymbole, einmal geladen. Beim Einblenden langer Listen würde das Nachschlagen sonst Bilder kosten.
@MainActor
enum FileIcon {
    private static let cache: NSCache<NSString, NSImage> = { let cache = NSCache<NSString, NSImage>(); cache.countLimit = 600; return cache }()
    static func of(_ path: String) -> NSImage {
        if let known = cache.object(forKey: path as NSString) { return known }
        let icon = NSWorkspace.shared.icon(forFile: path)
        cache.setObject(icon, forKey: path as NSString)
        return icon
    }
}
