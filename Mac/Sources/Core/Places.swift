import Foundation

/// Alle Orte, mit denen die App arbeitet. Im Demo-Modus zeigen sie auf einen
/// künstlichen Ordner, sodass echte Dateien nie berührt werden.
struct Places: Sendable {
    let home: URL
    let applicationFolders: [URL]
    /// Ordner für temporäre Dateien dieses Benutzers.
    let temporary: URL
    let isDemo: Bool

    var library: URL { home.appending(path: "Library") }
    var downloads: URL { home.appending(path: "Downloads") }
    var trash: URL { home.appending(path: ".Trash") }
    var support: URL { library.appending(path: "Application Support/Abu Cleaner") }

    static func real() -> Places {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return Places(
            home: home,
            applicationFolders: [URL(filePath: "/Applications"), home.appending(path: "Applications")],
            temporary: FileManager.default.temporaryDirectory,
            isDemo: false)
    }

    static func demo(at root: URL) -> Places {
        let real = URL(filePath: canonicalPath(root.path) ?? root.path)
        return Places(
            home: real.appending(path: "Home"),
            applicationFolders: [real.appending(path: "Applications")],
            temporary: real.appending(path: "Temp"),
            isDemo: true)
    }

    /// `--demo <Ordner>` startet mit künstlichen Daten.
    static func fromArguments(_ arguments: [String] = CommandLine.arguments) -> Places {
        if let index = arguments.firstIndex(of: "--demo"), index + 1 < arguments.count {
            return demo(at: URL(filePath: arguments[index + 1]))
        }
        return real()
    }
}

/// Löst alle symbolischen Links auf. `nil`, wenn der Pfad nicht existiert.
func canonicalPath(_ path: String) -> String? {
    guard let pointer = realpath(path, nil) else { return nil }
    defer { free(pointer) }
    return String(cString: pointer)
}

extension URL {
    /// Pfad mit `~` statt des Benutzerordners. Orte in iCloud heißen wie im Finder, etwa „iCloud Drive/Videos“.
    func shortPath(home: URL) -> String {
        let base = home.path
        if let inside = SafetyPolicy.relative(path, to: CloudDrive.containers(home).path) {
            for (folder, name) in CloudDrive.names where inside == folder || inside.hasPrefix(folder + "/") { return name + inside.dropFirst(folder.count) }
        }
        if path == base { return "~" }
        return path.hasPrefix(base + "/") ? "~" + path.dropFirst(base.count) : path
    }
}

extension Places {
    /// Ordner im Benutzerordner so, wie der Finder sie auf einem deutschen Mac nennt.
    static let finderNames: [String: Phrase] = ["Documents": P("Documents", "Dokumente"), "Desktop": P("Desktop", "Schreibtisch"), "Pictures": P("Pictures", "Bilder"), "Movies": P("Movies", "Filme"), "Music": P("Music", "Musik"),
                              "Library": P("Library (app data)", "Library (App-Daten)"), ".Trash": P("Trash", "Papierkorb"), "Applications": P("Applications", "Programme"), "Public": P("Public", "Öffentlich")]
}
