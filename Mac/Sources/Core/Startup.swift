import Foundation

/// Ein Dienst, der beim Anmelden oder Einschalten startet, in verständlichen Worten beschrieben.
struct StartupItem: Identifiable, Hashable, Sendable {
    let url: URL
    let label: String
    let program: String?
    /// Programm, zu dem der Eintrag gehört oder vermutlich gehört.
    let owner: String
    let purpose: Phrase
    let timing: Phrase
    let scope: Scope
    let programMissing: Bool
    var isPaused: Bool
    var id: URL { url }

    enum Scope: Sendable { case user, everyone, system }

    /// Systemweite Dienste brauchen Administratorrechte und bleiben deshalb unangetastet.
    var canPause: Bool { scope != .system && !programMissing }
    var canRemove: Bool { scope == .user && programMissing }
}

struct StartupScanner: Sendable {
    let places: Places

    func scan(apps: [InstalledApp] = []) -> [StartupItem] {
        var folders: [(URL, StartupItem.Scope)] = [(places.library.appending(path: "LaunchAgents"), .user)]
        var paused = Set<String>()
        if !places.isDemo {
            folders += [(URL(filePath: "/Library/LaunchAgents"), .everyone), (URL(filePath: "/Library/LaunchDaemons"), .system)]
            let output = try? CommandRunner.run(["/bin/launchctl", "print-disabled", "gui/\(getuid())"], timeout: 5)
            paused = Self.pausedLabels(in: output ?? "")
        }
        return folders.flatMap { folder, scope in
            directChildren(of: folder).filter { $0.pathExtension == "plist" }.compactMap { read($0, scope, apps, paused) }
        }.sorted { ($0.programMissing ? 0 : 1, $0.owner.lowercased(), $0.label) < ($1.programMissing ? 0 : 1, $1.owner.lowercased(), $1.label) }
    }

    /// Anhalten und Fortsetzen über den von macOS vorgesehenen Schalter. Die Datei des Dienstes bleibt unverändert.
    static func command(pause: Bool, label: String) -> [String] {
        ["/bin/launchctl", pause ? "disable" : "enable", "gui/\(getuid())/\(label)"]
    }

    static func pausedLabels(in output: String) -> Set<String> {
        Set(output.split(separator: "\n").compactMap { line in
            let parts = line.components(separatedBy: "=>")
            guard parts.count == 2, ["disabled", "true"].contains(parts[1].trimmingCharacters(in: .whitespaces)) else { return nil }
            return parts[0].trimmingCharacters(in: CharacterSet(charactersIn: " \t\""))
        })
    }

    private func read(_ url: URL, _ scope: StartupItem.Scope, _ apps: [InstalledApp], _ paused: Set<String>) -> StartupItem? {
        guard let data = try? Data(contentsOf: url),
              let plist = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] else { return nil }
        let label = plist["Label"] as? String ?? url.deletingPathExtension().lastPathComponent
        guard !SafetyPolicy.isApple(label) else { return nil }
        let program = plist["Program"] as? String ?? (plist["ProgramArguments"] as? [String])?.first
        // Nur bei absolutem Pfad lässt sich sagen, ob das Programm fehlt.
        var info = stat()
        let missing = program.map { $0.hasPrefix("/") && lstat($0, &info) != 0 && errno == ENOENT } ?? false
        return StartupItem(url: url, label: label, program: program, owner: Self.owner(label: label, program: program, apps: apps),
                           purpose: Self.purpose(label: label, program: program), timing: Self.timing(plist, scope: scope),
                           scope: scope, programMissing: missing, isPaused: paused.contains(label))
    }

    static func owner(label: String, program: String?, apps: [InstalledApp]) -> String {
        if let program, let end = program.range(of: ".app/") {
            return (String(program[..<end.lowerBound]) as NSString).lastPathComponent
        }
        let lower = label.lowercased() + ".", parts = lower.split(separator: ".")
        // Am sichersten ist die volle Kennung. Der Hersteller allein genügt nur, wenn genau ein Programm von ihm da ist.
        let known = apps.filter { $0.bundleID.contains(".") }
        if let app = known.filter({ lower.hasPrefix($0.bundleID.lowercased() + ".") }).max(by: { $0.bundleID.count < $1.bundleID.count }) { return app.name }
        if parts.count >= 2 {
            let maker = parts.prefix(2).joined(separator: ".") + "."
            let same = known.filter { $0.bundleID.lowercased().hasPrefix(maker) }
            if same.count == 1 { return same[0].name }
        }
        let name = parts.count >= 2 ? String(label.split(separator: ".")[1]) : label
        return name.prefix(1).uppercased() + name.dropFirst()
    }

    static func purpose(label: String, program: String?) -> Phrase {
        let text = (label + " " + ((program ?? "") as NSString).lastPathComponent).lowercased()
        func mentions(_ words: String...) -> Bool { words.contains { text.contains($0) } }
        if mentions("update", "keystone", "upgrade") { return P("Probably for updates.", "Vermutlich für Updates.") }
        if mentions("sync", "cloud", "drive", "backup") { return P("Probably for syncing or backup.", "Vermutlich für Abgleich oder Sicherung.") }
        if mentions("vpn", "network", "proxy") { return P("Probably for networking.", "Vermutlich fürs Netzwerk.") }
        if mentions("print", "scan", "driver") { return P("Probably for a device.", "Vermutlich für ein Gerät.") }
        if mentions("helper", "agent", "launcher", "service") { return P("Helps in the background.", "Hilft im Hintergrund.") }
        return P("Purpose unclear.", "Zweck unklar.")
    }

    static func timing(_ plist: [String: Any], scope: StartupItem.Scope) -> Phrase {
        if plist["KeepAlive"] as? Bool == true { return P("Always running.", "Läuft ständig.") }
        if let seconds = plist["StartInterval"] as? Int, seconds > 0 {
            let minutes = max(1, seconds / 60)
            return minutes < 60 ? P("Runs briefly about every \(minutes) minutes.", "Wird etwa alle \(minutes) Minuten kurz aktiv.")
                : minutes < 120 ? P("Runs briefly about every hour.", "Wird etwa jede Stunde kurz aktiv.") : P("Runs briefly about every \(minutes / 60) hours.", "Wird etwa alle \(minutes / 60) Stunden kurz aktiv.")
        }
        if plist["StartCalendarInterval"] != nil { return P("Runs briefly at set times.", "Wird zu festen Zeiten kurz aktiv.") }
        if plist["RunAtLoad"] as? Bool == true { return scope == .system ? P("Starts with the Mac.", "Startet mit dem Mac.") : P("Starts when you log in.", "Startet, wenn du dich anmeldest.") }
        return P("Starts only when needed.", "Startet nur, wenn er gebraucht wird.")
    }
}
