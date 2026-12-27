import CoreServices
import Foundation

struct InstalledApp: Identifiable, Hashable, Sendable {
    let url: URL
    let name: String
    let bundleID: String
    let version: String
    let lastUsed: Date?
    let stamp: FileStamp
    var id: URL { url }
}

enum LeftoverCertainty: Sendable { case exact, likely }

struct Leftover: Identifiable, Hashable, Sendable {
    let url: URL
    let area: Phrase
    let bytes: Int64
    let certainty: LeftoverCertainty
    /// Kann Dokumente, Spielstände oder Datenbanken enthalten.
    let mayHoldUserData: Bool
    let stamp: FileStamp
    var id: URL { url }
    func title(app: String) -> Phrase { P("\(app): \(area)", "\(app): \(area)") }
    var isSafeDefault: Bool { certainty == .exact && !mayHoldUserData }
}

struct AppScanner: Sendable {
    let places: Places

    /// Programme von macOS und Abu Cleaner selbst werden gar nicht aufgeführt.
    func installed() -> [InstalledApp] {
        let policy = SafetyPolicy(places: places)
        var apps: [InstalledApp] = []
        for folder in places.applicationFolders {
            for entry in directChildren(of: folder) where !entry.lastPathComponent.hasPrefix(".") {
                let candidates: [URL]
                if entry.pathExtension == "app" { candidates = [entry] }
                else if FileStamp(url: entry)?.isDirectory == true {
                    candidates = directChildren(of: entry).filter { $0.pathExtension == "app" }
                } else { continue }
                for url in candidates {
                    guard let stamp = FileStamp(url: url), stamp.isDirectory,
                          (try? policy.check(url, scope: .app)) != nil else { continue }
                    apps.append(describe(url, stamp: stamp))
                }
            }
        }
        return apps.sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }

    private func describe(_ url: URL, stamp: FileStamp) -> InstalledApp {
        let info = Bundle(url: url)?.infoDictionary ?? [:]
        var lastUsed: Date?
        if let item = MDItemCreateWithURL(nil, url as CFURL) {
            lastUsed = MDItemCopyAttribute(item, kMDItemLastUsedDate) as? Date
        }
        return InstalledApp(
            url: url, name: url.deletingPathExtension().lastPathComponent,
            bundleID: info["CFBundleIdentifier"] as? String ?? "",
            version: info["CFBundleShortVersionString"] as? String ?? "",
            lastUsed: lastUsed, stamp: stamp)
    }

    func leftovers(of app: InstalledApp, among all: [InstalledApp], meter: ScanMeter) throws -> [Leftover] {
        // Eine zweite Installation mit derselben Kennung braucht diese Daten noch.
        if all.contains(where: { $0.url != app.url && !$0.bundleID.isEmpty && $0.bundleID.lowercased() == app.bundleID.lowercased() }) {
            return []
        }
        let others = all.filter { $0.url != app.url }
        let policy = SafetyPolicy(places: places)
        var found: [Leftover] = []
        for area in SafetyPolicy.leftoverFolders {
            for url in directChildren(of: places.library.appending(path: area)) {
                try Task.checkCancellation()
                guard let certainty = Self.match(url.lastPathComponent, area: area, app: app, others: others),
                      let stamp = FileStamp(url: url),
                      (try? policy.check(url, scope: .leftover)) != nil else { continue }
                let holdsData = ["Application Support", "Containers", "Group Containers", "Application Scripts"].contains(area)
                found.append(Leftover(url: url, area: Self.title(of: area), bytes: Walker.measure(url, meter: meter).bytes,
                                      certainty: certainty, mayHoldUserData: holdsData, stamp: stamp))
            }
        }
        return found.sorted { $0.bytes > $1.bytes }
    }

    /// Ordnet einen Eintrag nur bei eindeutiger Kennung oder exakt gleichem Namen zu.
    static func match(_ entry: String, area: String, app: InstalledApp, others: [InstalledApp]) -> LeftoverCertainty? {
        let id = app.bundleID.lowercased()
        let name = entry.lowercased()
        let hasUsableID = id.split(separator: ".").count >= 2 && id.count >= 6 && !SafetyPolicy.isApple(id)

        if hasUsableID {
            func belongs(_ value: String, to id: String) -> Bool { value == id || value.hasPrefix(id + ".") }
            if belongs(name, to: id) {
                // „com.firma.app.beta“ gehört zur Beta, falls diese installiert ist.
                let closer = others.contains {
                    let other = $0.bundleID.lowercased()
                    return other.count > id.count && other.hasPrefix(id + ".") && belongs(name, to: other)
                }
                if closer { return nil }
                return name == id || isKnownSuffix(String(name.dropFirst(id.count + 1))) ? .exact : .likely
            }
            if area == "Group Containers" {
                // Gruppen heißen „TEAMID.kennung“ oder „group.kennung“ und können geteilt sein.
                let rest = name.split(separator: ".", maxSplits: 1).dropFirst().first.map(String.init) ?? ""
                if belongs(rest, to: id) { return .likely }
            }
        }
        let folders = ["Application Support", "Caches", "Logs"]
        let appName = app.name.lowercased()
        if folders.contains(area), appName.count >= 3, name == appName,
           !others.contains(where: { $0.name.lowercased() == appName }) { return .likely }
        return nil
    }

    /// Endungen, die macOS selbst an eine Kennung hängt. Alles andere könnte zu einem
    /// verwandten Programm gehören und gilt nur als wahrscheinlich.
    private static func isKnownSuffix(_ suffix: String) -> Bool {
        if ["plist", "savedstate", "binarycookies", "shipit", "helper"].contains(suffix) { return true }
        let host = suffix.hasSuffix(".plist") ? String(suffix.dropLast(6)) : suffix
        return UUID(uuidString: host) != nil
    }

    static func title(of area: String) -> Phrase {
        switch area {
        case "Application Support": P("App data", "Programmdaten")
        case "Application Scripts": P("Scripts", "Skripte")
        case "Caches": P("Caches", "Zwischenspeicher")
        case "Containers": P("Protected app data", "Geschützter Datenbereich")
        case "Group Containers": P("Shared app data", "Gemeinsamer Datenbereich")
        case "Cookies", "HTTPStorages", "WebKit": P("Web data", "Webdaten")
        case "LaunchAgents": P("Startup", "Autostart")
        case "Logs": P("Logs", "Protokolle")
        case "Saved Application State": P("Window state", "Fensterzustand")
        default: P("Settings", "Einstellungen")
        }
    }
}
