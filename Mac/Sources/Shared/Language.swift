import Foundation
import Observation
import os

/// Sprache der App. Englisch ist der Standard, umgeschaltet wird in den Einstellungen.
/// Jeder sichtbare Text steht in beiden Sprachen an seiner Stelle: `L("English", "Deutsch")`. So kann keine Übersetzung fehlen.
enum Language: String, CaseIterable, Sendable {
    case english = "en", german = "de"

    var name: String { self == .english ? "English" : "Deutsch" }
    /// Für Zahlen, Größen und Datum.
    var locale: Locale { Locale(identifier: self == .english ? "en_US" : "de_DE") }

    /// Unter diesem Namen liegt die Wahl in den Einstellungen der App. Das Widget liest sie dort mit.
    static let key = "sprache"
    static func saved(in store: UserDefaults?) -> Language { store?.string(forKey: key).flatMap(Language.init) ?? .english }

    static var current: Language {
        get { forced ?? LanguageStore.shared.value }
        set { LanguageStore.shared.value = newValue }
    }
    /// Nur während `Phrase` seine beiden Fassungen bildet.
    @TaskLocal fileprivate static var forced: Language?
}

/// Beobachtbar: Jede Ansicht, die einen Text oder eine Zahl zeigt, zeichnet sich nach dem Umschalten von selbst neu.
private final class LanguageStore: Observable, Sendable {
    static let shared = LanguageStore()
    private let registrar = ObservationRegistrar()
    private let state = OSAllocatedUnfairLock(initialState: Language.english)
    var value: Language {
        get { registrar.access(self, keyPath: \.value); return state.withLock { $0 } }
        set { registrar.withMutation(of: self, keyPath: \.value) { state.withLock { $0 = newValue } } }
    }
}

func L(_ english: @autoclosure () -> String, _ german: @autoclosure () -> String) -> String {
    Language.current == .english ? english() : german()
}

/// Ein Text, der länger lebt als ein Bild auf dem Schirm, etwa in Suchergebnissen. Er kennt beide Sprachen und wechselt deshalb mit.
struct Phrase: Hashable, Sendable, CustomStringConvertible {
    let english: String
    let german: String

    init(_ english: @autoclosure () -> String, _ german: @autoclosure () -> String) {
        self.english = Language.$forced.withValue(.english) { english() }
        self.german = Language.$forced.withValue(.german) { german() }
    }
    /// Namen und Meldungen des Systems, in beiden Sprachen gleich.
    init(_ same: String) { english = same; german = same }

    var text: String { L(english, german) }
    var description: String { text }

    static func + (a: Phrase, b: Phrase) -> Phrase { Phrase(a.english + b.english, a.german + b.german) }
}

func P(_ english: @autoclosure () -> String, _ german: @autoclosure () -> String) -> Phrase { Phrase(english(), german()) }

extension Phrase {
    static func joined(_ parts: [Phrase?], by separator: String = " ") -> Phrase? {
        let parts = parts.compactMap { $0 }
        return parts.isEmpty ? nil : Phrase(parts.map(\.english).joined(separator: separator), parts.map(\.german).joined(separator: separator))
    }
}
