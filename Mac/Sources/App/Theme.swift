import AppKit
import SwiftUI

/// Farben von Abu Cleaner: Nachtblau, ein Verlauf von Indigo zu Türkis und warmes Licht für das, was gerade zählt.
enum Tone {
    static let canvas = dynamic(0xF3F4FB, 0x0B0C1D)
    static let card = dynamic(0xFFFFFF, 0x15172F)
    /// Gewählter Teil eines Umschalters.
    static let raised = dynamic(0xFFFFFF, 0x4F58AE)
    /// Kleine Glasflächen: Knöpfe und Umschalter.
    static let glass = translucent(0xFFFFFF, 0.66, 0xA9B2FF, 0.17)
    static let rim = translucent(0x6A72E0, 0.2, 0xFFFFFF, 0.16)
    static let line = dynamic(0xD5D9EE, 0x2F3359)
    static let ink = dynamic(0x14162D, 0xECEEFC)
    static let inkSoft = dynamic(0x4B5072, 0xB2B7D8)
    static let accent = dynamic(0x4A50DC, 0x95A1FF)
    static let glow = Color(nsColor: hex(0xFFC98A))
    /// Auswahl auf nachtblauem Grund.
    static let selection = Color(nsColor: hex(0x6F7BFF)).opacity(0.42)
    static let alert = dynamic(0xB3382F, 0xFF9484)
    static let onAlert = dynamic(0xFFFFFF, 0x240A08)
    static let good = dynamic(0x0F7F73, 0x5FE3D4)
    static let caution = dynamic(0x8A5A00, 0xFFC46E)
    /// Freier Platz ist im Lichtspeicher der Nachthimmel.
    static let free = Color(nsColor: hex(0x14173F))
    static let system = Color(nsColor: hex(0x636A99))
    static let bar = dynamic(0x6B78EE, 0x6573E6)
    /// Alles Kleinere im Lichtspeicher.
    static let rest = Color(nsColor: hex(0x474D80))

    /// Farbe eines Ordners im Speicher: die seines Bereichs, eigene Ordner in warmem Rot, versteckte in Indigo. Gibt es denselben Bereich mehrfach, wechselt die Helligkeit.
    static func folder(_ category: StorageCategory?, isHidden: Bool, step: Int) -> Color {
        let base = NSColor(category.map(self.category) ?? Color(nsColor: hex(isHidden ? 0x7178C8 : 0xC4604A))), lift: [CGFloat] = [0, 0.5, 0.06, 0.58]
        return Color(nsColor: base.blended(withFraction: lift[step % lift.count], of: .white) ?? base)
    }

    /// Benachbarte Farben sind auch bei Farbfehlsichtigkeit unterscheidbar, geprüft auf hellem und dunklem Grund.
    static func category(_ category: StorageCategory) -> Color {
        switch category {
        case .apps: Color(nsColor: hex(0x5B6BE8))
        case .documents: Color(nsColor: hex(0xC98500))
        case .downloads: Color(nsColor: hex(0x8A5CC2))
        case .pictures: Color(nsColor: hex(0xD9628C))
        case .media: Color(nsColor: hex(0x2F7FD0))
        case .appData: Color(nsColor: hex(0x1C9C8E))
        }
    }

    /// Gleiche geprüfte Farbfolge wie bei den Kategorien, passend zur Reihenfolge von `FileKind`.
    static func kind(_ kind: FileKind) -> Color {
        switch kind {
        case .video: category(.apps)
        case .photo: category(.documents)
        case .music: category(.downloads)
        case .document: category(.pictures)
        case .archive: category(.media)
        case .other: system
        }
    }

    static func risk(_ risk: Risk) -> Color {
        switch risk {
        case .low: accent
        case .medium: caution
        case .high: alert
        }
    }

