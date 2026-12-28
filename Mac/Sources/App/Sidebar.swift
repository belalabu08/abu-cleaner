import SwiftUI

/// Die Bereiche nach Aufgabe geordnet, mit dem, was gerade läuft oder gefunden wurde, und dem freien Platz unten.
struct Sidebar: View {
    static let width: CGFloat = 276
    /// Hier geht die Nacht in den Horizont über, deshalb steht rechts nichts mehr.
    private static let shore: CGFloat = 40
    @Environment(AppModel.self) private var model
    @Namespace private var marker
    @State private var hovered: Screen?
    @State private var heights: [Screen: CGFloat] = [:]
    @Environment(\.light) private var light

    private struct Section: Identifiable { let title: String?; let screens: [Screen]; var id: String { title ?? "" } }

    /// Der einfache Modus lässt Bereiche weg, deren Arbeit „Bereinigen“ übernimmt oder die Fachwissen brauchen.
    /// Wer über einen Vorschlag dort landet, sieht den Bereich trotzdem.
    private var sections: [Section] {
        [Section(title: nil, screens: [.overview, .guide]), Section(title: L("Find space", "Platz finden"), screens: [.storage, .duplicates, .cloud, .apps]),
         Section(title: "Mac", screens: [.care, .history])].map { section in
            Section(title: section.title, screens: section.screens.filter { !model.settings.simpleMode || $0 == model.screen || $0 != .care })
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 11) {
                CoreMark(mood: model.isAnalyzing || model.guide.isBusy ? .searching : .awake, size: 34, onDisc: false)
                Text("Abu Cleaner").font(.display(16)).foregroundStyle(.white).fixedSize()
            }
            .padding(.horizontal, 8).padding(.top, 48).padding(.bottom, 22).arrives()
            ForEach(sections) { section in
                if let title = section.title {
                    Text(title).font(.system(size: 11, weight: .semibold)).foregroundStyle(.white.opacity(0.74))
                        .padding(.leading, 10).padding(.top, 18).padding(.bottom, 6).accessibilityAddTraits(.isHeader)
                }
                VStack(spacing: 3) { ForEach(section.screens) { screen in row(screen).arrives(1 + (Screen.allCases.firstIndex(of: screen) ?? 0)) } }
            }
            Spacer(minLength: 12)
            SpaceCard().arrives(8)
            settings.padding(.top, 8).arrives(8)
        }
        .animation(Motion.quick, value: model.screen).animation(Motion.quick, value: hovered).animation(Motion.quick, value: model.settings.simpleMode)
        .padding(.leading, 12).padding(.trailing, Self.shore).padding(.bottom, 14)
        .frame(width: Self.width)
        .background { if light == nil { NightSky() } }
        .onChange(of: model.screen) { shine(sends: true) }
        .onChange(of: heights) { shine(sends: false) }
        .environment(\.colorScheme, .dark)
    }

    /// Das Licht am Horizont steht immer auf Höhe des gewählten Bereichs. Beim Wechsel läuft von dort eine Welle los.
    private func shine(sends: Bool) {
        guard let light, let height = heights[model.screen.home] else { return }
        light.sun = height
        if sends { light.send(from: CGPoint(x: Self.width - 14, y: height)) }
    }

    private func row(_ screen: Screen) -> some View {
        let isSelected = model.screen.home == screen, state = status(screen)
        return Button { model.screen = screen } label: {
            HStack(spacing: 0) {
                Image(systemName: screen.symbol).font(.system(size: 13, weight: .medium)).foregroundStyle(.white.opacity(isSelected ? 1 : 0.82))
                    .frame(width: 28, height: 28)
                    .background {
                        Circle().fill(.white.opacity(hovered == screen ? 0.16 : 0))
                        Circle().fill(LinearGradient(colors: [Color(cgColor: LightCore.rgb(0xFFC27A)), Color(cgColor: LightCore.rgb(0xE8577E)), Color(cgColor: LightCore.rgb(0x7A4DF5))], startPoint: .topTrailing, endPoint: .bottomLeading))
                            .shadow(color: Color(cgColor: LightCore.rgb(0xFF9F5A, 0.75)), radius: 9).opacity(isSelected ? 1 : 0)
                        Circle().strokeBorder(.white.opacity(isSelected ? 0.45 : 0))
                    }
                    .scaleEffect(hovered == screen && !isSelected && !Motion.isReduced ? 1.1 : 1)
                Text(screen.title).font(.system(size: 13, weight: isSelected ? .semibold : .medium)).foregroundStyle(.white.opacity(isSelected ? 1 : 0.92)).lineLimit(1).padding(.leading, 11)
                    .offset(x: hovered == screen && !isSelected && !Motion.isReduced ? 3 : 0)
                Spacer(minLength: 4)
                switch state {
                case .none: EmptyView()
                case .busy: Circle().fill(Tone.glow).frame(width: 7, height: 7).transition(.opacity)
                case .found(let bytes):
                    Text(bytes.asShortSize).font(.system(size: 11, weight: .medium)).monospacedDigit().foregroundStyle(.white.opacity(0.82)).fixedSize().transition(.opacity)
                }
            }
            .padding(.leading, 6).padding(.trailing, 12).padding(.vertical, 5)
            .background {
                if isSelected {
                    // Läuft nach rechts in den Horizont aus, dorthin, wo das Licht steht.
                    Capsule().fill(LinearGradient(colors: [.white.opacity(0.08), .white.opacity(0.2), Color(cgColor: LightCore.rgb(0xFFC9A0, 0.3))], startPoint: .leading, endPoint: .trailing))
                        .overlay(Capsule().strokeBorder(LinearGradient(colors: [.white.opacity(0.12), Color(cgColor: LightCore.rgb(0xFFE3C2, 0.7))], startPoint: .leading, endPoint: .trailing)))
                        .matchedGeometryEffect(id: "auswahl", in: marker)
                }
            }
            .contentShape(.rect)
        }
        .onGeometryChange(for: CGFloat.self) { $0.frame(in: .lightRoom).midY } action: { heights[screen] = $0 }
        .buttonStyle(PressStyle()).onHover { hovered = $0 ? screen : hovered == screen ? nil : hovered }
        .transition(.opacity)
        .accessibilityLabel(screen.title).accessibilityValue(state.text).accessibilityAddTraits(isSelected ? .isSelected : [])
    }

    private var settings: some View {
        Button { model.showsSettings = true } label: {
            HStack(spacing: 10) {
                Image(systemName: model.hasFullAccess ? "gearshape" : "lock.shield").frame(width: 20)
                    .foregroundStyle(model.hasFullAccess ? .white.opacity(0.72) : Tone.glow)
                Text(model.hasFullAccess ? L("Settings", "Einstellungen") : L("Allow access", "Zugriff erlauben")).foregroundStyle(.white.opacity(0.86))
                Spacer(minLength: 0)
                if model.places.isDemo { Text("Demo").font(.system(size: 11, weight: .medium)).foregroundStyle(Tone.glow) }
            }
            .font(.system(size: 13)).padding(.horizontal, 10).padding(.vertical, 8).contentShape(.rect)
        }
        .buttonStyle(PressStyle())
    }

    // MARK: Zustand

    private enum Status: Equatable {
        case none, busy, found(Int64)
        var text: String { switch self { case .none: ""; case .busy: L("scanning", "sucht gerade"); case .found(let bytes): L("found \(bytes.asSize)", "\(bytes.asSize) gefunden") } }
    }

    /// Nur Gemessenes. Ohne Suche steht hier nichts.
    private func status(_ screen: Screen) -> Status {
        func found(_ bytes: Int64) -> Status { bytes > 0 ? .found(bytes) : .none }
        switch screen {
        // Im geführten Ablauf steht eine eigene Summe auf der Seite, zwei verschiedene Zahlen würden verwirren.
        case .guide: return model.guide.isBusy || model.cleanup.state == .running ? .busy : model.guide.stage > 0 ? .none : found(model.visibleCleanup.reduce(0) { $0 + $1.bytes })
        case .storage: return model.storage.state == .running ? .busy : .none
        case .duplicates:
            if model.duplicates.state == .running || model.photos.state == .running { return .busy }
            return found((model.duplicates.value?.groups ?? []).reduce(0) { sum, group in
                sum + group.bytesEach * Int64(max(0, group.files.count - 1 - group.clones.count))
            })
        case .cloud: return model.cloud.copies.state == .running || model.cloud.all.state == .running || model.cloudFiles.scan.state == .running ? .busy : found(model.cloud.spareBytes)
        default: return .none
        }
    }
}

