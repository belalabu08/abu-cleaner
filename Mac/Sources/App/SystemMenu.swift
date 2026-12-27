import AppKit

/// macOS lädt die Menüleiste nur beim Start in einer Sprache, und SwiftUI setzt die Titel eigener Punkte danach nicht mehr neu.
/// Damit beim Umschalten alles sofort mitzieht, stehen die Titel von macOS hier noch einmal in beiden Sprachen.
@MainActor
enum SystemMenu {
    private static let titles: [Phrase] = [
        P("About Abu Cleaner", "Über „Abu Cleaner“"), P("Services", "Dienste"), P("Hide Abu Cleaner", "„Abu Cleaner“ ausblenden"),
        P("Hide Others", "Andere ausblenden"), P("Show All", "Alle einblenden"), P("Quit Abu Cleaner", "„Abu Cleaner“ beenden"),
        P("Edit", "Bearbeiten"), P("Undo", "Widerrufen"), P("Redo", "Wiederholen"), P("Cut", "Ausschneiden"), P("Copy", "Kopieren"),
        P("Paste", "Einsetzen"), P("Delete", "Löschen"), P("Select All", "Alles auswählen"),
        P("Writing Tools", "Schreibtools"), P("Show Writing Tools", "Schreibtools anzeigen"), P("Proofread", "Korrekturlesen"), P("Rewrite", "Umformulieren"),
        P("Make Friendly", "Freundlich formulieren"), P("Make Professional", "Sachlich formulieren"), P("Make Concise", "Kompakt formulieren"),
        P("Summarize", "Zusammenfassen"), P("Create Key Points", "Hauptpunkte erstellen"), P("Make List", "Liste erstellen"), P("Make Table", "Tabelle erstellen"),
        P("Compose…", "Verfassen …"), P("AutoFill", "Automatisch ausfüllen"), P("Contact…", "Kontakt …"), P("Passwords…", "Passwörter …"),
        P("Credit Card…", "Kreditkarte …"), P("Start Dictation…", "Diktat starten …"), P("Emoji & Symbols", "Emoji & Symbole"),
        P("View", "Darstellung"), P("Enter Full Screen", "Vollbildmodus"), P("Exit Full Screen", "Vollbildmodus beenden"), P("Toggle Sidebar", "Seitenleiste ein-/ausblenden"),
        P("Window", "Fenster"), P("Close", "Schließen"), P("Minimize", "Im Dock ablegen"), P("Zoom", "Zoomen"), P("Fill", "Füllen"), P("Center", "Zentrieren"),
        P("Bring All to Front", "Alle nach vorne bringen"), P("Help", "Hilfe"), P("Abu Cleaner Help", "Abu Cleaner-Hilfe"),
        P("Settings…", "Einstellungen …"), P("Go", "Bereiche"), P("Scan Mac", "Mac untersuchen"),
    ] + Screen.allCases.map { screen in P(screen.title, screen.title) }
      + CleanMode.allCases.map { mode in P("\(mode.title) clean", "\(mode.title) bereinigen") }

    /// SwiftUI baut Menüs gelegentlich neu. Vor jedem Aufklappen wird deshalb noch einmal nachgesehen.
    static func start() { NotificationCenter.default.addObserver(watcher, selector: #selector(Watcher.opened), name: NSMenu.didBeginTrackingNotification, object: nil) }

    private static let watcher = Watcher()
    private final class Watcher: NSObject {
        @MainActor @objc func opened(_ note: Notification) {
            if let menu = note.object as? NSMenu, menu === NSApp.mainMenu || menu.supermenu != nil { translate(menu) }
        }
    }

    static func languageChanged() { DispatchQueue.main.async { if let menu = NSApp.mainMenu { translate(menu) } } }

    private static func translate(_ menu: NSMenu) {
        for item in menu.items {
            if let title = titles.first(where: { $0.english == item.title || $0.german == item.title })?.text, title != item.title { item.title = title; item.submenu?.title = title }
            if let submenu = item.submenu { translate(submenu) }
        }
    }
}
