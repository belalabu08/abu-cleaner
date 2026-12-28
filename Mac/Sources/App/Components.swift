import SwiftUI

/// Kopf jedes Bereichs: links Titel und wofür er da ist, rechts was die ganze Suche betrifft. Überall gleich hoch.
struct ScreenHeader<Trailing: View>: View {
    let title: String
    let text: String
    @ViewBuilder var trailing: Trailing
    var body: some View {
        HStack(alignment: .center, spacing: 24) {
            VStack(alignment: .leading, spacing: 4) {
                Text(title).font(.display(27)).foregroundStyle(Tone.ink).lineLimit(1)
                    .accessibilityAddTraits(.isHeader)
                Text(text).font(.system(size: 13)).foregroundStyle(Tone.inkSoft).lineLimit(1).contentTransition(.opacity)
            }
            Spacer(minLength: 0)
            HStack(spacing: 10) { trailing }
        }
        .frame(height: 54)
        .padding(.horizontal, 32).padding(.top, 34).padding(.bottom, 16)
    }
}

/// Zweite Zeile, immer an derselben Stelle: links die Ansichten des Bereichs, rechts was gerade zu sehen ist.
struct SubBar<Leading: View, Trailing: View>: View {
    @ViewBuilder var leading: Leading
    @ViewBuilder var trailing: Trailing
    var body: some View {
        HStack(spacing: 14) { leading; Spacer(minLength: 0); trailing }
            .font(.system(size: 13)).foregroundStyle(Tone.inkSoft)
            .frame(height: 34).padding(.horizontal, 32).padding(.bottom, 16)
    }
}
extension SubBar where Trailing == EmptyView {
    init(@ViewBuilder leading: () -> Leading) { self.init(leading: leading) { EmptyView() } }
}

