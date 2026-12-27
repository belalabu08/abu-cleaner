import SwiftUI

/// Eine Schicht im Lichtspeicher.
struct Stratum: Identifiable, Equatable {
    let id: String
    let title: String
    let bytes: Int64
    let color: Color
    var style = LightState.Layer.Style.plain
}

/// Der Lichtspeicher: ein Glasgefäß, in dem Licht wie Wasser steht. Die Höhe jeder Schicht entspricht ihrem Anteil.
/// Mit `capacity` ist es oben offen und zeigt den freien Platz als Nachthimmel, ohne füllen die Schichten es ganz.
/// Gezeichnet wird es im Lichtraum, hier liegen Ort, Beschriftung und Bedienung.
struct VesselView: View {
    /// Von oben nach unten.
    let strata: [Stratum]
    var capacity: Int64?
    var isSearching = false
    var showsNames = false
    /// Wechselt der Inhalt ganz, wachsen die neuen Schichten aus `origin` heraus.
    var key = ""
    var origin: ClosedRange<Double>?
    var highlighted: String?
    var onHover: ((String?) -> Void)?
    var onSelect: ((String) -> Void)?
    static let freeID = "free"

    @Environment(\.light) private var light
    @Environment(\.place) private var place
    @State private var id = UUID()
    @State private var frame = CGRect.zero

    /// Anteile an der Höhe. Kopien ohne eigenen Platz zählen beim Messen mehrfach, deshalb gilt immer die Summe aus `VolumeInfo`.
    static func spans(_ strata: [Stratum], capacity: Int64?) -> [(stratum: Stratum, from: Double, to: Double)] {
        let used = strata.reduce(0) { $0 + $1.bytes }, whole = Double(max(1, capacity ?? used))
        var edge = capacity == nil ? 0 : 1 - min(1, Double(used) / whole)
        return strata.map { stratum in
            let from = edge
            edge = min(1, edge + Double(stratum.bytes) / whole)
            return (stratum, from, edge)
        }
    }

    private var content: LightState.Vessel {
        .init(slot: capacity == nil ? .folder : .whole, frame: frame, layers: Self.spans(strata, capacity: capacity).map { span in
            .init(id: span.stratum.id, share: span.to - span.from, color: span.stratum.color.layerTone, style: span.stratum.style, isLit: highlighted == nil || highlighted == span.stratum.id)
        }, isRough: isSearching, key: key, origin: origin)
    }

    var body: some View {
        let spans = Self.spans(strata, capacity: capacity)
        GeometryReader { area in
            ZStack(alignment: .top) {
                if light == nil { still(spans, area.size) }
                if showsNames {
                    ForEach(spans, id: \.stratum.id) { span in
                        let height = (span.to - span.from) * area.size.height
                        if height >= 22 {
                            HStack(spacing: 8) {
                                Text(span.stratum.title).truncationMode(.middle)
                                Spacer(minLength: 0)
                                Text((span.to - span.from).asShare).monospacedDigit().fixedSize()
                            }
                            .lineLimit(1).font(.system(size: 12, weight: .semibold)).foregroundStyle(span.stratum.color.readableInk)
                            .padding(.leading, 18).padding(.trailing, 14).frame(height: height).offset(y: span.from * area.size.height)
                            .opacity(highlighted == nil || highlighted == span.stratum.id ? 1 : 0.55)
                        }
                    }
                    .id(key).transition(.asymmetric(insertion: .opacity.animation(.easeOut(duration: 0.25).delay(Motion.isReduced ? 0 : 0.28)), removal: .opacity.animation(.easeOut(duration: 0.08))))
                }
            }
            .frame(width: area.size.width, height: area.size.height, alignment: .top)
            .contentShape(.rect)
            .onContinuousHover { phase in
                guard let onHover else { return }
                let hit: String? = if case .active(let point) = phase { stratum(at: point.y / max(1, area.size.height), spans) } else { nil }
                if hit != highlighted { onHover(hit) }
            }
            .overlay(alignment: .top) { if let onSelect { targets(spans, area.size, onSelect) } }
        }
        .animation(Motion.quick, value: highlighted)
        .onGeometryChange(for: CGRect.self) { $0.frame(in: .lightRoom) } action: { frame = $0 }
        .onChange(of: content) { _, new in if new.frame.width > 1 { light?.vessel(id, new, in: place) } }
        .onDisappear { light?.vessel(id, nil) }
        .accessibilityElement()
        .accessibilityLabel(L("Storage breakdown", "Speicherverteilung"))
        .accessibilityValue(((capacity.map { [(L("Free", "Frei"), max(0, $0 - strata.reduce(0) { $0 + $1.bytes }))] } ?? []) + strata.filter { !$0.title.isEmpty }.map { ($0.title, $0.bytes) }).map { "\($0.0) \($0.1.asSize)" }.joined(separator: ", "))
    }

