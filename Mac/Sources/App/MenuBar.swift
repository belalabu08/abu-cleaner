import SwiftUI

/// Nur das Zeichen, in der Farbe des Systems.
struct MenuBarLabel: View {
    private static let glyph: NSImage = {
        let image = NSImage(size: NSSize(width: 18, height: 18), flipped: true) { _ in
            if let context = NSGraphicsContext.current?.cgContext { LightCore.glyph(in: context, center: CGPoint(x: 9, y: 9), size: 16) }
            return true
        }
        image.isTemplate = true
        return image
    }()
    var body: some View { Image(nsImage: Self.glyph).accessibilityLabel("Abu Cleaner") }
}

/// Fenster unter dem Symbol: oben RAM, darunter Werte und schnelle Aktionen.
struct MenuPanel: View {
    @Environment(AppModel.self) private var model
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismiss) private var dismiss
    private enum Page { case home, apps, network }
    @State private var page = Page.home
    /// Jedes Öffnen lässt den Inhalt neu einsteigen.
    @State private var visit = 0

    var body: some View {
        VStack(spacing: 14) {
            switch page {
            case .home: home.transition(Motion.push(.leading))
            case .apps: AppMemoryList { go(.home) }.transition(Motion.push(.trailing))
            case .network: NetworkPanel { go(.home) }.transition(Motion.push(.trailing))
            }
        }
        .padding(16).frame(width: 320).background(NightSky()).environment(\.colorScheme, .dark).clipped()
        .background(WindowVisibility { visible in
            model.monitor.setOpen(visible)
            if visible { visit += 1; model.refreshEnvironment(); model.loadTrash() } else { close() }
        })
    }

    private func go(_ page: Page) { Motion.run { self.page = page } }

    /// Ein laufender Netzwerktest läuft geschlossen weiter und zeigt sich beim nächsten Öffnen wieder.
    private func close() {
        page = model.network.isRunning ? .network : .home
        model.memory.forget()
        model.network.forget()
    }

    /// Ein Klick startet sofort. Liegt schon ein Ergebnis vor, wird es gezeigt statt neu gemessen.
    private func openNetwork() {
        if case .done = model.network.state {} else { model.network.start() }
        go(.network)
    }

    private var networkDetail: String? {
        switch model.network.state {
        case .idle, .asking: nil
        case .running: "Läuft …"
        case .done(let report): "\(report.grade.title), \(report.down.asMegabits) Mbit/s"
        case .failed(.offline): "Keine Verbindung"
        case .failed(.unreachable): "Kein Internet"
        case .failed(.failed): "Fehlgeschlagen"
        }
    }

    private var home: some View {
        VStack(spacing: 14) {
            MemoryHero { go(.apps) }.arrives(0)
            readings.arrives(1)
            Grid(horizontalSpacing: 8, verticalSpacing: 8) {
                GridRow {
                    PanelTile(symbol: "bubbles.and.sparkles", title: "Bereinigen") { show(.guide) { model.guide.start(.quick) } }.arrives(2)
                    PanelTile(symbol: "trash", title: "Papierkorb", detail: trashSize) { show(.care) { model.reviewTrash() } }.arrives(3)
                }
                GridRow {
                    PanelTile(symbol: "doc.badge.clock", title: "Große Dateien") {
                        show(.storage) { model.storageTab = .large; if model.storage.state == .idle { model.scanStorage(model.places.home) } }
                    }.arrives(4)
                    PanelTile(symbol: "xmark.app", title: "Apps beenden") { go(.apps) }.arrives(5)
                }
                GridRow {
                    PanelTile(symbol: "gauge.with.dots.needle.67percent", title: "Netzwerktest", detail: networkDetail, action: openNetwork).gridCellColumns(2).arrives(6)
                }
            }
            HStack(spacing: 2) {
                Button { show(model.screen) {} } label: { Label("Öffnen", systemImage: "macwindow") }
                    .font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.accent)
                Spacer()
                tool("gearshape", "Einstellungen") { show(model.screen) { model.showsSettings = true } }
                tool("power", "Abu Cleaner beenden") { NSApp.terminate(nil) }
            }
            .buttonStyle(.plain).arrives(7)
        }
        .id(visit)
    }

    private var trashSize: String? {
        let bytes = (model.trash ?? []).reduce(0) { $0 + $1.bytes }
        return bytes > 0 ? bytes.asSize : nil
    }

    private var readings: some View {
        let monitor = model.monitor
        return HStack(alignment: .top, spacing: 0) {
            Reading(symbol: Metric.cpu.symbol, title: "CPU", value: monitor.cpu?.asPercent)
            Reading(symbol: Metric.storage.symbol, title: "Frei", value: (monitor.volume ?? model.volume)?.available.asShortSize)
            Reading(symbol: Metric.network.symbol, title: "Netz", value: monitor.network?.down.asRate)
                .help(monitor.network.map { "↓ \($0.down.asRate)   ↑ \($0.up.asRate)" } ?? "Netzwerk")
            if let battery = monitor.battery {
                Reading(symbol: batterySymbol(battery), title: "Akku", value: "\(battery.percent) %").help(batteryText(battery))
            }
            if monitor.heat == .serious || monitor.heat == .critical {
                Reading(symbol: "thermometer.high", title: "Wärme", value: "Hoch").help("macOS drosselt gerade")
            }
        }
        .padding(.vertical, 10).background(.white.opacity(0.06), in: .rect(cornerRadius: 14))
    }

    private func batterySymbol(_ battery: BatteryReading) -> String {
        if battery.isCharging { return "battery.100percent.bolt" }
        return switch battery.percent { case ..<13: "battery.0percent"; case ..<38: "battery.25percent"; case ..<63: "battery.50percent"; case ..<88: "battery.75percent"; default: "battery.100percent" }
    }

    private func batteryText(_ battery: BatteryReading) -> String {
        let time = battery.minutesLeft.map { $0 >= 60 ? "\($0 / 60) h \($0 % 60) min" : "\($0) min" }
        return battery.isCharging ? time.map { "Voll in \($0)" } ?? "Lädt" : battery.isPluggedIn ? "Am Netz" : time.map { "Noch \($0)" } ?? "Akku"
    }

    private func tool(_ symbol: String, _ title: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol).font(.system(size: 14)).foregroundStyle(Tone.inkSoft).frame(width: 30, height: 26).contentShape(.rect)
        }
        .help(title).accessibilityLabel(title)
    }

    /// Erst handeln, dann wechseln, damit der Bereich gleich im richtigen Zustand erscheint.
    private func show(_ screen: Screen, _ prepare: () -> Void) {
        model.settings.introDone = true
        prepare()
        model.screen = screen
        dismiss()
        openWindow(id: "main")
        NSApp.activate()
    }
}