/// Ruhiger Platzhalter für Start, leere Ergebnisse und Fehler.
struct Message<Actions: View>: View {
    var symbol: String?
    var mood = Mood.awake
    let title: String
    var text: String?
    @ViewBuilder var actions: Actions
    var body: some View {
        VStack(spacing: 14) {
            if let symbol {
                Image(systemName: symbol).font(.system(size: 34, weight: .light)).foregroundStyle(Tone.alert).accessibilityHidden(true)
            } else {
                Stage(mood: mood, size: 148).padding(.bottom, 34)
            }
            Text(title).font(.display(22)).foregroundStyle(Tone.ink).multilineTextAlignment(.center).arrives(1)
            if let text {
                Text(text).font(.system(size: 13)).foregroundStyle(Tone.inkSoft)
                    .multilineTextAlignment(.center).frame(maxWidth: 380).fixedSize(horizontal: false, vertical: true).arrives(2)
            }
            HStack(spacing: 10) { actions }.padding(.top, 6).arrives(3)
        }
        .padding(32)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

/// Zeigt je nach Zustand eines Suchlaufs Start, Fortschritt, Fehler oder Ergebnis.
struct ScanContent<Value: Sendable, Idle: View, Done: View>: View {
    @Environment(AppModel.self) private var model
    @Environment(\.light) private var light
    let scan: Scan<Value>
    let progress: String
    let restart: () -> Void
    @ViewBuilder var idle: Idle
    @ViewBuilder var done: (Value) -> Done
    var body: some View {
        ZStack { content }.frame(maxWidth: .infinity, maxHeight: .infinity).animation(Motion.quick, value: scan.state)
            .onChange(of: scan.state == .running, initial: true) { light?.enter("suche", scan.state == .running ? "läuft" : "ruht") }
    }
    @ViewBuilder private var content: some View {
        switch scan.state {
        case .idle: idle.place("suche", "ruht").transition(Motion.arrive)
        case .running: Progressing(meter: scan.meter, home: model.places.home, title: progress) { scan.cancel() }.place("suche", "läuft").transition(.opacity)
        case .failed(let reason):
            Message(symbol: "exclamationmark.triangle", title: L("Scan cancelled", "Suche abgebrochen"), text: reason) {
                Button(L("Search again", "Erneut suchen"), action: restart).buttonStyle(MainButtonStyle())
            }
        case .done: if let value = scan.value { VStack(spacing: 0) { done(value) }.place("suche", "ruht").transition(Motion.arrive) } else { idle.place("suche", "ruht") }
        }
    }
}

/// Umschalter zwischen verwandten Ansichten eines Bereichs.
struct TabPicker<Tab: Choice>: View {
    @Binding var selection: Tab
    @Namespace private var marker
    var body: some View {
        HStack(spacing: 2) {
            ForEach(Tab.allCases, id: \.self) { tab in
                let isOn = tab == selection
                Button { Motion.run { selection = tab } } label: {
                    Text(tab.title).font(.system(size: 13, weight: isOn ? .semibold : .medium)).lineLimit(1).fixedSize()
                        .foregroundStyle(isOn ? Tone.ink : Tone.inkSoft)
                        .padding(.horizontal, 14).padding(.vertical, 5)
                        .background {
                            if isOn { Capsule().fill(Tone.raised).shadow(color: Color(cgColor: LightCore.rgb(0x2A2E90, 0.28)), radius: 6, y: 2).matchedGeometryEffect(id: "auswahl", in: marker) }
                        }
                        .contentShape(.capsule)
                }
                .buttonStyle(.plain).accessibilityAddTraits(isOn ? .isSelected : [])
            }
        }
        .padding(3).background(Tone.glass.opacity(0.75), in: .capsule).overlay { Capsule().strokeBorder(Tone.rim) }
        .accessibilityElement(children: .contain).accessibilityLabel(L("View", "Ansicht"))
    }
}

/// Sichtbare Filterknöpfe. Im schmalen Fenster fallen zuerst die Anzahlen weg.
struct FilterChips<Value: Hashable>: View {
    struct Option { let value: Value; let title: String; let count: Int }
    let options: [Option]
    let selected: Value
    let choose: (Value) -> Void
    var body: some View {
        ViewThatFits(in: .horizontal) { row(counted: true, padding: 11); row(counted: false, padding: 11); row(counted: false, padding: 8) }
            .accessibilityElement(children: .contain).accessibilityLabel(L("Filter", "Filter"))
    }
    private func row(counted: Bool, padding: CGFloat) -> some View {
        HStack(spacing: 6) {
            ForEach(options, id: \Option.value) { (option: Option) in
                let isOn = option.value == selected, count = option.count.formatted(.number.locale(Language.current.locale))
                Button { Motion.run { choose(option.value) } } label: {
                    HStack(spacing: 5) {
                        Text(option.title).fontWeight(isOn ? .semibold : .medium)
                        if counted { Text(count).monospacedDigit().opacity(0.7) }
                    }
                    .font(.system(size: 12)).lineLimit(1).fixedSize().foregroundStyle(isOn ? AnyShapeStyle(.white) : AnyShapeStyle(Tone.ink))
                    .padding(.horizontal, padding).padding(.vertical, 5)
                    .background(isOn ? AnyShapeStyle(Brand.action) : AnyShapeStyle(Tone.accent.opacity(0.09)), in: .capsule).contentShape(.capsule)
                }
                .buttonStyle(.plain).disabled(option.count == 0 && !isOn).opacity(option.count == 0 && !isOn ? 0.4 : 1)
                .help("\(option.title): \(count)").accessibilityLabel(option.title).accessibilityValue(count).accessibilityAddTraits(isOn ? .isSelected : [])
            }
        }
    }
}

struct RiskBadge: View {
    let risk: Risk
    var compact = false
    var body: some View {
        HStack(spacing: 4) {
            Image(systemName: risk.symbol)
            if !compact { Text(risk.title) }
        }
        .font(.system(size: 11, weight: .medium)).foregroundStyle(Tone.risk(risk))
        .lineLimit(1).fixedSize().help("\(risk.title): \(risk.explanation)")
        .accessibilityElement().accessibilityLabel(risk.title)
    }
}

/// Dünner Anteilsbalken hinter einer Größe.
struct ShareBar: View {
    let share: Double
    var color: AnyShapeStyle = AnyShapeStyle(Tone.bar)
    @State private var isGrown = false
    var body: some View {
        GeometryReader { area in
            ZStack(alignment: .leading) {
                Capsule().fill(Tone.line.opacity(0.7))
                Capsule().fill(color).frame(width: max(3, area.size.width * min(1, max(0, share)) * (isGrown ? 1 : 0)))
            }
        }
        .frame(height: 6).accessibilityHidden(true)
        .animation(Motion.slow, value: share)
        .onAppear { withAnimation(Motion.slow) { isGrown = true } }
    }
}

struct Progressing: View {
    let meter: ScanMeter
    let home: URL
    let title: String
    let cancel: () -> Void
    var body: some View {
        TimelineView(.periodic(from: .now, by: 0.15)) { _ in
            let now = meter.snapshot
            VStack(spacing: 14) {
                Stage(mood: .searching, size: 170, onDisc: false).padding(.bottom, 34)
                if let fraction = now.fraction {
                    ProgressView(value: min(1, max(0, fraction))).frame(width: 280).tint(Tone.accent)
                }
                Text(now.phase?.text ?? title)
                    .font(.display(20)).foregroundStyle(Tone.ink)
                Text(now.files.counted(L("file", "Datei"), L("files", "Dateien")))
                    .font(.system(size: 13)).monospacedDigit().foregroundStyle(Tone.inkSoft)
                Button(L("Cancel", "Abbrechen"), action: cancel).buttonStyle(SideButtonStyle()).keyboardShortcut(.cancelAction)
            }
            .padding(32)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .nightStage().padding(.horizontal, 32).padding(.bottom, 28)
    }
}

struct Notice<Actions: View>: View {
    var symbol = "info.circle"
    var tint = Tone.accent
    let text: String
    @ViewBuilder var actions: Actions
    var body: some View {
        HStack(alignment: .center, spacing: 12) {
            Image(systemName: symbol).foregroundStyle(tint).accessibilityHidden(true)
            Text(text).font(.system(size: 12)).foregroundStyle(Tone.ink).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 8)
            actions
        }
        .padding(.horizontal, 14).padding(.vertical, 10)
        .background(tint.opacity(0.1), in: .rect(cornerRadius: 14)).background(Tone.glass.opacity(0.6), in: .rect(cornerRadius: 14))
        .overlay { RoundedRectangle(cornerRadius: 14).strokeBorder(tint.opacity(0.22)) }
    }
}
extension Notice where Actions == EmptyView {
    init(symbol: String = "info.circle", tint: Color = Tone.accent, text: String) {
        self.init(symbol: symbol, tint: tint, text: text) { EmptyView() }
    }
}

struct Tag: View {
    let text: String
    var tint = Tone.inkSoft
    var body: some View {
        Text(text).font(.system(size: 11, weight: .medium)).foregroundStyle(tint)
            .padding(.horizontal, 7).padding(.vertical, 2)
            .background(tint.opacity(0.12), in: .capsule)
            .lineLimit(1).fixedSize()
    }
}

/// Eine auswählbare Zeile mit Symbol, Ort, Größe und Vorschau.
struct SelectRow<Tags: View>: View {
    @Environment(AppModel.self) private var model
    let url: URL
    let title: String
    var detail: String?
    let bytes: Int64
    @Binding var isOn: Bool
    var isLocked = false
    var canPreview = true
    var about: (() -> Explanation)?
    @ViewBuilder var tags: Tags
    @State private var isHovered = false

    var body: some View {
        HStack(spacing: 12) {
            Toggle(isOn: $isOn) { Text(L("Select \(title)", "\(title) auswählen")) }
                .toggleStyle(.checkbox).labelsHidden().disabled(isLocked)
            Image(nsImage: FileIcon.of(url.path)).resizable().frame(width: 28, height: 28)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                    .lineLimit(1).truncationMode(.middle)
                Text(detail ?? url.shortPath(home: model.places.home)).font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
                    .lineLimit(1).truncationMode(.middle).help(url.path)
            }
            Spacer(minLength: 12)
            HStack(spacing: 8) { tags }
            Text(bytes.asSize).font(.system(size: 13)).monospacedDigit().foregroundStyle(Tone.ink).lineLimit(1).frame(width: 72, alignment: .trailing)
            HStack(spacing: 8) {
                if let about { AboutButton(title: title, url: url, about: about) }
                FileButtons(url: url, title: title, canPreview: canPreview).opacity(isHovered ? 1 : 0.35)
            }
            .frame(width: 66, alignment: .trailing)
        }
        .padding(.horizontal, 16).padding(.vertical, 9)
        .background { Rectangle().fill(Tone.accent.opacity(isOn ? 0.09 : isHovered ? 0.05 : 0)) }
        .contentShape(.rect).onHover { isHovered = $0 }
        .animation(Motion.quick, value: isHovered).animation(Motion.quick, value: isOn)
        .onTapGesture { if !isLocked { isOn.toggle() } }
    }
}

struct RowDivider: View {
    var body: some View { Rectangle().fill(Tone.line).frame(height: 1).padding(.leading, 16) }
}

extension View {
    /// Listen laufen oben und unten weich aus, statt an einer Kante abzubrechen.
    func softEdges(top: CGFloat = 10, bottom: CGFloat = 22) -> some View {
        mask {
            VStack(spacing: 0) {
                LinearGradient(colors: [.clear, .black], startPoint: .top, endPoint: .bottom).frame(height: top)
                Color.black
                LinearGradient(colors: [.black, .clear], startPoint: .top, endPoint: .bottom).frame(height: bottom)
            }
            .padding(.horizontal, -40)
        }
        .contentMargins(.top, top, for: .scrollContent).padding(.top, -top)
    }
    /// Schwebende Leiste am unteren Rand.
    func actionBar() -> some View { padding(.leading, 22).padding(.trailing, 14).padding(.vertical, 12).background(Glass(radius: 24)).padding(.horizontal, 32).padding(.top, 4).padding(.bottom, 20) }
}

/// Aufklappbare Gruppe mit Haken für alles darin. In allen Aufräumlisten gleich, damit zugeklappt alles auf einen Blick passt.
struct GroupHead<Tags: View>: View {
    let symbol: String
    let title: String
    let text: String
    let count: Int
    let bytes: Int64
    let chosen: Int
    @Binding var isOpen: Bool
    var hint = ""
    let toggle: () -> Void
    var about: (() -> Explanation)?
    @ViewBuilder var tags: Tags
    @State private var isHovered = false
    var body: some View {
        HStack(spacing: 14) {
            Button { Motion.run(toggle) } label: {
                Image(systemName: chosen == 0 ? "circle" : chosen == count ? "checkmark.circle.fill" : "minus.circle.fill")
                    .font(.system(size: 19)).foregroundStyle(chosen == 0 ? Tone.inkSoft : Tone.accent).contentTransition(.symbolEffect(.replace)).contentShape(.circle)
            }
            .buttonStyle(PressStyle()).accessibilityLabel(L("Select \(title)", "\(title) auswählen"))
            .accessibilityValue(chosen == 0 ? L("not selected", "nicht ausgewählt") : chosen == count ? L("selected", "ausgewählt") : L("partly selected", "teilweise ausgewählt"))
            Button { Motion.run { isOpen.toggle() } } label: {
                HStack(spacing: 14) {
                    Image(systemName: symbol).font(.system(size: 16)).foregroundStyle(Tone.accent).frame(width: 26)
                    VStack(alignment: .leading, spacing: 3) {
                        HStack(spacing: 8) {
                            Text(title).font(.system(size: 14, weight: .semibold)).foregroundStyle(Tone.ink)
                            tags
                        }
                        Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).help(hint)
                    }
                    Spacer(minLength: 12)
                    Text(count.counted(L("item", "Objekt"), L("items", "Objekte"))).font(.system(size: 12)).monospacedDigit().foregroundStyle(Tone.inkSoft).fixedSize()
                    Text(bytes.asSize).font(.system(size: 14, weight: .semibold)).monospacedDigit().foregroundStyle(Tone.ink).lineLimit(1).frame(width: 78, alignment: .trailing)
                    Image(systemName: "chevron.right").font(.system(size: 11, weight: .semibold)).foregroundStyle(Tone.inkSoft).rotationEffect(.degrees(isOpen ? 90 : 0))
                }
                .multilineTextAlignment(.leading).contentShape(.rect)
            }
            .buttonStyle(.plain).accessibilityLabel(L("\(title), \(count.counted(L("item", "Objekt"), L("items", "Objekte"))), \(bytes.asSize), details", "\(title), \(count.counted(L("item", "Objekt"), L("items", "Objekte"))), \(bytes.asSize), Einzelheiten"))
            .accessibilityValue(isOpen ? L("expanded", "aufgeklappt") : L("collapsed", "zugeklappt"))
            if let about { AboutButton(title: title, about: about) }
        }
        .padding(.horizontal, 18).padding(.vertical, 12)
        .background { Rectangle().fill(Tone.accent.opacity(isHovered ? 0.05 : 0)) }
        .onHover { isHovered = $0 }.animation(Motion.quick, value: isHovered)
    }
}

