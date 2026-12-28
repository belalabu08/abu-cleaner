import QuickLook
import SwiftUI

@main
struct AbuCleanerApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    private let model: AppModel

    init() {
        // Nur in iCloud liegende Dateien dürfen durch einen Scan nie heruntergeladen werden:
        // IOPOL_TYPE_VFS_MATERIALIZE_DATALESS_FILES, IOPOL_SCOPE_PROCESS, …_OFF
        setiopolicy_np(3, 0, 1)
        model = .shared
    }

    var body: some Scene {
        @Bindable var settings = model.settings
        Window("Abu Cleaner", id: "main") {
            RootView().environment(model)
                .frame(minWidth: 1000, minHeight: 660)
                .tint(Tone.accent)
                .environment(\.locale, Language.current.locale)
        }
        .windowStyle(.hiddenTitleBar)
        .defaultSize(width: 1140, height: 760)
        .commands {
            CommandGroup(replacing: .newItem) {}
            CommandGroup(replacing: .appSettings) {
                Button(L("Settings…", "Einstellungen …")) { model.showsSettings = true }.keyboardShortcut(",")
            }
            CommandMenu(L("Go", "Bereiche")) {
                ForEach(Array(Screen.allCases.enumerated()), id: \.element) { index, screen in
                    Button(screen.title) { model.screen = screen }
                        .keyboardShortcut(KeyEquivalent(Character("\(index + 1)")), modifiers: .command)
                }
                Divider()
                ForEach(CleanMode.allCases) { mode in
                    Button(L("\(mode.title) clean", "\(mode.title) bereinigen")) { model.guide.start(mode); model.screen = .guide }.disabled(model.guide.isBusy)
                }
                Button(L("Scan Mac", "Mac untersuchen")) { model.screen = .overview; model.analyze() }
                    .keyboardShortcut("u").disabled(model.isAnalyzing)
            }
        }

        MenuBarExtra(isInserted: $settings.showsMenuBar) {
            MenuPanel().environment(model).environment(\.locale, Language.current.locale).tint(Tone.accent)
        } label: {
            MenuBarLabel()
        }
        .menuBarExtraStyle(.window)
    }
}

struct RootView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.openWindow) private var openWindow
    @State private var isDropping = false
    @State private var light = LightState.make()
    /// Folgeschritt, der erst nach dem Schließen des Blatts erscheinen darf.
    @State private var afterInspect: (() -> Void)?

    /// Der laufende Halt des Rundgangs. Er zeigt schon die echte Seitenleiste.
    private var stop: TourStop? { model.settings.introDone ? nil : IntroSteps.stop(model.settings.introStep) }
    private var hasSidebar: Bool { model.settings.introDone || stop != nil }

    var body: some View {
        @Bindable var model = model
        Group {
            if model.settings.introDone { main.transition(.opacity) }
            else if let stop { TourView(stop: stop).transition(.opacity) }
            else { IntroView().transition(.opacity) }
        }
        .animation(Motion.quick, value: hasSidebar)
        .background { if let light { LightField(state: light) } else { Backdrop() } }
        .coordinateSpace(.lightRoom)
        .environment(\.light, light)
        .ignoresSafeArea(edges: .top)
        .onChange(of: hasSidebar, initial: true) { _, has in light?.edge = has ? Sidebar.width - 12 : IntroView.nightWidth }
        .sheet(isPresented: Binding(
            get: { if case .none = model.flow { false } else { true } },
            set: { if !$0 { model.closeFlow() } })) { RemovalSheet().environment(model) }
        .sheet(isPresented: $model.showsSettings) { SettingsSheet().environment(model) }
        .sheet(isPresented: Binding(get: { !model.inspected.isEmpty }, set: { if !$0 { model.inspected = [] } }),
               onDismiss: { afterInspect?(); afterInspect = nil }) {
            InspectSheet(urls: model.inspected) { next in
                afterInspect = next
                model.inspected = []
            }
            .environment(model)
        }
        .alert("Abu Cleaner", isPresented: Binding(get: { model.alert != nil }, set: { if !$0 { model.alert = nil } })) {
            Button("OK") {}
        } message: { Text(model.alert ?? "") }
        .quickLookPreview($model.preview)
        .onAppear { SystemBridge.openWindow = { openWindow(id: "main") } }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            model.refreshEnvironment()
        }
    }

    private var main: some View {
        HStack(spacing: 0) {
            Sidebar()
            ZStack {
                switch model.screen {
                case .overview: OverviewScreen().place("bereich", "overview")
                case .guide, .cleanup: CleanScreen()
                case .storage: StorageScreen().place("bereich", "storage")
                case .duplicates: DuplicatesScreen().place("bereich", "duplicates")
                case .cloud: CloudScreen().place("bereich", "cloud")
                case .apps: AppsScreen().place("bereich", "apps")
                case .care: CareScreen().place("bereich", "care")
                case .history: HistoryScreen().place("bereich", "history")
                }
            }
            .transition(Motion.dawn)
            .animation(Motion.quick, value: model.screen)
            .onChange(of: model.screen, initial: true) { light?.enter("bereich", model.screen.rawValue) }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .opacity(isDropping ? 0 : 1)
        .overlay {
            if isDropping {
                VStack(spacing: 14) {
                    Stage(mood: .searching, size: 150, onDisc: false).padding(.bottom, 20)
                    Text(L("Drop to inspect", "Loslassen")).font(.display(20)).foregroundStyle(Tone.ink)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity).nightStage().padding(.leading, Sidebar.width + 32).padding(.trailing, 32).padding(.top, 48).padding(.bottom, 28).transition(.opacity)
            }
        }
        .animation(Motion.quick, value: isDropping)
        .dropDestination(for: URL.self) { urls, _ in
            model.inspect(urls)
            return !urls.isEmpty
        } isTargeted: { isDropping = $0 }
    }
}