extension Metric {
    var symbol: String {
        switch self {
        case .cpu: "cpu"
        case .memory: "memorychip"
        case .storage: "internaldrive"
        case .network: "arrow.up.arrow.down"
        case .battery: "battery.100percent"
        }
    }
}

/// Belegter RAM als Ring, daneben der eine große Knopf.
private struct MemoryHero: View {
    @Environment(AppModel.self) private var model
    let showApps: () -> Void

    var body: some View {
        let memory = model.memory, reading = model.monitor.memory, isRunning = memory.state == .running
        HStack(spacing: 18) {
            ZStack {
                Circle().stroke(.white.opacity(0.13), lineWidth: 9).padding(4.5)
                if isRunning { CoreMark(mood: .searching, size: 82, onDisc: false).transition(.scale(scale: 0.6).combined(with: .opacity)) }
                else {
                    MemoryRing(share: reading?.share ?? 0).padding(4.5)
                    VStack(spacing: 0) {
                        Text(reading?.share.asPercent ?? "–").font(.display(20)).monospacedDigit().foregroundStyle(Tone.ink)
                        Text("RAM").font(.system(size: 11, weight: .medium)).foregroundStyle(Tone.inkSoft)
                    }
                    .transition(.opacity)
                }
                if case .done(let report) = memory.state, report.isNoticeable { Ripple(size: 104) }
            }
            .frame(width: 104, height: 104)
            // Als Hintergrund, damit die Lichtpunkte den Ring nicht vergrößern.
            .background { if isRunning { Sparks(flow: .inward).frame(width: 150, height: 150).transition(.opacity) } }
            VStack(alignment: .leading, spacing: 10) {
                outcome(memory.state, reading).id("\(memory.state)").transition(Motion.arrive)
                if case .done(let report) = memory.state, report.wasUnderPressure || !report.isNoticeable {
                    Button("Apps beenden", action: showApps).buttonStyle(MainButtonStyle())
                } else {
                    Button("RAM bereinigen") { memory.clean() }.buttonStyle(MainButtonStyle()).disabled(isRunning)
                        .help("Räumt ungenutzten Speicher zusammen. Beendet keine Apps.")
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .frame(height: 118).animation(Motion.quick, value: memory.state)
    }

    @ViewBuilder private func outcome(_ state: MemoryModel.State, _ reading: MemoryReading?) -> some View {
        switch state {
        case .running: line("Läuft …", "Apps bleiben offen")
        case .done(let report) where report.wasUnderPressure: line("RAM ist knapp", "Hier hilft nur Beenden")
        case .done(let report) where report.isNoticeable:
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 6) {
                    Image(systemName: "checkmark.circle.fill").foregroundStyle(Tone.good)
                    CountUp(value: report.freed, format: { $0.asMemory }).font(.display(17)).foregroundStyle(Tone.ink)
                }
                Text("weniger belegt").font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
            }
        case .done: line("Schon aufgeräumt", "Mehr geht nur mit Beenden")
        case .failed: line("Nicht messbar", "Versuch es noch mal")
        case .idle: line(reading.map { "\($0.used.asMemory) belegt" } ?? "Wird gemessen", reading.map { "von \($0.total.asMemory)" } ?? " ")
        }
    }

    private func line(_ title: String, _ text: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title).font(.system(size: 14, weight: .semibold)).monospacedDigit().foregroundStyle(Tone.ink)
            Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
        }
        .lineLimit(1).minimumScaleFactor(0.85)
    }
}