    /// Jede Schicht ist ein echter Knopf: So zählt schon der erste Klick, auch wenn das Fenster gerade hinten lag.
    private func targets(_ spans: [(stratum: Stratum, from: Double, to: Double)], _ size: CGSize, _ select: @escaping (String) -> Void) -> some View {
        let sky = capacity == nil ? [] : [(id: Self.freeID, from: 0.0, to: spans.first?.from ?? 1)]
        return ZStack(alignment: .top) {
            ForEach(sky + spans.map { (id: $0.stratum.id, from: $0.from, to: $0.to) }, id: \.id) { area in
                Button { select(area.id) } label: { Color.clear.contentShape(.rect) }
                    .buttonStyle(.plain).focusable(false)
                    .frame(height: max(0, (area.to - area.from) * size.height)).offset(y: area.from * size.height)
            }
        }
    }

    private func stratum(at height: Double, _ spans: [(stratum: Stratum, from: Double, to: Double)]) -> String? {
        if capacity != nil, height < spans.first?.from ?? 1 { return Self.freeID }
        return spans.first { height >= $0.from && height < $0.to }?.stratum.id
    }

    /// Ohne Grafikchip: dieselbe Aufteilung als ruhige Flächen.
    private func still(_ spans: [(stratum: Stratum, from: Double, to: Double)], _ size: CGSize) -> some View {
        ZStack(alignment: .top) {
            Color.black.opacity(0.3)
            ForEach(spans, id: \.stratum.id) { span in
                Rectangle().fill(span.stratum.color).frame(height: max(0, (span.to - span.from) * size.height - 1)).offset(y: span.from * size.height)
            }
        }
        .clipShape(.rect(cornerRadius: 16)).overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(.white.opacity(0.3)))
    }
}

/// Pegel neben dem Gefäß: wie viel frei und wie viel belegt ist, jeweils auf Höhe des eigenen Bereichs.
/// Die beiden Mitten liegen immer eine halbe Gefäßhöhe auseinander, die Angaben stoßen deshalb nie zusammen.
struct TideMarks: View {
    let volume: VolumeInfo
    var body: some View {
        let free = min(1, max(0, Double(volume.available) / Double(max(1, volume.total))))
        GeometryReader { area in
            let height = area.size.height
            ZStack(alignment: .topLeading) {
                mark(free, L("free", "frei"), from: 0, to: free * height, in: height)
                mark(1 - free, L("used", "belegt"), from: free * height, to: height, in: height)
            }
        }
        .animation(Motion.slow, value: free)
        .accessibilityElement(children: .combine)
    }

    private func mark(_ share: Double, _ title: String, from: CGFloat, to: CGFloat, in height: CGFloat) -> some View {
        let half: CGFloat = 17, middle = min(height - half, max(half, (from + to) / 2))
        return HStack(spacing: 8) {
            Capsule().fill(Tone.ink.opacity(0.5)).frame(width: 2, height: max(2, to - from - 6)).frame(width: 2, height: 2 * half).offset(y: (from + to) / 2 - middle)
            VStack(alignment: .leading, spacing: 0) {
                Text(share.asShare).font(.system(size: 13, weight: .semibold)).monospacedDigit().foregroundStyle(Tone.ink)
                Text(title).font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
            }
            .lineLimit(1).fixedSize()
        }
        .frame(height: 2 * half).offset(y: middle - half)
    }
}

extension Color {
    fileprivate var parts: (Double, Double, Double) {
        let color = NSColor(self).usingColorSpace(.sRGB) ?? .gray
        return (color.redComponent, color.greenComponent, color.blueComponent)
    }
    /// Farbe im Gefäß: unter weißer Schrift eine Spur tiefer, unter dunkler eine Spur heller als in der Liste.
    @MainActor var layerTone: SIMD3<Float> { let (r, g, b) = parts; return SIMD3(Float(r), Float(g), Float(b)) * (isDeep ? 0.93 : 1.05) }
    /// Weiß oder Nachtblau, je nachdem, was auf dieser Farbe besser lesbar ist.
    @MainActor var readableInk: Color { isDeep ? .white : Color(cgColor: LightCore.rgb(0x07081C)) }
    private var isDeep: Bool {
        func linear(_ value: Double) -> Double { value <= 0.04045 ? value / 12.92 : pow((value + 0.055) / 1.055, 2.4) }
        // In der Mitte einer Schicht ist die Farbe etwas tiefer als in der Liste.
        let (r, g, b) = parts, light = 0.2126 * linear(r * 0.93) + 0.7152 * linear(g * 0.93) + 0.0722 * linear(b * 0.93)
        return 1.05 / (light + 0.05) >= (light + 0.05) / 0.053
    }
}
