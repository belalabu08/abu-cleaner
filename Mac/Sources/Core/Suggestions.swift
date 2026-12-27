import Foundation

struct Suggestion: Identifiable, Sendable {
    enum Kind: String, Sendable { case rebuildable, installers, trash, oldFiles, unusedApps }
    let kind: Kind
    let title: Phrase
    let reason: Phrase
    let bytes: Int64
    let risk: Risk
    var id: Kind { kind }
}

/// Leitet aus den Analysen wenige, begründete Vorschläge ab. Es wird nichts vorausgewählt oder ausgeführt.
enum Advisor {
    static func suggestions(cleanup: [CleanupItem], map: StorageMap?, trash: [TrashItem]?, apps: [InstalledApp],
                            appSizes: [URL: Int64], now: Date = Date()) -> [Suggestion] {
        var list: [Suggestion] = []
        func add(_ kind: Suggestion.Kind, _ bytes: Int64, minimum: Int64, _ risk: Risk, _ title: Phrase, _ reason: Phrase) {
            if bytes >= minimum { list.append(Suggestion(kind: kind, title: title, reason: reason, bytes: bytes, risk: risk)) }
        }
        let safe = cleanup.filter { $0.risk == .low }
        add(.rebuildable, safe.reduce(0) { $0 + $1.bytes }, minimum: 1_000_000, .low, P("Temporary files", "Zwischendateien"),
            P("Recreated when needed", "Entstehen bei Bedarf neu"))
        let installers = cleanup.filter { $0.kind == .installers }
        add(.installers, installers.reduce(0) { $0 + $1.bytes }, minimum: 1_000_000, .medium, P("Old installers", "Alte Installer"),
            P("Usually no longer needed", "Meist überflüssig"))
        add(.trash, (trash ?? []).reduce(0) { $0 + $1.bytes }, minimum: 1_000_000, .high, P("Trash", "Papierkorb"),
            P("Only freed when you empty it", "Wird erst beim Leeren frei"))
        let old = (map?.largeFiles ?? []).filter { now.timeIntervalSince($0.modified) > 365 * 86_400 }
        add(.oldFiles, old.reduce(0) { $0 + $1.bytes }, minimum: StorageMapper.largeLimit, .high, P("Large old files", "Große alte Dateien"),
            P("\(old.count == 1 ? L("1 file", "1 Datei") : L("\(old.count) files", "\(old.count) Dateien")), unchanged for over a year", "\(old.count == 1 ? L("1 file", "1 Datei") : L("\(old.count) files", "\(old.count) Dateien")), über ein Jahr unverändert"))
        let unused = apps.filter { $0.lastUsed.map { now.timeIntervalSince($0) > 180 * 86_400 } ?? false }
        add(.unusedApps, unused.reduce(0) { $0 + (appSizes[$1.url] ?? 0) }, minimum: 1_000_000, .medium, P("Unused apps", "Unbenutzte Programme"),
            P("\(unused.count == 1 ? L("1 app", "1 Programm") : L("\(unused.count) apps", "\(unused.count) Programme")), not opened for six months", "\(unused.count == 1 ? L("1 app", "1 Programm") : L("\(unused.count) apps", "\(unused.count) Programme")), ein halbes Jahr nicht geöffnet"))
        return list.sorted { ($0.risk, -$0.bytes) < ($1.risk, -$1.bytes) }
    }
}
