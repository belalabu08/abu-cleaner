import AppKit
import Observation
import SwiftUI

enum Look: String, Choice {
    // Die Werte stehen in gespeicherten Einstellungen und bleiben deshalb deutsch.
    case system = "Wie macOS", light = "Hell", dark = "Dunkel"
    var title: String { switch self { case .system: L("Same as macOS", "Wie macOS"); case .light: L("Light", "Hell"); case .dark: L("Dark", "Dunkel") } }
}

extension Language: Choice {
    /// Jede Sprache heißt in der Auswahl so, wie sie sich selbst nennt.
    var title: String { name }
}

/// Bewusst wenige Schalter. Im Demo-Modus gelten sie nur bis zum Beenden.
@Observable @MainActor
final class AppSettings {
    private let store: UserDefaults
    private let isDemo: Bool
    var showsMenuBar: Bool { didSet { store.set(showsMenuBar, forKey: "menueleiste") } }
    var notifies: Bool { didSet { store.set(notifies, forKey: "mitteilungen") } }
    var simpleMode: Bool { didSet { store.set(simpleMode, forKey: "einfach") } }
    var look: Look { didSet { store.set(look.rawValue, forKey: "erscheinungsbild"); applyLook() } }
    var introDone: Bool { didSet { store.set(introDone, forKey: "einfuehrungFertig") } }
    /// Beim ersten Start Englisch, unabhängig von der Sprache des Macs. Alle Fenster wechseln sofort.
    var language: Language {
        didSet {
            guard language != oldValue else { return }
            store.set(language.rawValue, forKey: Language.key)
            Language.current = language
            SystemBridge.languageChanged(isDemo: isDemo)
        }
    }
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
        self.isDemo = isDemo
        // „--sprache de“ stellt die Demo für Prüfungen und Bilder gleich in einer Sprache dar.
        let wanted = CommandLine.arguments.firstIndex(of: "--sprache").flatMap { CommandLine.arguments.dropFirst($0 + 1).first }.flatMap(Language.init)
        let chosen = (isDemo ? wanted : nil) ?? Language.saved(in: store)
        language = chosen
        Language.current = chosen
        SystemBridge.useSystemTexts(chosen)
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

struct LanguagePicker: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var settings = model.settings
        HStack(spacing: 16) {
            Image(systemName: "globe").font(.system(size: 15)).foregroundStyle(Tone.accent).frame(width: 24).accessibilityHidden(true)
            Text(L("Language", "Sprache")).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
            Spacer(minLength: 0)
            TabPicker(selection: $settings.language)
        }
        .padding(.horizontal, 16).padding(.vertical, 11).card()
    }
}

struct LookPicker: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var settings = model.settings
        HStack(spacing: 16) {
            Image(systemName: "circle.lefthalf.filled").font(.system(size: 15)).foregroundStyle(Tone.accent).frame(width: 24).accessibilityHidden(true)
            Text(L("Appearance", "Aussehen")).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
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
            row("menubar.rectangle", L("Menu bar icon", "Symbol in der Menüleiste"), nil, $settings.showsMenuBar)
            RowDivider()
            row("bell", L("Notify me when done", "Mitteilung, wenn fertig"), nil,
                Binding(get: { settings.notifies }, set: { on in
                    if on { SystemBridge.requestNotifications(model) } else { settings.notifies = false }
                }))
            RowDivider()
            row("sparkle", L("Simple mode", "Einfacher Modus"), L("Just the essentials", "Nur das Wichtigste"), $settings.simpleMode)
        }
        .card()
    }

    private func row(_ symbol: String, _ title: String, _ text: String?, _ value: Binding<Bool>) -> some View {
        Toggle(isOn: value) {
            HStack(spacing: 16) {
                Image(systemName: symbol).font(.system(size: 15)).foregroundStyle(Tone.accent).frame(width: 24).accessibilityHidden(true)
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
