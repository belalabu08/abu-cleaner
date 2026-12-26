import AppKit
import CoreSpotlight
import SwiftUI
import UserNotifications
import WidgetKit

/// Adressen wie `abucleaner://untersuchen` für Kurzbefehle, Spotlight und Widget.
/// Sie öffnen Bereiche oder starten eine Suche. Entfernen lässt sich darüber nichts.
enum Shortcut: String, CaseIterable {
    case uebersicht, untersuchen, speicher, grosse, aufraeumen, doppeltes, fotos, programme, autostart, papierkorb, verlauf

    var title: String {
        switch self {
        case .uebersicht: "Abu Cleaner öffnen"
        case .untersuchen: "Mac untersuchen"
        case .speicher: "Speicherplatz ansehen"
        case .grosse: "Große Dateien finden"
        case .aufraeumen: "Mac aufräumen"
        case .doppeltes: "Doppelte Dateien finden"
        case .fotos: "Ähnliche Fotos finden"
        case .programme: "Programm deinstallieren"
        case .autostart: "Autostart verwalten"
        case .papierkorb: "Papierkorb ansehen und leeren"
        case .verlauf: "Aufgeräumtes zurücklegen"
        }
    }

    var keywords: [String] {
        ["Abu Cleaner", "Speicher", "Speicherplatz", "aufräumen", "Mac", "Wartung"] + title.components(separatedBy: " ")
    }

    @MainActor func run(_ model: AppModel) {
        switch self {
        case .uebersicht: model.screen = .overview
        case .untersuchen: model.screen = .overview; model.analyze()
        case .speicher: model.storageTab = .folders; model.screen = .storage
        case .grosse: model.storageTab = .large; model.screen = .storage
        case .aufraeumen: model.screen = .cleanup
        case .doppeltes: model.duplicateTab = .exact; model.screen = .duplicates
        case .fotos: model.duplicateTab = .photos; model.screen = .duplicates
        case .programme: model.appsTab = .installed; model.screen = .apps
        case .autostart: model.appsTab = .startup; model.screen = .apps
        case .papierkorb: model.screen = .care
        case .verlauf: model.historyTab = .cleaned; model.screen = .history
        }
    }
}

@MainActor
enum SystemBridge {
    static var openWindow: (() -> Void)?

    static func showWindow() {
        openWindow?()
        NSApp.activate()
    }

    // MARK: Mitteilungen

    /// Fragt erst, wenn jemand den Schalter wirklich einschaltet.
    static func requestNotifications(_ model: AppModel) {
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert]) { granted, _ in
            Task { @MainActor in
                model.settings.notifies = granted
                if !granted { model.alert = "macOS erlaubt Abu Cleaner keine Mitteilungen. Du kannst das unter Systemeinstellungen > Mitteilungen > Abu Cleaner ändern." }
            }
        }
    }

    static func analysisFinished(_ model: AppModel) {
        WidgetCenter.shared.reloadAllTimelines()
        guard model.settings.notifies, !NSApp.isActive else { return }
        let content = UNMutableNotificationContent()
        content.title = "Untersuchung fertig"
        let count = model.suggestions.count
        content.body = "\(model.volume?.available.asSize ?? "") frei. " + (count == 0 ? "Gerade gibt es nichts zu tun." : count.counted("Vorschlag wartet", "Vorschläge warten") + " auf dich.")
        UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: "untersuchung", content: content, trigger: nil))
    }

    // MARK: Spotlight

    static func indexActions() {
        let items = Shortcut.allCases.map { shortcut in
            let attributes = CSSearchableItemAttributeSet(contentType: .content)
            attributes.title = shortcut.title
            attributes.contentDescription = "Aktion in Abu Cleaner"
            attributes.keywords = shortcut.keywords
            return CSSearchableItem(uniqueIdentifier: shortcut.rawValue, domainIdentifier: "aktionen", attributeSet: attributes)
        }
        items.forEach { $0.expirationDate = .distantFuture }
        CSSearchableIndex.default().indexSearchableItems(items)
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, UNUserNotificationCenterDelegate {
    private var model: AppModel { .shared }

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.servicesProvider = self
        model.settings.applyLook()
        guard !model.places.isDemo else { return }
        UNUserNotificationCenter.current().delegate = self
        NSUpdateDynamicServices()
        SystemBridge.indexActions()
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { !model.settings.showsMenuBar }

    func application(_ application: NSApplication, open urls: [URL]) {
        for url in urls where url.scheme == "abucleaner" { Shortcut(rawValue: url.host() ?? "")?.run(model) }
        model.inspect(urls)
        SystemBridge.showWindow()
    }

    func application(_ application: NSApplication, continue activity: NSUserActivity,
                     restorationHandler: @escaping ([any NSUserActivityRestoring]) -> Void) -> Bool {
        guard activity.activityType == CSSearchableItemActionType,
              let id = activity.userInfo?[CSSearchableItemActivityIdentifier] as? String, let shortcut = Shortcut(rawValue: id) else { return false }
        shortcut.run(model)
        SystemBridge.showWindow()
        return true
    }

    // MARK: Finder-Dienste

    @objc func inspectFiles(_ pasteboard: NSPasteboard, userData: String, error: AutoreleasingUnsafeMutablePointer<NSString>) {
        guard let urls = pasteboard.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL], !urls.isEmpty else {
            error.pointee = "Es wurden keine Dateien übergeben."
            return
        }
        model.inspect(urls)
        SystemBridge.showWindow()
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse) async {
        await MainActor.run {
            AppModel.shared.screen = .overview
            SystemBridge.showWindow()
        }
    }
}