/// Eigene Ansicht, damit nur der Ring neu gezeichnet wird.
private struct MemoryRing: View {
    let share: Double
    @State private var shown = 0.0
    var body: some View {
        Circle().trim(from: 0, to: max(0.01, min(1, shown)))
            .stroke(share > 0.9 ? AnyShapeStyle(Tone.alert) : AnyShapeStyle(Brand.orbit), style: StrokeStyle(lineWidth: 9, lineCap: .round))
            .rotationEffect(.degrees(-90))
            .onAppear { withAnimation(Motion.isReduced ? nil : .spring(duration: 0.8, bounce: 0.2)) { shown = share } }
            .onChange(of: share) { old, new in
                // Kleine Schwankungen kosten keine Animation.
                withAnimation(Motion.isReduced || abs(new - shown) < 0.01 ? nil : .spring(duration: old == 0 ? 0.8 : 0.6, bounce: 0.2)) { shown = new }
            }
    }
}

struct Reading: View {
    let symbol: String
    let title: String
    let value: String?
    var unit: String?
    var body: some View {
        VStack(spacing: 3) {
            Image(systemName: symbol).font(.system(size: 13)).foregroundStyle(Tone.accent).frame(height: 16)
            Text(value ?? "–").font(.system(size: 12, weight: .semibold)).monospacedDigit().foregroundStyle(value == nil ? Tone.inkSoft : Tone.ink)
                .lineLimit(1).fixedSize()
            if let unit { Text(unit).font(.system(size: 10)).foregroundStyle(Tone.inkSoft).padding(.top, -3) }
            Text(title).font(.system(size: 10)).foregroundStyle(Tone.inkSoft)
        }
        .padding(.horizontal, 2).frame(maxWidth: .infinity).contentShape(.rect).accessibilityElement(children: .combine)
    }
}

private struct PanelTile: View {
    let symbol: String
    let title: String
    var detail: String?
    let action: () -> Void
    @State private var isHovered = false
    var body: some View {
        Button(action: action) {
            HStack(spacing: 9) {
                Image(systemName: symbol).font(.system(size: 15, weight: .medium)).foregroundStyle(isHovered ? .white : Tone.accent)
                    .symbolEffect(.bounce, options: .speed(1.4), value: isHovered && !Motion.isReduced)
                    .frame(width: 32, height: 32).background(isHovered ? AnyShapeStyle(Brand.action) : AnyShapeStyle(.white.opacity(0.08)), in: .circle)
                VStack(alignment: .leading, spacing: 1) {
                    Text(title).font(.system(size: 12, weight: .semibold)).foregroundStyle(Tone.ink)
                    if let detail { Text(detail).font(.system(size: 11)).monospacedDigit().foregroundStyle(Tone.inkSoft) }
                }
                .lineLimit(1).minimumScaleFactor(0.85)
                Spacer(minLength: 0)
            }
            .padding(8).frame(maxWidth: .infinity, minHeight: 48).background(.white.opacity(isHovered ? 0.12 : 0.06), in: .rect(cornerRadius: 14)).contentShape(.rect)
        }
        .buttonStyle(PressStyle()).onHover { isHovered = $0 }.animation(Motion.quick, value: isHovered)
        .accessibilityLabel([title, detail].compactMap { $0 }.joined(separator: ", "))
    }
}

/// Kopf einer Unterseite im Menüleisten-Fenster.
struct PanelHeader<Trailing: View>: View {
    let title: String
    let back: () -> Void
    @ViewBuilder var trailing: Trailing
    var body: some View {
        HStack(spacing: 8) {
            Button(action: back) { Image(systemName: "chevron.left").font(.system(size: 13, weight: .semibold)).frame(width: 28, height: 28).background(.white.opacity(0.08), in: .circle).contentShape(.circle) }
                .buttonStyle(PressStyle()).foregroundStyle(Tone.ink).accessibilityLabel("Zurück")
            Text(title).font(.display(14)).foregroundStyle(Tone.ink)
            Spacer()
            trailing
        }
    }
}
extension PanelHeader where Trailing == EmptyView {
    init(title: String, back: @escaping () -> Void) { self.init(title: title, back: back) { EmptyView() } }
}

