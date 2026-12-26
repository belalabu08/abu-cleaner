import Foundation

struct Suggestion: Identifiable, Sendable {
    enum Kind: String, Sendable { case rebuildable, installers, trash, oldFiles, unusedApps }
    let kind: Kind
    let title: String
    let reason: String
    let bytes: Int64
    let risk: Risk
    var id: Kind { kind }
}

/// Leitet aus den Analysen wenige, begründete Vorschläge ab. Es wird nichts vorausgewählt oder ausgeführt.
enum Advisor {
    static func suggestions(cleanup: [CleanupItem], map: StorageMap?, trash: [TrashItem]?, apps: [InstalledApp],
                            appSizes: [URL: Int64], now: Date = Date()) -> [Suggestion] {
        var list: [Suggestion] = []
        func add(_ kind: Suggestion.Kind, _ bytes: Int64, minimum: Int64, _ risk: Risk, _ title: String, _ reason: String) {
            if bytes >= minimum { list.append(Suggestion(kind: kind, title: title, reason: reason, bytes: bytes, risk: risk)) }
        }
        let safe = cleanup.filter { $0.risk == .low }
        add(.rebuildable, safe.reduce(0) { $0 + $1.bytes }, minimum: 1_000_000, .low, "Zwischendateien",
            "Entstehen bei Bedarf neu")
        let installers = cleanup.filter { $0.kind == .installers }
        add(.installers, installers.reduce(0) { $0 + $1.bytes }, minimum: 1_000_000, .medium, "Alte Installer",
            "Meist überflüssig")
        add(.trash, (trash ?? []).reduce(0) { $0 + $1.bytes }, minimum: 1_000_000, .high, "Papierkorb",
            "Wird erst beim Leeren frei")
        let old = (map?.largeFiles ?? []).filter { now.timeIntervalSince($0.modified) > 365 * 86_400 }
        add(.oldFiles, old.reduce(0) { $0 + $1.bytes }, minimum: StorageMapper.largeLimit, .high, "Große alte Dateien",
            "\(old.count == 1 ? "1 Datei" : "\(old.count) Dateien"), über ein Jahr unverändert")
        let unused = apps.filter { $0.lastUsed.map { now.timeIntervalSince($0) > 180 * 86_400 } ?? false }
        add(.unusedApps, unused.reduce(0) { $0 + (appSizes[$1.url] ?? 0) }, minimum: 1_000_000, .medium, "Unbenutzte Programme",
            "\(unused.count == 1 ? "1 Programm" : "\(unused.count) Programme"), ein halbes Jahr nicht geöffnet")
        return list.sorted { ($0.risk, -$0.bytes) < ($1.risk, -$1.bytes) }
    }
}
