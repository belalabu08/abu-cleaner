import SwiftUI

/// Rahmen der Einführung beim ersten Start: Begrüßung, danach der Rundgang (`TourView`), dann Zugriff und drei Wünsche.
struct IntroView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.light) private var light
    static let nightWidth: CGFloat = 380

    var body: some View {
        let step = min(model.settings.introStep, IntroSteps.last)
        HStack(spacing: 0) {
            VStack(spacing: 34) {
                Spacer()
                Stage(mood: step == IntroSteps.last ? .content : step == IntroSteps.access ? .searching : .awake, size: 200, onDisc: false).padding(.bottom, 30)
                Text("Abu Cleaner").font(.display(26)).foregroundStyle(.white)
                Spacer()
            }
            .frame(width: Self.nightWidth - 20).frame(maxHeight: .infinity)
            .background { if light == nil { NightSky() } }
            VStack(alignment: .leading, spacing: 0) {
                GeometryReader { area in ScrollView {
                    Group {
                        switch step {
                        case 0: welcome
                        case IntroSteps.access: access
                        default: wishes
                        }
                    }
                    .transition(Motion.arrive)
                    .frame(maxWidth: .infinity, minHeight: area.size.height, alignment: .leading)
                }
                .scrollBounceBehavior(.basedOnSize) }
                .padding(.top, 40)
                HStack(spacing: 10) {
                    IntroProgress(step: step)
                    Spacer()
                    if step > 0 { Button("Zurück") { model.settings.introStep = step - 1 }.buttonStyle(SideButtonStyle()) }
                    switch step {
                    case 0:
                        Button("Überspringen") { model.settings.introStep = IntroSteps.access }.buttonStyle(SideButtonStyle())
                        Button("Rundgang starten") { model.settings.introStep = 1 }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction)
                    case IntroSteps.access:
                        if model.hasFullAccess {
                            Button("Weiter") { model.settings.introStep = IntroSteps.last }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction)
                        } else {
                            Button("Später") { model.settings.introStep = IntroSteps.last }.buttonStyle(SideButtonStyle())
                        }
                    default:
                        Button("Nur öffnen") { finish(analyze: false) }.buttonStyle(SideButtonStyle())
                        Button("Mac untersuchen") { finish(analyze: true) }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction)
                    }
                }
                .padding(.vertical, 24)
            }
            .padding(.leading, 84).padding(.trailing, 48)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .animation(Motion.quick, value: step)
    }

    private func finish(analyze: Bool) {
        model.settings.introDone = true
        model.settings.introStep = 0
        model.screen = .overview
        if analyze { model.analyze() }
    }

    private func heading(_ title: String, _ text: String?) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title).font(.display(25)).foregroundStyle(Tone.ink).accessibilityAddTraits(.isHeader)
            if let text { Text(text).font(.system(size: 14)).foregroundStyle(Tone.inkSoft) }
        }
        .fixedSize(horizontal: false, vertical: true).arrives()
    }

    private var welcome: some View {
        VStack(alignment: .leading, spacing: 26) {
            heading("Mehr Platz auf deinem Mac", nil)
            VStack(alignment: .leading, spacing: 18) {
                promise(1, "eye", "Du bestätigst alles")
                promise(2, "arrow.uturn.backward", "Zurückholen aus dem Papierkorb")
                promise(3, "lock", "Deine Daten bleiben auf dem Mac")
            }
        }
    }

    private func promise(_ index: Int, _ symbol: String, _ title: String) -> some View {
        HStack(spacing: 16) {
            Image(systemName: symbol).font(.system(size: 17, weight: .medium)).foregroundStyle(.white).frame(width: 44, height: 44).background(Brand.action, in: .circle)
            Text(title).font(.system(size: 15, weight: .semibold)).foregroundStyle(Tone.ink)
        }
        .arrives(index)
    }

    private var access: some View {
        VStack(alignment: .leading, spacing: 20) {
            heading("Zugriff erlauben", "macOS schützt deine Ordner. Nur du kannst sie freigeben.")
            AccessGuide().arrives(1)
        }
    }

    private var wishes: some View {
        VStack(alignment: .leading, spacing: 20) {
            heading("Fast fertig", nil)
            PreferenceToggles().arrives(1)
        }
    }
}

/// Anleitung für den Festplattenvollzugriff mit laufend geprüftem Status. Auch in den Einstellungen sichtbar.
struct AccessGuide: View {
    @Environment(AppModel.self) private var model

    private var isInApplications: Bool {
        let path = Bundle.main.bundlePath
        return path.hasPrefix("/Applications/") || path.hasPrefix(NSHomeDirectory() + "/Applications/")
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            if model.hasFullAccess {
                Notice(symbol: "checkmark.circle.fill", text: "Zugriff erlaubt")
            } else {
                if !isInApplications {
                    Notice(symbol: "exclamationmark.circle", tint: Tone.caution,
                           text: "Zieh Abu Cleaner zuerst in „Programme“ und öffne es dort.") {
                        Button("Im Finder zeigen") { model.reveal(Bundle.main.bundleURL) }.buttonStyle(SideButtonStyle())
                    }
                }
                VStack(spacing: 0) {
                    step(1, "Festplattenvollzugriff", nil) {
                        Button("Öffnen") { model.openSettings(Self.address) }.buttonStyle(MainButtonStyle())
                    }
                    RowDivider()
                    step(2, "Abu Cleaner einschalten", "Fehlt es? Symbol in die Liste ziehen. Schon an? Erst mit „–“ entfernen.") {
                        Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 52, height: 52)
                            .onDrag { NSItemProvider(contentsOf: Bundle.main.bundleURL) ?? NSItemProvider() }
                            .help("In die Liste der Systemeinstellungen ziehen")
                            .accessibilityLabel("Abu Cleaner-Symbol zum Ziehen in die Liste")
                    }
                    RowDivider()
                    step(3, "Neu starten", "Es geht hier weiter.") {
                        Button("Neu starten") { Self.relaunch() }.buttonStyle(SideButtonStyle())
                    }
                }
                .card()
                Text("Geht auch ohne. Dann fehlen Mail, Fotos und Papierkorb.")
                    .font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
            }
        }
        .task {
            while !Task.isCancelled, !model.hasFullAccess {
                try? await Task.sleep(for: .seconds(1.5))
                model.refreshEnvironment()
            }
        }
    }

    static let address = "x-apple.systempreferences:com.apple.preference.security?Privacy_AllFiles"

    static func relaunch() {
        let configuration = NSWorkspace.OpenConfiguration()
        configuration.createsNewApplicationInstance = true
        configuration.arguments = Array(CommandLine.arguments.dropFirst())
        NSWorkspace.shared.openApplication(at: Bundle.main.bundleURL, configuration: configuration) { app, _ in
            guard app != nil else { return }
            Task { @MainActor in NSApp.terminate(nil) }
        }
    }

    private func step<Trailing: View>(_ number: Int, _ title: String, _ text: String?, @ViewBuilder _ trailing: () -> Trailing) -> some View {
        HStack(alignment: .center, spacing: 14) {
            Text("\(number)").font(.display(18)).foregroundStyle(Tone.accent).frame(width: 22)
            VStack(alignment: .leading, spacing: 3) {
                Text(title).font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
                if let text { Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true) }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            trailing()
        }
        .padding(16)
    }
}
