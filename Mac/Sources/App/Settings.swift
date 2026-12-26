import AppKit
import Observation
import SwiftUI

enum Look: String, CaseIterable {
    case system = "Wie macOS", light = "Hell", dark = "Dunkel"
}

/// Bewusst wenige Schalter. Im Demo-Modus gelten sie nur bis zum Beenden.
@Observable @MainActor
final class AppSettings {
    private let store: UserDefaults
    var showsMenuBar: Bool { didSet { store.set(showsMenuBar, forKey: "menueleiste") } }
    var notifies: Bool { didSet { store.set(notifies, forKey: "mitteilungen") } }
    var simpleMode: Bool { didSet { store.set(simpleMode, forKey: "einfach") } }
    var look: Look { didSet { store.set(look.rawValue, forKey: "erscheinungsbild"); applyLook() } }
    var introDone: Bool { didSet { store.set(introDone, forKey: "einfuehrungFertig") } }
    /// Bleibt erhalten, weil macOS die App nach der Freigabe oft neu startet.
    var introStep: Int { didSet { store.set(introStep, forKey: "einfuehrungSchritt") } }

    init(isDemo: Bool) {
        // „--einstellungen Name“ behält die Demo-Einstellungen über einen Neustart, um den ersten und zweiten Start zu prüfen.
        let kept = CommandLine.arguments.firstIndex(of: "--einstellungen").flatMap { CommandLine.arguments.dropFirst($0 + 1).first }
        let demoName = "app.abucleaner.demo" + (kept.map { ".\($0)" } ?? "")
        store = isDemo ? UserDefaults(suiteName: demoName) ?? .standard : .standard
        if isDemo, kept == nil {
            store.removePersistentDomain(forName: demoName)
            store.set(!CommandLine.arguments.contains("--einfuehrung"), forKey: "einfuehrungFertig")
        }
        store.register(defaults: ["menueleiste": true])
        showsMenuBar = store.bool(forKey: "menueleiste")
        notifies = store.bool(forKey: "mitteilungen")
        simpleMode = store.bool(forKey: "einfach")
        look = store.string(forKey: "erscheinungsbild").flatMap(Look.init) ?? .system
        introDone = store.bool(forKey: "einfuehrungFertig")
        introStep = store.integer(forKey: "einfuehrungSchritt")
    }

    /// Gilt nur für Abu Cleaner. Ohne eigene Vorgabe folgt die App macOS.
    func applyLook() {
        NSApplication.shared.appearance = switch look {
        case .system: nil
        case .light: NSAppearance(named: .aqua)
        case .dark: NSAppearance(named: .darkAqua)
        }
    }
}

struct LookPicker: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var settings = model.settings
        HStack(spacing: 16) {
            Image(systemName: "circle.lefthalf.filled").font(.system(size: 15)).foregroundStyle(Tone.accent).frame(width: 24)
            Text("Aussehen").font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
            Spacer(minLength: 0)
            TabPicker(selection: $settings.look)
        }
        .padding(.horizontal, 16).padding(.vertical, 11).card()
    }
}

/// Die drei Wünsche, in der Einführung und in den Einstellungen gleich.
struct PreferenceToggles: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var settings = model.settings
        VStack(spacing: 0) {
            row("menubar.rectangle", "Symbol in der Menüleiste", nil, $settings.showsMenuBar)
            RowDivider()
            row("bell", "Mitteilung, wenn fertig", nil,
                Binding(get: { settings.notifies }, set: { on in
                    if on { SystemBridge.requestNotifications(model) } else { settings.notifies = false }
                }))
            RowDivider()
            row("sparkle", "Einfacher Modus", "Nur das Wichtigste", $settings.simpleMode)
        }
        .card()
    }

    private func row(_ symbol: String, _ title: String, _ text: String?, _ value: Binding<Bool>) -> some View {
        Toggle(isOn: value) {
            HStack(spacing: 16) {
                Image(systemName: symbol).font(.system(size: 15)).foregroundStyle(Tone.accent).frame(width: 24)
                    .symbolEffect(.bounce, value: value.wrappedValue && !Motion.isReduced)
                VStack(alignment: .leading, spacing: 2) {
                    Text(title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                    if let text { Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft) }
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .toggleStyle(.switch).controlSize(.small)
        .padding(.horizontal, 16).padding(.vertical, 11)
    }
}
