import Foundation

/// Verständliche Einschätzung, was beim Entfernen schiefgehen kann.
enum Risk: Int, Comparable, CaseIterable, Sendable {
    case low, medium, high

    static func < (a: Risk, b: Risk) -> Bool { a.rawValue < b.rawValue }

    var title: String {
        switch self {
        case .low: "Unbedenklich"
        case .medium: "Kurz prüfen"
        case .high: "Genau prüfen"
        }
    }

    var explanation: String {
        switch self {
        case .low: "Entsteht neu oder ist doppelt."
        case .medium: "Meist neu ladbar. Noch gebraucht?"
        case .high: "Kann Persönliches enthalten."
        }
    }

    var symbol: String {
        switch self {
        case .low: "checkmark.circle"
        case .medium: "eye.circle"
        case .high: "exclamationmark.triangle"
        }
    }
}

extension Leftover {
    var risk: Risk { isSafeDefault ? .medium : .high }
}

extension FoundFile {
    /// Installationsdateien lassen sich erneut laden, alles andere kann einmalig sein.
    var risk: Risk { SafetyPolicy.installerExtensions.contains(url.pathExtension.lowercased()) ? .medium : .high }
}