    private static func dynamic(_ light: UInt32, _ dark: UInt32) -> Color {
        Color(nsColor: NSColor(name: nil) { appearance in
            hex(appearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? dark : light)
        })
    }
    private static func translucent(_ light: UInt32, _ lightAlpha: CGFloat, _ dark: UInt32, _ darkAlpha: CGFloat) -> Color {
        Color(nsColor: NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? hex(dark).withAlphaComponent(darkAlpha) : hex(light).withAlphaComponent(lightAlpha)
        })
    }
    private static func hex(_ value: UInt32) -> NSColor {
        NSColor(srgbRed: CGFloat(value >> 16 & 0xFF) / 255, green: CGFloat(value >> 8 & 0xFF) / 255,
                blue: CGFloat(value & 0xFF) / 255, alpha: 1)
    }
}

extension Int64 {
    var asSize: String { formatted(.byteCount(style: .file).locale(Language.current.locale)) }
}
extension Int {
    func counted(_ one: String, _ many: String) -> String {
        "\(formatted(.number.locale(Language.current.locale))) \(self == 1 ? one : many)"
    }
}
extension Date {
    var asDay: String { formatted(.dateTime.day().month(.wide).year().locale(Language.current.locale)) }
    var asMoment: String { formatted(.dateTime.day().month(.wide).year().hour().minute().locale(Language.current.locale)) }
}

extension Font {
    /// Breite Schrift für Titel und große Zahlen.
    static func display(_ size: CGFloat) -> Font { .system(size: size, weight: .semibold).width(.expanded) }
}

struct MainButtonStyle: ButtonStyle {
    /// Für Schritte, die etwas entfernen.
    var isRemoval = false
    func makeBody(configuration: Configuration) -> some View { Face(configuration: configuration, isRemoval: isRemoval) }

    private struct Face: View {
        let configuration: Configuration
        let isRemoval: Bool
        @Environment(\.isEnabled) private var isEnabled
        @State private var isHovered = false
        var body: some View {
            configuration.label
                .font(.system(size: 13, weight: .semibold)).lineLimit(1).fixedSize()
                .padding(.horizontal, 17).padding(.vertical, 8)
                .foregroundStyle(!isEnabled ? Tone.inkSoft : isRemoval ? Tone.onAlert : .white)
                .background(!isEnabled ? AnyShapeStyle(Tone.line) : isRemoval ? AnyShapeStyle(Tone.alert) : AnyShapeStyle(Brand.action), in: .capsule)
                .overlay { if isEnabled { Capsule().strokeBorder(LinearGradient(colors: [.white.opacity(0.55), .white.opacity(0.08)], startPoint: .top, endPoint: .bottom)) } }
                .overlay { if isEnabled { Sheen(runs: isHovered) } }
                .shadow(color: (isRemoval ? Tone.alert : Color(cgColor: LightCore.rgb(0x4B55F0))).opacity(!isEnabled ? 0 : isHovered ? 0.6 : 0.3), radius: isHovered ? 16 : 9, y: isHovered ? 5 : 3)
                .scaleEffect(Motion.isReduced ? 1 : configuration.isPressed ? 0.95 : isHovered && isEnabled ? 1.03 : 1).opacity(configuration.isPressed ? 0.85 : 1)
                .contentShape(.capsule).onHover { isHovered = $0 }
                .animation(Motion.quick, value: isHovered).animation(Motion.quick, value: configuration.isPressed)
        }
    }
}

struct SideButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View { Face(configuration: configuration) }

    private struct Face: View {
        let configuration: Configuration
        @Environment(\.isEnabled) private var isEnabled
        @State private var isHovered = false
        var body: some View {
            configuration.label
                .font(.system(size: 13, weight: .medium)).lineLimit(1).fixedSize()
                .padding(.horizontal, 14).padding(.vertical, 7)
                .foregroundStyle(isEnabled ? Tone.ink : Tone.inkSoft)
                .background { Capsule().fill(Tone.glass.opacity(isHovered && isEnabled ? 1 : 0.8)) }
                .overlay { Capsule().strokeBorder(Tone.rim) }
                .scaleEffect(configuration.isPressed && !Motion.isReduced ? 0.95 : 1).opacity(isEnabled ? 1 : 0.6)
                .contentShape(.capsule).onHover { isHovered = $0 }
                .animation(Motion.quick, value: isHovered).animation(Motion.quick, value: configuration.isPressed)
        }
    }
}