/// Größte Programme zuerst. Beendet wird nur nach zwei Klicks und immer höflich.
struct AppMemoryList: View {
    @Environment(AppModel.self) private var model
    let back: () -> Void

    var body: some View {
        let memory = model.memory, most = max(1, memory.apps.first?.bytes ?? 1)
        VStack(alignment: .leading, spacing: 10) {
            PanelHeader(title: "Apps im RAM", back: back) {
                if let freed = memory.freedByQuitting {
                    Text(freed >= 50_000_000 ? "\(freed.asMemory) frei" : "Kaum Unterschied").font(.system(size: 12, weight: .semibold)).foregroundStyle(Tone.good).transition(Motion.arrive)
                }
            }
            if memory.apps.isEmpty { ProgressView().controlSize(.small).frame(maxWidth: .infinity, minHeight: 120) }
            ForEach(Array(memory.apps.enumerated()), id: \.element.id) { index, app in
                row(app, share: Double(app.bytes) / Double(most)).arrives(index).transition(.asymmetric(insertion: .opacity, removal: .move(edge: .trailing).combined(with: .opacity)))
            }
            Text("Ungesichertes? Die App fragt vorher nach.").font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
        }
        .animation(Motion.quick, value: memory.quitting).animation(Motion.quick, value: memory.freedByQuitting)
        .task { while !Task.isCancelled { await memory.loadApps(); try? await Task.sleep(for: .seconds(4)) } }
    }

    private func row(_ app: MemoryApp, share: Double) -> some View {
        let memory = model.memory, state = memory.quitting[app.id]
        return HStack(spacing: 10) {
            Image(nsImage: FileIcon.of(app.path)).resizable().frame(width: 28, height: 28).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 4) {
                HStack {
                    Text(state == .stillOpen ? "\(app.name) wartet auf dich" : app.name).lineLimit(1).truncationMode(.tail)
                    Spacer(minLength: 4)
                    if state == nil { Text(app.bytes.asMemory).monospacedDigit().foregroundStyle(Tone.inkSoft) }
                }
                .font(.system(size: 12, weight: .medium)).foregroundStyle(state == .stillOpen ? Tone.caution : Tone.ink)
                if state == nil { ShareBar(share: share, color: AnyShapeStyle(Brand.orbit)) }
            }
            switch state {
            case nil, .stillOpen?:
                Button { memory.ask(app) } label: { Image(systemName: "xmark").font(.system(size: 11, weight: .bold)).frame(width: 26, height: 26).background(.white.opacity(0.08), in: .circle).contentShape(.circle) }
                    .buttonStyle(PressStyle()).foregroundStyle(Tone.ink).help("\(app.name) beenden").accessibilityLabel("\(app.name) beenden")
            case .asking?:
                Button("Nein") { memory.keep(app) }.buttonStyle(SideButtonStyle())
                Button("Beenden") { memory.quit(app) }.buttonStyle(MainButtonStyle(isRemoval: true))
            case .waiting?: ProgressView().controlSize(.small).frame(width: 26)
            }
        }
        .frame(minHeight: 34)
    }
}

/// Meldet, ob das Fenster wirklich zu sehen ist. SwiftUI behält den Inhalt auch geschlossen im Speicher.
private struct WindowVisibility: NSViewRepresentable {
    let changed: (Bool) -> Void
    func makeNSView(context: Context) -> Probe { Probe(changed: changed) }
    func updateNSView(_ view: Probe, context: Context) { view.changed = changed }

    final class Probe: NSView {
        var changed: (Bool) -> Void
        private var last = false
        init(changed: @escaping (Bool) -> Void) { self.changed = changed; super.init(frame: .zero) }
        required init?(coder: NSCoder) { nil }

        override func viewDidMoveToWindow() {
            NotificationCenter.default.removeObserver(self)
            if let window {
                NotificationCenter.default.addObserver(self, selector: #selector(check), name: NSWindow.didChangeOcclusionStateNotification, object: window)
            }
            check()
        }
        @objc private func check() {
            let visible = window?.occlusionState.contains(.visible) ?? false
            guard visible != last else { return }
            last = visible
            // Nicht mitten im Aufbau der Ansicht Zustände ändern.
            DispatchQueue.main.async { [changed] in changed(visible) }
        }
    }
}