/// Überschrift über einer Karte.
struct SectionTitle: View {
    let text: String
    init(_ text: String) { self.text = text }
    var body: some View { Text(text).font(.system(size: 14, weight: .semibold)).foregroundStyle(Tone.ink).accessibilityAddTraits(.isHeader) }
}

/// Fußleiste mit Auswahl und Weg zur Bestätigung. Alles, was die Auswahl betrifft, steht hier und nur hier.
struct ActionBar<Extra: View>: View {
    let count: Int
    /// Fehlt, wenn keine Größe bekannt ist.
    let bytes: Int64?
    var note: String?
    var button = L("Remove…", "Entfernen …")
    let action: () -> Void
    @ViewBuilder var extra: Extra
    var body: some View {
        HStack(spacing: 16) {
            if count == 0 {
                Text(L("Nothing selected", "Nichts ausgewählt")).foregroundStyle(Tone.inkSoft)
            } else {
                if let bytes { Text(bytes.asSize).font(.display(16)).monospacedDigit().foregroundStyle(Tone.ink).contentTransition(.numericText(value: Double(bytes))).lineLimit(1).fixedSize() }
                let chosen = Text(L("\(count.formatted(.number.locale(Language.current.locale))) selected", "\(count.formatted(.number.locale(Language.current.locale))) ausgewählt")).foregroundStyle(Tone.inkSoft).lineLimit(1).fixedSize()
                if let note {
                    let remark = Text(note).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).lineLimit(1).fixedSize()
                    // Im schmalen Fenster rückt der Hinweis unter die Anzahl.
                    ViewThatFits(in: .horizontal) { HStack(spacing: 16) { chosen; remark }; VStack(alignment: .leading, spacing: 1) { chosen; remark } }
                } else { chosen }
            }
            Spacer()
            extra
            Button(button, action: action).buttonStyle(MainButtonStyle()).disabled(count == 0)
        }
        .font(.system(size: 13)).animation(Motion.quick, value: bytes)
        .actionBar()
    }
}

extension ActionBar where Extra == EmptyView {
    init(count: Int, bytes: Int64?, note: String? = nil, button: String = L("Remove…", "Entfernen …"), action: @escaping () -> Void) {
        self.init(count: count, bytes: bytes, note: note, button: button, action: action) { EmptyView() }
    }
}

extension Binding where Value == Bool {
    @MainActor static func member(_ url: URL, of set: Binding<Set<URL>>) -> Binding<Bool> {
        Binding(get: { set.wrappedValue.contains(url) },
                set: { if $0 { set.wrappedValue.insert(url) } else { set.wrappedValue.remove(url) } })
    }
}