/// Freier Platz auf einen Blick. Ein Klick führt zur Karte.
private struct SpaceCard: View {
    @Environment(AppModel.self) private var model
    @State private var isHovered = false
    var body: some View {
        if let volume = model.volume {
            let used = Double(volume.used) / Double(max(1, volume.total))
            Button { model.storageTab = .folders; model.screen = .storage } label: {
                VStack(alignment: .leading, spacing: 9) {
                    HStack(alignment: .firstTextBaseline, spacing: 5) {
                        Text(volume.available.asSize).font(.display(15)).monospacedDigit().foregroundStyle(.white)
                        Text(L("free", "frei")).font(.system(size: 12)).foregroundStyle(.white.opacity(0.72))
                        Spacer(minLength: 0)
                    }
                    GeometryReader { area in
                        ZStack(alignment: .leading) {
                            Capsule().fill(.white.opacity(0.14))
                            Capsule().fill(used > 0.9 ? AnyShapeStyle(Tone.glow) : AnyShapeStyle(LinearGradient(colors: [Color(cgColor: LightCore.rgb(0x7F8CFF)), Color(cgColor: LightCore.rgb(0x36D6CC))], startPoint: .leading, endPoint: .trailing)))
                                .frame(width: max(6, area.size.width * min(1, used)))
                        }
                    }
                    .frame(height: 6)
                }
                .padding(13)
                .background(.white.opacity(isHovered ? 0.12 : 0.07), in: .rect(cornerRadius: 14))
                .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(.white.opacity(0.1)))
                .contentShape(.rect)
            }
            .buttonStyle(PressStyle()).onHover { isHovered = $0 }.animation(Motion.quick, value: isHovered)
            .help(L("\(volume.used.asSize) of \(volume.total.asSize) used", "\(volume.used.asSize) von \(volume.total.asSize) belegt"))
            .accessibilityLabel(L("\(volume.available.asSize) free of \(volume.total.asSize)", "\(volume.available.asSize) frei von \(volume.total.asSize)"))
        }
    }
}