extension View {
    func card() -> some View {
        clipShape(.rect(cornerRadius: 18)).background(Glass(radius: 18))
    }
    /// Leuchtet unter dem Zeiger auf. Für Karten, die man anklicken kann.
    func spotlit(_ radius: CGFloat = 18) -> some View { modifier(Spotlight(radius: radius)) }
    /// Dunkle Fläche mit Lichtschein, in beiden Erscheinungsbildern gleich.
    func nightCard() -> some View {
        background(NightSky()).clipShape(.rect(cornerRadius: 20)).environment(\.colorScheme, .dark)
    }
}

/// Glasfläche im Lichtraum: lässt das Licht dahinter durch, oben fängt die Kante es ein.
struct Glass: View {
    let radius: CGFloat
    @Environment(\.colorScheme) private var scheme
    var body: some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous), isDark = scheme == .dark
        shape.fill(LinearGradient(colors: isDark ? [.white.opacity(0.105), .white.opacity(0.045)] : [.white.opacity(0.94), .white.opacity(0.84)], startPoint: .top, endPoint: .bottom))
            .background { if isDark { shape.fill(Color(cgColor: LightCore.rgb(0x0B0D26, 0.6))) } }
            .overlay { shape.strokeBorder(LinearGradient(colors: isDark ? [.white.opacity(0.3), .white.opacity(0.05), .white.opacity(0.12)] : [.white, .white.opacity(0.45), .white.opacity(0.8)], startPoint: .topLeading, endPoint: .bottomTrailing)) }
            .background {
                // Der Schatten liegt nur außen, sonst trübt er das Glas ein.
                shape.fill(.black).shadow(color: Color(cgColor: LightCore.rgb(isDark ? 0x000000 : 0x3A3FA8, isDark ? 0.4 : 0.2)), radius: 20, y: 10)
                    .mask { Rectangle().padding(-60).overlay { shape.blendMode(.destinationOut) }.compositingGroup() }
            }
    }
}

/// Ein Lichtstreif läuft einmal über den Knopf.
private struct Sheen: View {
    let runs: Bool
    var body: some View {
        if !Motion.isReduced {
            GeometryReader { area in
                LinearGradient(colors: [.clear, .white.opacity(0.45), .clear], startPoint: .leading, endPoint: .trailing)
                    .frame(width: 46).rotationEffect(.degrees(18)).frame(height: area.size.height * 2.4).offset(x: runs ? area.size.width + 30 : -76, y: -area.size.height * 0.7)
                    .animation(runs ? .easeOut(duration: 0.65) : nil, value: runs)
            }
            .clipShape(.capsule).allowsHitTesting(false)
        }
    }
}

private struct Spotlight: ViewModifier {
    let radius: CGFloat
    @State private var point: CGPoint?
    @State private var size = CGSize.zero
    @Environment(\.colorScheme) private var scheme
    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        let center = UnitPoint(x: (point?.x ?? 0) / max(1, size.width), y: (point?.y ?? 0) / max(1, size.height))
        content
            .background {
                if point != nil { shape.fill(RadialGradient(colors: [Color(cgColor: LightCore.rgb(0x7A86FF, scheme == .dark ? 0.34 : 0.26)), .clear], center: center, startRadius: 0, endRadius: 210)).transition(.opacity) }
            }
            .overlay {
                if point != nil { shape.strokeBorder(RadialGradient(colors: [Color(cgColor: LightCore.rgb(scheme == .dark ? 0xC9D2FF : 0x5A63F0, 0.95)), .clear], center: center, startRadius: 0, endRadius: 190), lineWidth: 1.5).allowsHitTesting(false).transition(.opacity) }
            }
            .onGeometryChange(for: CGSize.self) { $0.size } action: { size = $0 }
            .onContinuousHover { phase in
                if case .active(let at) = phase { if point == nil { withAnimation(Motion.quick) { point = at } } else { point = at } }
                else { withAnimation(.easeOut(duration: 0.35)) { point = nil } }
            }
    }
}

extension Text {
    init(_ phrase: Phrase) { self.init(verbatim: phrase.text) }
}
