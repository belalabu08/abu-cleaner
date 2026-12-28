import CoreGraphics
import Foundation
import ImageIO

// Kleiner Testlauf ohne Testframework, damit die Command Line Tools genügen.
// Alle Dateien entstehen in einem eigenen temporären Ordner.

// Die Prüfungen vergleichen mit den deutschen Fassungen. Beide Sprachen zusammen prüft der Abschnitt „Sprache“.
Language.current = .german
extension Phrase: ExpressibleByStringLiteral { public init(stringLiteral value: String) { self.init(value) } }

nonisolated(unsafe) var failures = 0
nonisolated(unsafe) var passed = 0

func expect(_ condition: Bool, _ what: String, line: Int = #line) {
    if condition { passed += 1 } else { failures += 1; print("  ✗ Zeile \(line): \(what)") }
}
func refuses(_ refusal: Refusal, _ what: String, line: Int = #line, _ body: () throws -> Void) {
    do { try body(); expect(false, "\(what): wurde erlaubt", line: line) }
    catch { expect(error as? Refusal == refusal, "\(what): \(error)", line: line) }
}
func section(_ title: String, _ body: (Sandbox) throws -> Void) {
    print("• \(title)")
    let box = Sandbox()
    defer { box.cleanUp() }
    do { try body(box) } catch { failures += 1; print("  ✗ Unerwarteter Fehler: \(error)") }
}

struct Sandbox {
    let root: URL
    let places: Places
    var home: URL { places.home }
    var policy: SafetyPolicy { SafetyPolicy(places: places, ownBundlePath: nil) }
    var history: HistoryStore { HistoryStore(places: places) }
    var service: RemovalService { RemovalService(policy: policy, trasher: FolderTrasher(folder: places.trash), history: history) }

    init() {
        let base = FileManager.default.temporaryDirectory.appending(path: "abucleaner-test-\(UUID().uuidString)")
        try! FileManager.default.createDirectory(at: base, withIntermediateDirectories: true)
        root = URL(filePath: canonicalPath(base.path)!)
        places = .demo(at: root)
        for folder in ["Temp", "Home/Documents", "Home/Downloads", "Home/Library/Caches", "Home/Library/Logs", "Applications"] {
            try! FileManager.default.createDirectory(at: root.appending(path: folder), withIntermediateDirectories: true)
        }
    }
    func cleanUp() { try? FileManager.default.removeItem(at: root) }

    @discardableResult
    func file(_ path: String, _ content: Data = Data("x".utf8), ageInDays: Double = 0) -> URL {
        let url = root.appending(path: path)
        try! FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try! content.write(to: url)
        if ageInDays > 0 {
            try! FileManager.default.setAttributes([.modificationDate: Date().addingTimeInterval(-ageInDays * 86_400)], ofItemAtPath: url.path)
        }
        return url
    }
    @discardableResult
    func app(_ name: String, _ id: String, in folder: String = "Applications") -> URL {
        let plist = try! PropertyListSerialization.data(fromPropertyList: ["CFBundleIdentifier": id, "CFBundleShortVersionString": "1.0"], format: .xml, options: 0)
        file("\(folder)/\(name).app/Contents/Info.plist", plist)
        return root.appending(path: "\(folder)/\(name).app")
    }
    func item(_ url: URL, _ scope: RemovalScope, twin: URL? = nil) -> RemovalItem {
        RemovalItem(url: url, title: Phrase(url.lastPathComponent), bytes: 1, scope: scope, stamp: FileStamp(url: url)!, twin: twin)
    }
}

func exists(_ url: URL) -> Bool { FileStamp(url: url) != nil }
func bytes(_ count: Int, seed: UInt8) -> Data { Data((0..<count).map { UInt8(truncatingIfNeeded: ($0 &* 31) ^ ($0 >> 8)) ^ seed }) }

section("Sicherheitsregeln: persönliche Dateien") { box in
    let p = box.policy
    let ok = box.file("Home/Documents/Film.mov")
    try p.check(ok, scope: .personalFile)
    refuses(.protectedLocation, "Ordner Dokumente") { try p.check(box.home.appending(path: "Documents"), scope: .personalFile) }
    refuses(.protectedLocation, "Schlüssel") { try p.check(box.file("Home/.ssh/id_ed25519"), scope: .personalFile) }
    refuses(.protectedLocation, "Library") { try p.check(box.file("Home/Library/Keychains/login.db"), scope: .personalFile) }
    refuses(.insidePackage, "Mediathek") { try p.check(box.file("Home/Pictures/Fotos.photoslibrary/originals/a.jpg"), scope: .personalFile) }
    refuses(.outsideAllowedArea, "Systemdatei") { try p.check(URL(filePath: "/etc/hosts"), scope: .personalFile) }
    refuses(.outsideAllowedArea, "Ausbruch mit ..") { try p.check(box.home.appending(path: "Documents/../../../../../../../../../../etc/hosts"), scope: .personalFile) }
    refuses(.missing, "Fehlende Datei") { try p.check(box.home.appending(path: "Documents/nix"), scope: .personalFile) }
    refuses(.protectedLocation, "Library durchsuchen") { try p.checkSearchFolder(box.places.library) }
    refuses(.outsideAllowedArea, "System durchsuchen") { try p.checkSearchFolder(URL(filePath: "/System")) }
    refuses(.outsideAllowedArea, "Wurzel durchsuchen") { try p.checkSearchFolder(URL(filePath: "/")) }
}

section("Sicherheitsregeln: symbolische Links") { box in
    let secret = box.file("Home/Library/Keychains/login.db")
    let link = box.home.appending(path: "Documents/Verweis")
    try FileManager.default.createSymbolicLink(at: link, withDestinationURL: secret)
    refuses(.symlink, "Link als Datei") { try box.policy.check(link, scope: .personalFile) }
    let folderLink = box.home.appending(path: "Documents/Ordner")
    try FileManager.default.createSymbolicLink(at: folderLink, withDestinationURL: secret.deletingLastPathComponent())
    refuses(.protectedLocation, "Datei hinter Ordner-Link") { try box.policy.check(folderLink.appending(path: "login.db"), scope: .personalFile) }
    let cacheLink = box.home.appending(path: "Library/Caches/com.beispiel.app")
    try FileManager.default.createSymbolicLink(at: cacheLink, withDestinationURL: box.home.appending(path: "Documents"))
    refuses(.symlink, "Cache-Link auf Dokumente") { try box.policy.check(cacheLink, scope: .cleanup) }
}

section("Sicherheitsregeln: Aufräumen, Apps, Reste") { box in
    let p = box.policy
    try p.check(box.file("Home/Library/Caches/com.beispiel.app/a").deletingLastPathComponent(), scope: .cleanup)
    refuses(.appleItem, "Apple-Cache") { try p.check(box.file("Home/Library/Caches/com.apple.Safari/a").deletingLastPathComponent(), scope: .cleanup) }
    refuses(.outsideAllowedArea, "Caches selbst") { try p.check(box.home.appending(path: "Library/Caches"), scope: .cleanup) }
    refuses(.outsideAllowedArea, "Dokument als Cache") { try p.check(box.file("Home/Documents/a.dmg"), scope: .cleanup) }
    refuses(.outsideAllowedArea, "Foto in Downloads") { try p.check(box.file("Home/Downloads/a.jpg"), scope: .cleanup) }
    refuses(.outsideAllowedArea, "Benutzerordner") { try p.check(box.home, scope: .cleanup) }

    try p.check(box.app("Notizblock", "de.beispiel.notiz"), scope: .app)
    refuses(.appleItem, "Apple-App") { try p.check(box.app("Pages", "com.apple.iWork.Pages"), scope: .app) }
    refuses(.outsideAllowedArea, "App im Benutzerordner") { try p.check(box.app("Fremd", "de.x.y", in: "Home/Documents"), scope: .app) }
    refuses(.outsideAllowedArea, "App in App") { try p.check(box.app("Helfer", "de.x.h", in: "Applications/Notizblock.app"), scope: .app) }
    let own = box.app("Abu Cleaner", "app.abucleaner.mac")
    refuses(.ownApp, "Eigene App") { try SafetyPolicy(places: box.places, ownBundlePath: own.path).check(own, scope: .app) }

    try p.check(box.file("Home/Library/Preferences/de.beispiel.notiz.plist"), scope: .leftover)
    refuses(.outsideAllowedArea, "Keychains") { try p.check(box.file("Home/Library/Keychains/x.db"), scope: .leftover) }
    refuses(.protectedLocation, "ByHost-Ordner") {
        try p.check(box.file("Home/Library/Preferences/ByHost/x").deletingLastPathComponent(), scope: .leftover)
    }
    refuses(.outsideAllowedArea, "Tief verschachtelt") { try p.check(box.file("Home/Library/Application Support/Notiz/tief/x"), scope: .leftover) }
}

section("Entfernen, Verlauf und Zurücklegen") { box in
    let service = box.service
    let url = box.file("Home/Documents/Bericht.pdf", Data("Inhalt".utf8))
    let report = service.remove([box.item(url, .personalFile)])
    expect(report.removed.count == 1 && report.failed.isEmpty, "Entfernen klappt")
    expect(!exists(url) && exists(URL(filePath: report.removed[0].trashPath)), "Liegt im Papierkorb")
    expect(HistoryStore(places: box.places).entries.count == 1, "Verlauf ist gespeichert")
    box.file("Home/Documents/Bericht.pdf", Data("Neu".utf8))
    do { try service.restore(report.removed[0]); expect(false, "Überschreibt nichts") }
    catch { expect(error as? RestoreProblem == .occupied, "Meldet belegten Ort") }
    expect(try Data(contentsOf: url) == Data("Neu".utf8), "Neue Datei unverändert")
    try FileManager.default.removeItem(at: url)
    try service.restore(report.removed[0])
    expect(try Data(contentsOf: url) == Data("Inhalt".utf8), "Zurückgelegt")
    expect(HistoryStore(places: box.places).entries[0].restoredAt != nil, "Als zurückgelegt vermerkt")
}

section("Geänderte Dateien bleiben liegen") { box in
    let url = box.file("Home/Documents/Entwurf.txt")
    let item = box.item(url, .personalFile)
    try Data("inzwischen weitergeschrieben".utf8).write(to: url)
    let report = box.service.remove([item])
    expect(report.removed.isEmpty && report.failed.count == 1 && exists(url), "Nicht entfernt")
    expect(report.failed.first?.message == Refusal.changed.reason, "Grund genannt")
}

section("Beschädigter Verlauf geht nicht verloren") { box in
    box.file("Home/Library/Application Support/Abu Cleaner/verlauf.json", Data("kaputt".utf8))
    expect(box.history.entries.isEmpty, "Startet leer")
    expect(directChildren(of: box.places.support).contains { $0.lastPathComponent.contains("beschaedigt") }, "Alte Datei aufgehoben")
}

section("Aufräum-Suche") { box in
    let big = bytes(1_200_000, seed: 1)
    box.file("Home/Library/Caches/com.beispiel.musik/daten", big)
    box.file("Home/Library/Caches/com.beispiel.offen/daten", big)
    box.file("Home/Library/Caches/com.apple.Safari/daten", big)
    box.file("Home/Library/Caches/UnbekannterDienst/daten", big)
    box.file("Home/Library/Caches/com.beispiel.klein/daten", Data(count: 10))
    box.file("Home/Downloads/Alt.dmg", big, ageInDays: 40)
    box.file("Home/Downloads/Neu.dmg", big, ageInDays: 2)
    box.file("Home/Downloads/Foto.jpg", big, ageInDays: 400)
    box.file("Home/Downloads/Rest.crdownload", big, ageInDays: 20)
    let items = try CleanupScanner(places: box.places).scan(running: [RunningApp(bundleID: "com.beispiel.offen", name: "Offen")], meter: ScanMeter())
    let names = Set(items.map { $0.url.lastPathComponent })
    expect(names == ["com.beispiel.musik", "com.beispiel.offen", "Alt.dmg", "Rest.crdownload"], "Nur Erwartetes: \(names)")
    expect(items.first { $0.title == "com.beispiel.offen" }?.inUseBy == "Offen", "Laufende App erkannt")
    expect(items.filter(\.recommended).map(\.title) == ["com.beispiel.musik"], "Nur Unbedenkliches empfohlen")
}

section("Speicherkarte") { box in
    let video = box.file("Home/Movies/Urlaub/Strand.mov", bytes(60_000_000, seed: 2))
    box.file("Home/Documents/Text.pdf", bytes(3_000_000, seed: 1))
    box.file("Home/Library/Caches/gross", bytes(4_000_000, seed: 3))
    box.file("Home/.versteckt/gross.mov", bytes(3_000_000, seed: 4))
    box.file("Home/Pictures/Fotos.photoslibrary/originals/bild.jpg", bytes(5_000_000, seed: 5))
    box.file("Home/Library/Mail/geheim", bytes(2_000_000, seed: 6))
    let mapper = StorageMapper(places: box.places)
    let map = try mapper.scan(root: box.home, fullAccess: true, meter: ScanMeter())
    let measured = Walker.measure(box.home)
    expect(map.root.bytes == measured.bytes && map.root.files == measured.files, "Summe stimmt: \(map.root.bytes) / \(measured.bytes)")
    expect(map.root.children.first?.url.lastPathComponent == "Movies", "Größter Ordner zuerst")
    expect(map.root.children.first?.children.first?.url.lastPathComponent == "Urlaub", "Unterordner erhalten")
    let library = map.root.children.first { $0.url.lastPathComponent == "Pictures" }?.children.first
    expect(library?.isPackage == true && library?.children.isEmpty == true, "Mediathek ist ein Objekt")
    expect(map.largeFiles.map(\.url) == [video], "Große persönliche Datei")
    func total(_ kind: FileKind) -> Int64 { map.kinds.first { $0.kind == kind }?.bytes ?? 0 }
    expect(total(.video) >= 60_000_000 && total(.video) < 61_000_000, "Versteckte Ordner zählen nicht als Videos")
    expect(total(.photo) >= 5_000_000, "Mediathek zählt als Fotos")
    expect(total(.other) == 0, "App-Daten zählen nicht zu den Dateitypen")
    expect(map.usage(of: .media, in: box.places) >= 60_000_000, "Kategorie aus der Karte")
    let limited = try mapper.scan(root: box.home, fullAccess: false, meter: ScanMeter())
    expect(limited.skippedProtected && limited.root.bytes < map.root.bytes, "Ohne Vollzugriff wird Geschütztes übersprungen")
    expect(mapper.files(directlyIn: box.home.appending(path: "Documents")).count == 1, "Dateien eines Ordners")
    refuses(.protectedLocation, "Library als Ziel") { _ = try mapper.scan(root: box.places.library, fullAccess: true, meter: ScanMeter()) }
}

/// Zeichnet eine zufällige, aber wiederholbare Szene.
func picture(seed: UInt64, width: Int = 1200, height: Int = 800, tint: CGFloat = 0, shift: CGFloat = 0, quality: Double = 0.9) -> Data {
    var state = seed &* 0x9E37_79B9_7F4A_7C15 | 1
    func random() -> CGFloat { state ^= state << 13; state ^= state >> 7; state ^= state << 17; return CGFloat(state % 1000) / 1000 }
    let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
                            space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)!
    context.scaleBy(x: CGFloat(width) / 1200, y: CGFloat(height) / 800)
    context.setFillColor(CGColor(srgbRed: random(), green: random(), blue: random(), alpha: 1))
    context.fill(CGRect(x: 0, y: 0, width: 1200, height: 800))
    for _ in 0..<26 {
        context.setFillColor(CGColor(srgbRed: min(1, random() + tint), green: random(), blue: random(), alpha: 1))
        let box = CGRect(x: random() * 1100 - 50 + shift, y: random() * 700 - 50, width: 60 + random() * 330, height: 60 + random() * 330)
        random() > 0.5 ? context.fillEllipse(in: box) : context.fill(box)
    }
    let data = NSMutableData()
    let target = CGImageDestinationCreateWithData(data, "public.jpeg" as CFString, 1, nil)!
    CGImageDestinationAddImage(target, context.makeImage()!, [kCGImageDestinationLossyCompressionQuality: quality] as CFDictionary)
    CGImageDestinationFinalize(target)
    return data as Data
}

section("Ähnliche Fotos") { box in
    let original = box.file("Home/Pictures/See.jpg", picture(seed: 11))
    box.file("Home/Pictures/See klein.jpg", picture(seed: 11, width: 900, height: 600, quality: 0.8))
    box.file("Home/Pictures/See Serie.jpg", picture(seed: 11, tint: 0.05, shift: 6))
    box.file("Home/Pictures/See Kopie.jpg", picture(seed: 11)) // exakte Kopie gehört zu den Duplikaten
    for seed in 20..<34 { box.file("Home/Pictures/Bild \(seed).jpg", picture(seed: UInt64(seed))) }
    let result = try SimilarPhotoScanner(places: box.places).scan(root: box.home, meter: ScanMeter())
    expect(result.examined == 18, "Alle Fotos angesehen: \(result.examined)")
    expect(result.groups.count == 1, "Eine Gruppe, verschiedene Bilder bleiben getrennt: \(result.groups.map { $0.photos.map(\.url.lastPathComponent) })")
    expect(result.groups.first?.photos.count == 3, "Verkleinerung und Serie erkannt, exakte Kopie nicht doppelt")
    expect(result.groups.first.map { $0.photos[0].width == 1200 } == true, "Beste Auflösung zuerst")

    let small = box.home.appending(path: "Pictures/See klein.jpg")
    var item = box.item(small, .personalFile); item.companion = original
    var other = box.item(original, .personalFile); other.companion = small
    expect(box.service.remove([item, other]).removed.isEmpty, "Nie die ganze Gruppe")
    expect(box.service.remove([item]).removed.count == 1 && exists(original), "Einzelnes Foto entfernt")
}

section("Papierkorb leeren löscht nur Angezeigtes") { box in
    let one = box.file("Home/.Trash/alt.txt", bytes(10_000, seed: 1)), folder = box.file("Home/.Trash/Ordner/tief.txt").deletingLastPathComponent()
    let outside = box.file("Home/Documents/wichtig.txt")
    try FileManager.default.createSymbolicLink(at: box.places.trash.appending(path: "Verweis"), withDestinationURL: box.home.appending(path: "Documents"))
    let emptier = TrashEmptier(places: box.places)
    let shown = emptier.contents() ?? []
    expect(shown.count == 3, "Inhalt gelesen")
    let later = box.file("Home/.Trash/spaeter.txt")
    let foreign = TrashItem(url: outside, bytes: 1, stamp: FileStamp(url: outside)!)
    let sneaky = TrashItem(url: box.places.trash.appending(path: "../Documents/wichtig.txt"), bytes: 1, stamp: FileStamp(url: outside)!)
    let report = emptier.delete(shown + [foreign, sneaky])
    expect(!exists(one) && !exists(folder), "Angezeigtes gelöscht")
    expect(exists(later), "Später Hinzugekommenes bleibt")
    expect(exists(outside) && report.failed == 2, "Außerhalb des Papierkorbs wird nie gelöscht")
    expect(report.deleted.count == 3, "Bericht stimmt")
}

section("Sitzungen und geleerter Papierkorb") { box in
    let service = box.service
    let report = service.remove([box.item(box.file("Home/Documents/a.txt"), .personalFile), box.item(box.file("Home/Documents/b.txt"), .personalFile)])
    try service.history.markEmptied([report.removed[0].trashPath], at: Date())
    let sessions = SessionReport.group(HistoryStore(places: box.places).entries)
    expect(sessions.count == 1 && sessions[0].entries.count == 2, "Eine Sitzung")
    expect(sessions[0].entries.count { $0.canRestore } == 1, "Gelöschtes lässt sich nicht zurücklegen")
    // Verlauf der ersten Version ohne die neuen Felder
    let old = #"[{"id":"8E1F2C1B-8D0E-4E25-9C6C-0C0A3B1D5B11","date":700000000,"title":"Alt","originalPath":"/a","trashPath":"/b","bytes":5,"stamp":{"device":1,"inode":2,"isDirectory":false,"size":5,"modified":1}}]"#
    box.file("Home/Library/Application Support/Abu Cleaner/verlauf.json", Data(old.utf8))
    expect(HistoryStore(places: box.places).entries.count == 1, "Alter Verlauf bleibt lesbar")
}

section("Speicherplatz-Verlauf") { box in
    let store = SpaceHistory(places: box.places), day = 86_400.0, start = Date(timeIntervalSince1970: 1_790_000_000)
    for step in 0..<3 { store.record(VolumeInfo(total: 100, available: Int64(50 + step * 10)), at: start.addingTimeInterval(Double(step) * day)) }
    store.record(VolumeInfo(total: 100, available: 90), at: start.addingTimeInterval(2 * day + 60))
    let samples = SpaceHistory(places: box.places).samples
    expect(samples.map(\.available) == [50, 60, 90], "Ein Wert pro Tag: \(samples.map(\.available))")
    expect(SpaceHistory.change(in: samples, days: 30, now: start.addingTimeInterval(2 * day + 60))?.bytes == 40, "Veränderung")
}

section("Temporäre Dateien und Vorschläge") { box in
    let big = bytes(1_500_000, seed: 3)
    box.file("Temp/rest.bin", big, ageInDays: 20)
    box.file("Temp/frisch.bin", big, ageInDays: 1)
    box.file("Temp/com.apple.dienst", big, ageInDays: 20)
    box.file("Home/Downloads/Alt.dmg", big, ageInDays: 40)
    let items = try CleanupScanner(places: box.places).scan(running: [], meter: ScanMeter())
    expect(items.filter { $0.kind == .temporary }.map(\.title) == ["rest.bin"], "Nur Altes: \(items.map(\.title))")
    let list = Advisor.suggestions(cleanup: items, map: nil, trash: [], apps: [], appSizes: [:])
    expect(list.map(\.kind) == [.rebuildable, .installers] && list[0].risk == .low, "Vorschläge nach Risiko: \(list.map(\.kind))")
    expect(Advisor.suggestions(cleanup: [], map: nil, trash: nil, apps: [], appSizes: [:]).isEmpty, "Ohne Anlass kein Vorschlag")
    refuses(.outsideAllowedArea, "Tief im Temp-Ordner") { try box.policy.check(box.file("Temp/Ordner/x"), scope: .cleanup) }
}

func fillGuided(_ box: Sandbox) {
    let big = bytes(1_200_000, seed: 1)
    box.file("Home/Library/Caches/com.beispiel.musik/daten", big)
    box.file("Home/Library/Caches/com.beispiel.offen/daten", big)
    box.file("Home/Library/Caches/Google/daten", big)
    box.file("Home/Library/Caches/Homebrew/daten", big)
    box.file("Home/Library/Caches/JetBrains/daten", big)
    box.file("Home/Library/Caches/com.apple.Safari/daten", big)
    box.file("Home/Library/Caches/com.beispiel.klein/daten", bytes(200_000, seed: 2))
    box.file("Home/Library/Logs/Notenblatt/lauf.log", big)
    box.file("Home/.npm/_cacache/daten", big)
    box.file("Temp/rest.bin", big, ageInDays: 20)
    box.file("Home/Downloads/Alt.dmg", bytes(1_300_000, seed: 3), ageInDays: 40)
    box.file("Home/Documents/Alt Kopie.dmg", bytes(1_300_000, seed: 3), ageInDays: 40)
    box.file("Home/Downloads/Rest.crdownload", bytes(1_100_000, seed: 4), ageInDays: 20)
    box.file("Home/Documents/Vertrag.pdf", bytes(1_500_000, seed: 5), ageInDays: 50)
    box.file("Home/Downloads/Vertrag (1).pdf", bytes(1_500_000, seed: 5))
    box.file("Home/.Trash/alt.txt", bytes(10_000, seed: 6))
    for (name, program) in [("tot", "/gibt/es/nicht"), ("extern", "/Volumes/Weg/dienst")] {
        box.file("Home/Library/LaunchAgents/de.beispiel.\(name).plist",
                 try! PropertyListSerialization.data(fromPropertyList: ["Label": "de.beispiel.\(name)", "Program": program], format: .xml, options: 0))
    }
}
let openApp = [RunningApp(bundleID: "com.beispiel.offen", name: "Offen")]
extension Sandbox {
    func guided(_ mode: CleanMode, developer: Bool = true) throws -> GuidedFindings {
        try GuidedScanner(places: places).scan(mode, running: openApp, includesDeveloper: developer, meter: ScanMeter())
    }
    var cleaner: GuidedCleaner { GuidedCleaner(service: service, emptier: TrashEmptier(places: places)) }
}
extension GuidedFindings {
    func names(_ kind: GuidedGroup.Kind) -> Set<String> { Set(groups.first { $0.kind == kind }?.items.map(\.url.lastPathComponent) ?? []) }
}

section("Geführt: Schnell") { box in
    fillGuided(box)
    let found = try box.guided(.quick)
    expect(found.groups.map(\.kind) == [.caches, .logs, .temporary, .partials, .installers, .trash], "Bereiche: \(found.groups.map(\.kind))")
    expect(found.names(.caches) == ["com.beispiel.musik", "Google"], "Zwischenspeicher: \(found.names(.caches))")
    expect(found.busyApps == ["Offen"] && found.busyBytes > 1_000_000, "Laufendes Programm bleibt außen vor")
    let chosen = Set(found.preselection.map(\.lastPathComponent))
    expect(chosen == ["com.beispiel.musik", "Google", "Notenblatt", "rest.bin", "Rest.crdownload"], "Vorauswahl: \(chosen)")
    expect(!found.isPartial && found.trashIsReadable, "Vollständig")
    let late = try GuidedScanner(places: box.places, quickLimit: -1).scan(.quick, running: [], includesDeveloper: true, meter: ScanMeter())
    expect(late.isPartial && late.names(.caches).isEmpty, "Nach Ablauf der Zeit als unvollständig gemeldet")
}

section("Geführt: Gründlich") { box in
    fillGuided(box)
    let found = try box.guided(.thorough)
    expect(found.names(.caches) == ["com.beispiel.musik", "com.beispiel.klein", "Google", "Homebrew", "JetBrains"], "Zwischenspeicher: \(found.names(.caches))")
    expect(found.names(.developer) == ["_cacache"], "Entwicklerdaten")
    expect(try box.guided(.thorough, developer: false).names(.developer).isEmpty, "Einfacher Modus ohne Entwicklerdaten")
    expect(found.names(.startup) == ["de.beispiel.tot.plist"], "Verwaister Autostart: \(found.names(.startup))")
    expect(found.names(.duplicates) == ["Vertrag (1).pdf"], "Kopie statt Original, nichts doppelt gelistet: \(found.names(.duplicates))")
    let chosen = Set(found.preselection.map(\.lastPathComponent))
    expect(chosen.isDisjoint(with: ["JetBrains", "Alt.dmg", "Vertrag (1).pdf", "alt.txt"]), "Persönliches ist nicht vorausgewählt: \(chosen)")
    expect(Set(found.items.map(\.url)).count == found.items.count, "Jedes Objekt nur einmal")
}

section("Geführt: Bereinigen, freigeben, zurücklegen") { box in
    fillGuided(box)
    let found = try box.guided(.thorough), before = found.items.count
    expect(found.items.allSatisfy { exists($0.url) }, "Suche verändert nichts")
    let safe = found.items.filter { found.preselection.contains($0.url) }
    let report = box.cleaner.run(safe, running: openApp, meter: ScanMeter())
    expect(report.removal.failed.isEmpty && report.removal.removed.count == safe.count && report.trash.deleted.isEmpty, "Auswahl verschoben: \(report.removal.failed.map(\.message))")
    expect(found.items.filter { !found.preselection.contains($0.url) }.allSatisfy { exists($0.url) } && before > safe.count, "Nicht Gewähltes bleibt")
    let back = report.removal.removed[0]
    try box.service.restore(back)
    let freed = box.cleaner.release(report.removal.removed, meter: ScanMeter())
    expect(freed.deleted.count == safe.count - 1 && freed.failed == 0, "Nur Aufgeräumtes gelöscht: \(freed)")
    expect(exists(URL(filePath: back.originalPath)) && exists(box.places.trash.appending(path: "alt.txt")), "Zurückgelegtes und fremder Papierkorb-Inhalt bleiben")
    expect(box.history.entries.count { $0.canRestore } == 0, "Verlauf weiß, was gelöscht ist")
}

section("Geführt: Papierkorb und Kopien nur auf Wunsch") { box in
    fillGuided(box)
    let found = try box.guided(.thorough)
    let report = box.cleaner.run(found.items, running: [], meter: ScanMeter())
    expect(report.removal.failed.isEmpty, "Alles gewählt: \(report.removal.failed.map { "\($0.item.title): \($0.message)" })")
    expect(report.trash.deleted.count == 1 && !exists(box.places.trash.appending(path: "alt.txt")), "Papierkorb-Inhalt gelöscht")
    expect(exists(box.home.appending(path: "Documents/Vertrag.pdf")) && exists(box.home.appending(path: "Documents/Alt Kopie.dmg")), "Je eine Fassung bleibt")
    expect(exists(box.home.appending(path: "Library/Caches/com.beispiel.offen")), "Daten des laufenden Programms bleiben")
}

section("Geführt: nichts da, Fehler, Abbruch") { box in
    for mode in CleanMode.allCases { expect(try box.guided(mode).groups.isEmpty, "Leer: \(mode)") }
    fillGuided(box)
    let found = try box.guided(.quick), safe = found.items.filter { found.preselection.contains($0.url) }
    // Verschwunden, verändert, gesperrt und inzwischen in Benutzung
    let locked = box.home.appending(path: "Library/Logs")
    try FileManager.default.removeItem(at: box.root.appending(path: "Temp/rest.bin"))
    box.file("Home/Downloads/Rest.crdownload", bytes(1_100_001, seed: 8))
    chmod(locked.path, 0o555); defer { chmod(locked.path, 0o755) }
    let report = box.cleaner.run(safe, running: [RunningApp(bundleID: "com.google.Chrome", name: "Google Chrome")], meter: ScanMeter())
    expect(report.removal.removed.map(\.title) == ["com.beispiel.musik: Zwischenspeicher"], "Rest läuft weiter: \(report.removal.removed.map(\.title))")
    expect(report.removal.failed.count == 4, "Vier Gründe: \(report.removal.failed.map(\.message))")
    expect(exists(box.home.appending(path: "Library/Logs/Notenblatt")), "Gesperrtes bleibt")

    final class Box<T>: @unchecked Sendable { var value: T?; var error: Error? }
    func wait<T: Sendable>(cancelling: Bool, _ work: @escaping @Sendable () throws -> T) -> Box<T> {
        let done = DispatchSemaphore(value: 0), result = Box<T>()
        let task = Task.detached {
            while cancelling, !Task.isCancelled { usleep(500) }
            do { result.value = try work() } catch { result.error = error }
            done.signal()
        }
        if cancelling { task.cancel() }
        done.wait()
        return result
    }
    let places = box.places, cleaner = box.cleaner, rest = try box.guided(.thorough).items
    for mode in CleanMode.allCases {
        let stopped = wait(cancelling: true) { try GuidedScanner(places: places).scan(mode, running: [], includesDeveloper: true, meter: ScanMeter()) }
        expect(stopped.value == nil && stopped.error is CancellationError, "Suche bricht ab: \(mode)")
    }
    let halted = wait(cancelling: true) { cleaner.run(rest, running: [], meter: ScanMeter()) }.value
    expect(halted?.wasStopped == true && halted?.didAnything == false && rest.allSatisfy { exists($0.url) }, "Abbruch rührt nichts mehr an")
    // Abbruch nach dem zweiten Objekt: Das Erledigte ist verzeichnet, der Rest bleibt liegen.
    struct StoppingTrasher: Trasher {
        let inner: FolderTrasher, count = Box<Int>()
        func trash(_ url: URL) throws -> URL {
            count.value = (count.value ?? 0) + 1
            if count.value == 2 { withUnsafeCurrentTask { $0?.cancel() } }
            return try inner.trash(url)
        }
    }
    chmod(locked.path, 0o755)
    let service = RemovalService(policy: box.policy, trasher: StoppingTrasher(inner: FolderTrasher(folder: places.trash)), history: box.history)
    let half = wait(cancelling: false) { GuidedCleaner(service: service, emptier: TrashEmptier(places: places)).run(rest, running: [], meter: ScanMeter()) }.value
    expect(half?.removal.removed.count == 2 && half?.wasStopped == true && half?.trash.deleted.isEmpty == true, "Mittendrin angehalten")
    expect(rest.count { exists($0.url) } == rest.count - 2, "Rest bleibt liegen")
    for entry in half?.removal.removed ?? [] { try box.service.restore(entry) }
    expect(rest.allSatisfy { exists($0.url) }, "Alles zurückgelegt")
}

section("Duplikate") { box in
    let content = bytes(300_000, seed: 7)
    let original = box.file("Home/Documents/Vertrag.pdf", content, ageInDays: 50)
    let copy = box.file("Home/Downloads/Vertrag (1).pdf", content)
    var similar = content; similar[150_000] ^= 1 // gleiche Größe, gleicher Anfang, gleiches Ende
    box.file("Home/Documents/Fast gleich.pdf", similar)
    box.file("Home/Documents/projekt/node_modules/x.pdf", content)
    let clone = box.home.appending(path: "Documents/Klon.pdf")
    expect(clonefile(original.path, clone.path, 0) == 0, "APFS-Klon anlegen")
    let hard = box.home.appending(path: "Documents/Hart.pdf")
    expect(link(copy.path, hard.path) == 0, "Harten Link anlegen")

    let result = try DuplicateScanner(places: box.places).scan(root: box.home, minimumBytes: 100_000, meter: ScanMeter())
    expect(result.groups.count == 1, "Eine Gruppe: \(result.groups.count)")
    guard let group = result.groups.first else { return }
    expect(group.files.count == 3, "Drei Dateien, harter Link zählt einmal: \(group.files.map { $0.url.lastPathComponent })")
    expect(!group.files.contains { $0.url.lastPathComponent == "Fast gleich.pdf" }, "Fast gleiche Datei ausgeschlossen")
    expect(group.clones == [original, clone], "Klone erkannt: \(group.clones.map(\.lastPathComponent))")
    expect(group.savings(removing: [clone]) == 0, "Klon spart nichts")
    expect(["Vertrag.pdf", "Klon.pdf"].contains(group.suggestedKeeper.lastPathComponent), "Original vorgeschlagen")
}

section("Duplikate: Letzte Kopie ist geschützt") { box in
    let content = bytes(200_000, seed: 9)
    let a = box.file("Home/Documents/a.bin", content), b = box.file("Home/Documents/b.bin", content)
    let both = box.service.remove([box.item(a, .personalFile, twin: b), box.item(b, .personalFile, twin: a)])
    expect(both.removed.isEmpty && exists(a) && exists(b), "Nie beide Kopien")
    let item = box.item(a, .personalFile, twin: b)
    var other = content; other[100_000] ^= 1
    try other.write(to: b)
    expect(box.service.remove([item]).removed.isEmpty && exists(a), "Zwilling verändert: nichts entfernt")
    try content.write(to: b)
    expect(box.service.remove([item]).removed.count == 1 && exists(b), "Identisch: nur eine entfernt")
}

section("Apps und Reste") { box in
    let url = box.app("Notizblock", "de.beispiel.notiz")
    box.app("Notizblock Beta", "de.beispiel.notiz.beta")
    box.app("Safari", "com.apple.Safari")
    box.app("Werkzeug", "de.beispiel.werkzeug", in: "Applications/Sammlung")
    for path in ["Preferences/de.beispiel.notiz.plist", "Caches/de.beispiel.notiz/a", "Application Support/Notizblock/daten",
                 "Preferences/de.beispiel.notiz.beta.plist", "Preferences/de.beispiel.notizen.plist", "Caches/com.apple.Safari/a",
                 "Group Containers/ABC123.de.beispiel.notiz/a", "Preferences/de.beispiel.notiz.anderes.plist",
                 "Application Support/Notizblock Pro/daten", "Saved Application State/de.beispiel.notiz.savedState/a"] {
        box.file("Home/Library/" + path)
    }
    let scanner = AppScanner(places: box.places)
    let apps = scanner.installed()
    expect(apps.map(\.name) == ["Notizblock", "Notizblock Beta", "Werkzeug"], "Apps ohne Apple: \(apps.map(\.name))")
    guard let app = apps.first(where: { $0.url == url }) else { return expect(false, "App gefunden") }
    let rest = try scanner.leftovers(of: app, among: apps, meter: ScanMeter())
    let safe = Set(rest.filter(\.isSafeDefault).map { $0.url.lastPathComponent })
    expect(safe == ["de.beispiel.notiz.plist", "de.beispiel.notiz", "de.beispiel.notiz.savedState"], "Vorausgewählt: \(safe)")
    let review = Set(rest.filter { !$0.isSafeDefault }.map { $0.url.lastPathComponent })
    expect(review == ["Notizblock", "ABC123.de.beispiel.notiz", "de.beispiel.notiz.anderes.plist"], "Zu prüfen: \(review)")
    let report = box.service.remove([box.item(url, .app)] + rest.filter(\.isSafeDefault).map { box.item($0.url, .leftover) })
    expect(report.removed.count == 4 && report.failed.isEmpty, "Deinstallation: \(report.failed.map(\.message))")
    try box.service.restore(report.removed[0])
    expect(exists(url.appending(path: "Contents/Info.plist")), "App zurückgelegt")

    box.app("Notizblock", "de.beispiel.notiz", in: "Applications/Alt")
    let twice = scanner.installed()
    expect(try scanner.leftovers(of: app, among: twice, meter: ScanMeter()).isEmpty, "Zweite Installation schützt Daten")
}

section("Bleibt das Programm liegen, bleiben auch seine Dateien") { box in
    let app = box.app("Notizblock", "de.beispiel.notiz")
    let settings = box.file("Home/Library/Preferences/de.beispiel.notiz.plist")
    struct Denied: Trasher {
        let inner: FolderTrasher
        func trash(_ url: URL) throws -> URL {
            if url.pathExtension == "app" { throw CocoaError(.fileWriteNoPermission) }
            return try inner.trash(url)
        }
    }
    let service = RemovalService(policy: box.policy, trasher: Denied(inner: FolderTrasher(folder: box.places.trash)), history: box.history)
    let report = service.remove([box.item(settings, .leftover), box.item(app, .app)])
    expect(report.removed.isEmpty && exists(settings) && exists(app), "Nichts entfernt")
    expect(report.failed.count == 2 && report.failed.allSatisfy(\.needsPermission), "Beides kann der Finder nachholen")
}

/// Ein Programm, das sich wie eines vom App Store verhält: Der eigene Benutzer darf es nicht verschieben.
func protect(_ url: URL) { chmod(url.path, 0o555) }
/// Spielt den Finder samt Passwortabfrage.
struct FakeFinder: PrivilegedMover {
    let inner: FolderTrasher
    var refusal: Obstacle?
    func trash(_ url: URL) throws -> URL {
        if let refusal { throw refusal }
        chmod(url.path, 0o755)
        let target = try inner.trash(url)
        chmod(target.path, 0o555)
        return target
    }
    func move(_ url: URL, into folder: URL) throws {
        if let refusal { throw refusal }
        chmod(url.path, 0o755)
        let target = folder.appending(path: url.lastPathComponent)
        try FileManager.default.moveItem(at: url, to: target)
        chmod(target.path, 0o555)
    }
}

section("Programme, die nicht dem eigenen Benutzer gehören") { box in
    let inner = FolderTrasher(folder: box.places.trash)
    let app = box.app("Notizblock", "de.beispiel.notiz"), settings = box.file("Home/Library/Preferences/de.beispiel.notiz.plist")
    protect(app)
    defer { chmod(app.path, 0o755) }
    expect(Obstacle.of(app, scope: .app) == .owner, "Erkannt")
    let items = [box.item(settings, .leftover), box.item(app, .app)]

    // So war es vorher: Ohne den Finder scheitert es, egal was unter „App-Verwaltung“ steht.
    var service = RemovalService(policy: box.policy, trasher: inner, history: box.history)
    let before = service.remove(items)
    expect(before.removed.isEmpty && before.failed.count == 2 && before.failed.allSatisfy { $0.obstacle == .owner && $0.needsPermission }, "Ohne Finder: \(before.failed.map(\.message))")
    expect(before.failed.first?.message.text.contains("Administrator-Passwort") == true, "Grund genannt")

    for refusal in [Obstacle.cancelled, .automation, .finder(-10010)] {
        service.helper = FakeFinder(inner: inner, refusal: refusal)
        let report = service.remove(items)
        expect(report.removed.isEmpty && exists(app) && exists(settings) && report.failed.first?.message.text == refusal.reason.text, "Abgelehnt: \(refusal)")
        expect(report.failed.allSatisfy { $0.needsPermission == refusal.finderCanHelp }, "Neuer Versuch: \(refusal)")
        if refusal == .cancelled {
            service.helper = FakeFinder(inner: inner)
            var again = service.retry(report)
            expect(again.failed.isEmpty && again.removed.count == 2 && !exists(app) && !exists(settings), "Zweiter Versuch: \(again.failed.map(\.message))")
            for entry in again.removed { try service.restore(entry, asksFinder: true) }
            again.removed = []
            expect(exists(app) && exists(settings), "Wieder da")
        }
    }

    service.helper = FakeFinder(inner: inner)
    let report = service.remove(items)
    expect(report.removed.count == 2 && report.failed.isEmpty && !exists(app) && !exists(settings), "Mit Finder entfernt: \(report.failed.map(\.message))")
    guard let entry = report.removed.first(where: { $0.originalPath == app.path }) else { return expect(false, "Eintrag im Verlauf") }
    do { try service.restore(entry); expect(false, "Ohne Passwort zurückgelegt") } catch { expect(error as? Obstacle == .owner, "Zurücklegen braucht das Passwort: \(error)") }
    try service.restore(entry, asksFinder: true)
    expect(exists(app.appending(path: "Contents/Info.plist")) && !exists(URL(filePath: entry.trashPath)), "Mit Finder zurückgelegt")
}

section("Heißt es im Papierkorb anders, stimmt der Name danach wieder") { box in
    let app = box.app("Notizblock", "de.beispiel.notiz")
    try FileManager.default.createDirectory(at: box.places.trash.appending(path: "Notizblock.app"), withIntermediateDirectories: true)
    protect(app)
    defer { chmod(app.path, 0o755) }
    let service = RemovalService(policy: box.policy, trasher: FolderTrasher(folder: box.places.trash), history: box.history, helper: FakeFinder(inner: FolderTrasher(folder: box.places.trash)))
    let report = service.remove([box.item(app, .app)])
    guard let entry = report.removed.first else { return expect(false, "Entfernt: \(report.failed.map(\.message))") }
    expect(!entry.trashPath.hasSuffix("/Notizblock.app"), "Anderer Name im Papierkorb")
    try service.restore(entry, asksFinder: true)
    expect(exists(app.appending(path: "Contents/Info.plist")), "Alter Name")
}

section("Der Finder wird nur gefragt, wenn es nötig ist") { box in
    struct Never: PrivilegedMover {
        func trash(_ url: URL) throws -> URL { expect(false, "Finder gefragt für \(url.lastPathComponent)"); throw Obstacle.cancelled }
        func move(_ url: URL, into folder: URL) throws { expect(false, "Finder gefragt für \(url.lastPathComponent)") }
    }
    struct Protected: Trasher { func trash(_ url: URL) throws -> URL { throw CocoaError(.fileWriteNoPermission) } }
    let own = box.app("Eigenes", "de.beispiel.eigenes"), other = box.app("Anderes", "de.beispiel.anderes"), locked = box.app("Fest", "de.beispiel.fest")
    let file = box.file("Home/Documents/Film.mov")
    var service = RemovalService(policy: box.policy, trasher: FolderTrasher(folder: box.places.trash), history: box.history, helper: Never())
    let report = service.remove([box.item(own, .app)])
    expect(report.removed.count == 1, "Eigenes Programm geht direkt")
    for entry in report.removed { try service.restore(entry) }
    expect(exists(own), "Und direkt zurück")

    service = RemovalService(policy: box.policy, trasher: Protected(), history: box.history, helper: Never())
    let blocked = service.remove([box.item(other, .app)]).failed.first
    expect(blocked?.obstacle == .appManagement && blocked?.obstacle?.settings == "Privacy_AppBundles", "App-Verwaltung aus: \(String(describing: blocked?.obstacle))")
    chflags(locked.path, UInt32(UF_IMMUTABLE))
    defer { chflags(locked.path, 0) }
    let fixed = service.remove([box.item(locked, .app)]).failed.first
    expect(fixed?.obstacle == .locked && fixed?.needsPermission == false, "Geschützt: \(String(describing: fixed?.obstacle))")
    let personal = service.remove([box.item(file, .personalFile)]).failed.first
    expect(personal?.obstacle == .fullAccess && personal?.obstacle?.settings == "Privacy_AllFiles", "Persönliche Datei: \(String(describing: personal?.obstacle))")
}

section("Auftrag an den Finder") { box in
    // Empfänger ist die Prüfung selbst. So lässt sich der Auftrag ansehen, ohne dass der echte Finder etwas tut.
    final class Receiver: NSObject {
        let trash: URL
        var answer: Int32 = 0, seen: [String] = []
        init(trash: URL) { self.trash = trash }
        @objc func handle(_ event: NSAppleEventDescriptor, reply: NSAppleEventDescriptor) {
            let url = event.paramDescriptor(forKeyword: AEKeyword(keyDirectObject))?.fileURLValue
            let folder = event.paramDescriptor(forKeyword: 0x696E_7368)?.fileURLValue
            seen.append("\(url?.lastPathComponent ?? "–")>\(folder?.lastPathComponent ?? "–")")
            guard answer == 0, let url else { return reply.setParam(NSAppleEventDescriptor(int32: answer), forKeyword: AEKeyword(keyErrorNumber)) }
            try? FileManager.default.moveItem(at: url, to: (folder ?? trash).appending(path: folder == nil ? "Anders \(url.lastPathComponent)" : url.lastPathComponent))
        }
    }
    func wait<T: Sendable>(_ body: @escaping @Sendable () throws -> T) -> Result<T, Error> {
        nonisolated(unsafe) var result: Result<T, Error>?
        let done = DispatchSemaphore(value: 0)
        Thread.detachNewThread { result = Result { try body() }; done.signal() }
        let end = Date().addingTimeInterval(10)
        while done.wait(timeout: .now()) == .timedOut, Date() < end { RunLoop.main.run(until: Date().addingTimeInterval(0.02)) }
        return result ?? .failure(Obstacle.noAnswer)
    }
    let trash = box.root.appending(path: "Korb")
    try FileManager.default.createDirectory(at: trash, withIntermediateDirectories: true)
    let receiver = Receiver(trash: trash), manager = NSAppleEventManager.shared(), mover = FinderMover(receiver: getpid())
    for id: AEEventID in [0x6465_6C6F, 0x6D6F_7665] { manager.setEventHandler(receiver, andSelector: #selector(Receiver.handle), forEventClass: 0x636F_7265, andEventID: id) }
    let app = box.app("Wegwerf", "de.beispiel.wegwerf"), folder = app.deletingLastPathComponent()
    receiver.answer = -128
    if case .failure(let error) = wait({ try mover.trash(app) }) { expect(error as? Obstacle == .cancelled && exists(app), "Abgebrochen: \(error)") } else { expect(false, "Abbruch bemerkt") }
    receiver.answer = -10010
    if case .failure(let error) = wait({ try mover.trash(app) }) { expect(error as? Obstacle == .finder(-10010), "Fehler weitergegeben: \(error)") } else { expect(false, "Fehler bemerkt") }
    receiver.answer = 0
    let moved = try wait { try mover.trash(app) }.get()
    expect(moved.lastPathComponent == "Anders Wegwerf.app" && exists(moved) && !exists(app), "Neuer Name erkannt: \(moved.path)")
    try wait { try mover.move(moved, into: folder) }.get()
    expect(exists(folder.appending(path: "Anders Wegwerf.app")), "Zurück")
    expect(receiver.seen.last == "Anders Wegwerf.app>Applications", "Ziel im Auftrag: \(receiver.seen)")
    expect(FinderMover.obstacle(-1743) == .automation && FinderMover.obstacle(-1712) == .noAnswer, "Fehlernummern")
}

section("Autostart verständlich erklärt") { box in
    func agent(_ label: String, _ extra: [String: Any]) {
        let plist = try! PropertyListSerialization.data(fromPropertyList: ["Label": label].merging(extra) { $1 }, format: .xml, options: 0)
        box.file("Home/Library/LaunchAgents/\(label).plist", plist)
    }
    agent("de.weg.dienst", ["ProgramArguments": ["/gibt/es/nicht"], "RunAtLoad": true])
    agent("de.beispiel.notiz.updater", ["Program": "/bin/ls", "StartInterval": 7200])
    agent("com.apple.eigener", ["Program": "/bin/ls"])
    let app = box.app("Notizblock", "de.beispiel.notiz")
    let items = StartupScanner(places: box.places).scan(apps: AppScanner(places: box.places).installed().filter { $0.url == app })
    expect(items.count == 2 && items[0].programMissing && items[0].canRemove && !items[0].canPause, "Verwaister Eintrag zuerst")
    guard items.count == 2 else { return }
    expect(items[1].owner == "Notizblock" && items[1].purpose.text.contains("Updates") && items[1].timing.text.contains("alle 2 Stunden"),
           "Erklärung: \(items[1].owner), \(items[1].purpose), \(items[1].timing)")
    expect(StartupScanner.owner(label: "x.y", program: "/Applications/Mein Tool.app/Contents/MacOS/h", apps: []) == "Mein Tool", "Name aus Pfad")
    let zweites = box.app("Rechenheft", "de.beispiel.heft")
    let both = AppScanner(places: box.places).installed().filter { [app, zweites].contains($0.url) }
    expect(StartupScanner.owner(label: "de.beispiel.heft.helfer", program: nil, apps: both) == "Rechenheft", "Volle Kennung geht vor")
    expect(StartupScanner.owner(label: "de.beispiel.unklar", program: nil, apps: both) == "Beispiel", "Mehrere Programme eines Herstellers: nicht raten")
    let labels = StartupScanner.pausedLabels(in: "disabled services = {\n\t\"a.b\" => disabled\n\t\"c.d\" => enabled\n\t\"e.f\" => true\n}")
    expect(labels == ["a.b", "e.f"], "Angehaltene Dienste: \(labels)")
    expect(StartupScanner.command(pause: true, label: "a.b") == ["/bin/launchctl", "disable", "gui/\(getuid())/a.b"], "Befehl")
    expect(try CommandRunner.run(["/bin/echo", "hallo"]) == "hallo", "Befehl läuft")
    do { try CommandRunner.run(["/usr/bin/false"]); expect(false, "Fehler wird gemeldet") } catch { expect(true, "") }
}

section("Messen zählt harte Links einmal und bricht ab") { box in
    let a = box.file("Home/Documents/a.bin", bytes(500_000, seed: 1))
    link(a.path, box.home.appending(path: "Documents/b.bin").path)
    let size = Walker.measure(box.home.appending(path: "Documents"))
    expect(size.files == 1 && size.bytes >= 500_000 && size.bytes < 700_000, "Größe \(size.bytes)")
}

section("Systemwerte") { _ in
    let old = CPUTicks(user: .max - 9, system: 0, idle: 100, nice: 0)
    expect(CPUTicks(user: 15, system: 5, idle: 170, nice: 0).share(since: old) == 0.3, "Anteil stimmt auch nach Zählerüberlauf")
    expect(old.share(since: old) == nil, "Ohne Unterschied kein Wert")
    let before = NetworkCounters(links: [1: .init(received: 1000, sent: 500), 2: .init(received: 9000, sent: 9000)])
    let after = NetworkCounters(links: [1: .init(received: 5000, sent: 1500), 2: .init(received: 10, sent: 10), 3: .init(received: 7_000_000, sent: 1)])
    expect(after.rate(since: before, seconds: 2) == NetworkRate(down: 2000, up: 500), "Neue und zurückgesetzte Anschlüsse zählen nicht")
    expect(after.rate(since: before, seconds: 0) == nil, "Keine Rate ohne Zeit")
    let nearEnd = NetworkCounters(links: [1: .init(received: UInt64(UInt32.max) - 999, sent: 0)])
    expect(NetworkCounters(links: [1: .init(received: 1000, sent: 0)]).rate(since: nearEnd, seconds: 2)?.down == 1000, "Überlauf des Netzwerkzählers")
    let memory = SystemReader.memory()
    expect(memory.map { $0.used > 0 && $0.used <= $0.total } ?? false, "RAM plausibel")
    expect(SystemReader.cpu() != nil && SystemReader.network() != nil, "CPU und Netzwerk lesbar")
    expect(SystemReader.battery().map { (0...100).contains($0.percent) } ?? true, "Akku plausibel")
}

section("Festplattenvollzugriff") { box in
    let readable = box.file("Home/Library/Safari/x", Data([1])).deletingLastPathComponent().path, missing = box.home.appending(path: "gibt-es-nicht").path
    let locked = box.file("Home/gesperrt", Data([1]))
    try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: locked.path)
    expect(DiskAccess.isGranted(probing: [missing, readable]), "Ein fehlender Ort verdeckt den Zugriff nicht")
    expect(DiskAccess.isGranted(probing: [locked.path, missing, readable]), "Ein gesperrter Ort verdeckt den Zugriff nicht")
    expect(!DiskAccess.isGranted(probing: [missing, locked.path]) && !DiskAccess.isGranted(probing: []), "Ohne lesbaren Ort kein Zugriff")
    let real = DiskAccess.probes(.real()), present = real.filter { var info = stat(); return lstat($0, &info) == 0 }
    expect(present.count >= 3, "Mehrere Prüforte gibt es auf diesem Mac: \(present.count)")
    print("  Auf diesem Mac vorhanden: \(present.count) von \(real.count), Zugriff für diesen Test: \(DiskAccess.isGranted(.real()))")
}

/// Wartet auf eine Aufgabe, die im Hintergrund läuft.
func result<T: Sendable>(_ work: @escaping @Sendable () async throws -> T) throws -> T {
    nonisolated(unsafe) var value: Result<T, any Error>?
    let done = DispatchSemaphore(value: 0)
    Task.detached { do { value = .success(try await work()) } catch { value = .failure(error) }; done.signal() }
    guard done.wait(timeout: .now() + 60) == .success else { throw CocoaError(.userCancelled) } // hängt
    return try value!.get()
}

section("Mediathek: filtern und sortieren") { _ in
    typealias View = PhotoArrangement
    let all = try SamplePhotoLibrary().photos(meter: ScanMeter())
    expect(all.count > 400 && Set(all.map(\.id)).count == all.count, "Gemischte Sammlung")
    expect(View(order: .largest).apply(to: all).count == all.count, "Ohne Filter bleibt alles da")

    // Jede Kombination gegen eine unabhängig gerechnete Erwartung über die ganze Sammlung.
    let calendar = Calendar.current
    func belongs(_ photo: LibraryPhoto, _ filter: View.Filter) -> Bool {
        switch filter {
        case .all: true
        case .photos: photo.kind != .video && photo.kind != .screenshot
        case .videos: photo.kind == .video
        case .live: photo.kind == .live
        case .screenshots: photo.kind == .screenshot
        case .favorites: photo.isFavorite
        }
    }
    func rank(_ photo: LibraryPhoto, _ order: View.Order) -> Double {
        switch order {
        case .largest: photo.bytes.map(Double.init) ?? -1
        case .newest: photo.taken?.timeIntervalSince1970 ?? -.greatestFiniteMagnitude
        case .oldest: photo.taken.map { -$0.timeIntervalSince1970 } ?? -.greatestFiniteMagnitude
        case .longest: photo.kind == .video ? photo.seconds : -1
        case .sharpest: Double(photo.width * photo.height)
        }
    }
    var combinations = 0
    for filter in View.Filter.allCases {
        for period in View.periods(in: all) {
            let expected = Set(all.filter { photo in
                guard belongs(photo, filter) else { return false }
                switch period {
                case .any: return true
                case .undated: return photo.taken == nil
                case .year(let year): return photo.taken.map { calendar.component(.year, from: $0) } == year
                }
            }.map(\.id))
            for order in View.Order.allCases {
                let shown = View(filter: filter, period: period, order: order).apply(to: all), ranks = shown.map { rank($0, order) }
                expect(shown.count == expected.count && Set(shown.map(\.id)) == expected, "\(filter), \(period), \(order): richtige Auswahl")
                expect(zip(ranks, ranks.dropFirst()).allSatisfy { $0 >= $1 }, "\(filter), \(period), \(order): durchgehend sortiert")
                expect(View(filter: filter, period: period, order: order).apply(to: all.shuffled()) == shown, "\(filter), \(period), \(order): unabhängig von der Ladereihenfolge")
                combinations += 1
            }
        }
    }
    print("  \(combinations) Kombinationen aus Art, Jahr und Reihenfolge")
    let largest = View(order: .largest).apply(to: all)
    expect(largest[0].bytes == all.compactMap(\.bytes).max(), "Das größte Objekt der ganzen Sammlung steht vorn")
    expect(largest.last?.bytes == nil && largest.contains { $0.kind == .video } && largest.contains { $0.kind == .photo }, "Unbekannte Größe am Ende, Fotos und Videos gemeinsam sortiert")
    expect(View(order: .oldest).apply(to: all).last?.taken == nil && View(order: .newest).apply(to: all).last?.taken == nil, "Ohne Datum immer am Ende")

    let counts = View.filters(in: all)
    expect(counts.first?.count == all.count && counts.allSatisfy { row in row.count == all.count { belongs($0, row.filter) } }, "Anzahl je Art")
    let stills = all.filter { $0.kind == .photo && !$0.isFavorite }.map { LibraryPhoto(id: $0.id, kind: .photo, taken: $0.taken, width: $0.width, height: $0.height) }
    expect(View.filters(in: stills).map(\.filter) == [.all, .photos], "Leere Arten stehen nicht zur Wahl")
    expect(!View.orders(in: stills).contains(.largest) && !View.orders(in: stills).contains(.longest), "Größe und Länge nur, wenn bekannt")

    var many: [LibraryPhoto] = []
    for index in 0..<30_000 {
        let taken = Date(timeIntervalSince1970: Double(index * 7_919 % 90_000) * 9_000), bytes = Int64(index * 104_729 % 1_000_003)
        many.append(LibraryPhoto(id: String(index), kind: index % 5 == 0 ? .video : .photo, taken: taken, width: 4032, height: 3024, bytes: bytes))
    }
    let start = Date(), sorted = View(filter: .videos, order: .largest).apply(to: many)
    expect(sorted.count == 6_000, "Große Sammlung")
    print("  30.000 Objekte in \(Int(Date().timeIntervalSince(start) * 1000)) ms (ungeglättete Prüffassung)")
}

section("Mediathek: Kopien") { _ in
    let library = SamplePhotoLibrary(), found = try result { try await PhotoCopyFinder(library: library).scan(meter: ScanMeter()) }
    let planned = found.photos.groups.filter { !$0.id.hasPrefix("x") }, groups = Dictionary(uniqueKeysWithValues: planned.map { (String($0.id.prefix(1)), $0) })
    expect(planned.count == 4, "Alle vier vorbereiteten Gruppen: \(planned.map(\.id))")
    print("  Dazu \(found.photos.groups.count - planned.count) zufällig ähnliche Gruppen")
    for (name, size) in [("a", 3), ("c", 2), ("d", 2)] {
        expect(groups[name]?.photos.count == size && groups[name]?.isSameShot == true, "\(name): alle Fassungen derselben Aufnahme")
        expect(groups[name]?.best.id == name + "0" && groups[name]?.copies.contains(name + "0") == false, "\(name): die größte bleibt")
    }
    expect(groups["b"]?.photos.count == 3 && groups["b"]?.copies.isEmpty == true, "Ähnliche werden gezeigt, aber nie von selbst ausgewählt")
    expect(found.photos.groups.allSatisfy { group in group.photos.allSatisfy { $0.kind == .photo || $0.kind == .live } }, "Keine Videos oder Bildschirmfotos")
    expect(found.groups.allSatisfy { $0.copies.isEmpty || ["a", "c", "d", "v"].contains(String($0.id.prefix(1))) }, "Sonst gilt nichts als Kopie")
    expect(found.photos.groups.prefix(3).allSatisfy(\.isSameShot) && found.photos.groups.dropFirst(3).allSatisfy { !$0.isSameShot }, "Sichere Kopien stehen oben")
    expect(found.photos.unseen == 0 && found.photos.examined > 200, "Alles angesehen")

    // Videos, eigener Bereich
    let films = found.videos, everything = try library.photos(meter: ScanMeter())
    expect(films.examined == everything.count { $0.kind == .video } && films.unseen == 0, "Alle Videos angesehen: \(films.examined)")
    expect(films.groups.allSatisfy { $0.photos.allSatisfy { $0.kind == .video } }, "Im Videobereich nur Videos")
    expect(films.groups.first?.photos.map(\.id) == ["v0", "v1"] && films.groups.first?.copies == ["v1"], "Kopie eines Videos: die größere bleibt")
    expect(films.groups.first { $0.id.hasPrefix("w") }.map { $0.photos.count == 2 && $0.copies.isEmpty } == true, "Ähnliche Videos: gezeigt, nie von selbst ausgewählt")
    expect(!films.groups.contains { $0.photos.contains { $0.id == "t0" } }, "Ein gekürztes Video ist keine Kopie")
    expect(films.groups.dropFirst().allSatisfy { !$0.isSameShot }, "Sonst gilt kein Video als Kopie")

    let day = Date(timeIntervalSince1970: 1_700_000_000), close = SimilarPhotoScanner.Match(index: 1, bits: 1, distance: 0.03)
    func photo(_ width: Int, after seconds: Double = 0, favorite: Bool = false, dated: Bool = true) -> LibraryPhoto {
        LibraryPhoto(id: "p", kind: .photo, taken: dated ? day.addingTimeInterval(seconds) : nil, width: width, height: width * 3 / 4, isFavorite: favorite)
    }
    let best = photo(4000)
    expect(PhotoCopyFinder.isSameShot(photo(2000), best, close), "Kleinere Fassung zur selben Zeit")
    expect(PhotoCopyFinder.isSameShot(photo(2000, after: 0.4), best, close), "Gerundete Zeit bei kleinerer Fassung")
    expect(!PhotoCopyFinder.isSameShot(photo(4000, after: 0.4), best, close), "Zwei Auslöser kurz nacheinander sind keine Kopie")
    expect(!PhotoCopyFinder.isSameShot(photo(2000, after: 5), best, close), "Andere Zeit ist keine Kopie")
    expect(!PhotoCopyFinder.isSameShot(photo(2000, dated: false), best, close), "Ohne Datum keine Kopie")
    func film(_ width: Int, _ seconds: Double, after: Double = 0) -> LibraryPhoto { LibraryPhoto(id: "f", kind: .video, taken: day.addingTimeInterval(after), width: width, height: width * 9 / 16, seconds: seconds) }
    expect(PhotoCopyFinder.isSameShot(film(1920, 60.05), film(3840, 60), close), "Kleiner gerechnetes Video")
    expect(!PhotoCopyFinder.isSameShot(film(1920, 58), film(3840, 60), close), "Andere Länge ist keine Kopie")
    expect(!PhotoCopyFinder.isSameShot(film(3840, 60, after: 0.4), film(3840, 60), close), "Zwei Videos kurz nacheinander")
    expect(PhotoCopyFinder.isAlike(film(1920, 60.4), film(3840, 60), hash: 0xFFFF_0000) && !PhotoCopyFinder.isAlike(film(1920, 61), film(3840, 60), hash: 0xFFFF_0000), "Ähnlich nur bei etwa gleicher Länge")
    expect(!PhotoCopyFinder.isAlike(film(1920, 60.4), film(3840, 60), hash: 0), "Schwarzer Anfang sagt nichts aus")
    expect(PhotoCopyGroup(photos: [best, photo(2000, favorite: true)], isSameShot: true).copies.isEmpty, "Favoriten nie von selbst")
    expect(!PhotoCopyFinder.isSameShot(photo(2000), best, .init(index: 1, bits: 9, distance: 0.3)), "Nur ähnlich ist keine Kopie")

    let gone = try result { try await library.delete(["a1", "x000"]) }, left = try library.photos(meter: ScanMeter())
    expect(gone == ["a1", "x000"] && !left.contains { gone.contains($0.id) }, "Gelöscht wird genau die Auswahl")
    let refusing = SamplePhotoLibrary(answer: .no), before = try refusing.photos(meter: ScanMeter()).count
    do { _ = try result { try await refusing.delete(["a1"]) }; expect(false, "Abgelehnt") } catch { expect(error is CancellationError, "Abgelehnte Rückfrage") }
    expect(try refusing.photos(meter: ScanMeter()).count == before, "Abgelehnt: nichts gelöscht")
}

section("iCloud Drive: finden, filtern, sortieren") { box in
    let drive = "Home/Library/Mobile Documents/com~apple~CloudDocs"
    func cloudOnly(_ path: String, _ size: UInt64, days: Double) {
        let url = box.file(path, Data())
        let handle = try! FileHandle(forWritingTo: url)
        try! handle.truncate(atOffset: size); try! handle.close()
        try! FileManager.default.setAttributes([.modificationDate: Date().addingTimeInterval(-days * 86_400)], ofItemAtPath: url.path)
    }
    let cloud = CloudDrive(places: box.places, probe: SampleCloudProbe()), meter = ScanMeter()
    expect(try cloud.scan(meter: meter).access == .off, "Ohne iCloud Drive: ausgeschaltet statt leer")

    cloudOnly("\(drive)/Videos/Fest.mov", 3_000_000_000, days: 10)
    cloudOnly("\(drive)/Archiv.zip", 900_000_000, days: 500)
    cloudOnly("Home/Library/Mobile Documents/com~apple~Keynote/Documents/Vortrag.key", 50_000_000, days: 3)
    cloudOnly("Home/Library/Mobile Documents/iCloud~com~example~spiel/Documents/stand.bin", 800_000_000, days: 3)
    cloudOnly("\(drive)/Shared with me/Fremd.mov", 700_000_000, days: 3)
    let local = box.file("\(drive)/Videos/Balkon.mov", bytes(2_000_000, seed: 3), ageInDays: 40)
    let pending = box.file("\(drive)/not uploaded.pdf", bytes(1_500_000, seed: 4), ageInDays: 1)
    let shared = box.file("\(drive)/Shared/Probe.wav", bytes(1_200_000, seed: 5), ageInDays: 90)
    box.file("\(drive)/klein.txt", bytes(500, seed: 1))
    box.file("\(drive)/.Trash/alt.mov", bytes(2_000_000, seed: 1))
    box.file("\(drive)/Sammlung.photoslibrary/bild.jpg", bytes(2_000_000, seed: 1))
    box.file("Home/Documents/nur-lokal.mov", bytes(2_000_000, seed: 1))

    let listing = try cloud.scan(meter: meter), files = listing.files
    func names(_ files: [CloudFile]) -> [String] { files.map { $0.url.lastPathComponent } }
    expect(Set(names(files)) == ["Fest.mov", "Archiv.zip", "Vortrag.key", "Balkon.mov", "not uploaded.pdf", "Probe.wav"], "Genau die eigenen Dokumente: \(names(files))")
    expect(listing.foreign == 1 && listing.small == 1 && listing.smallBytes == 500 && listing.skippedFolders == 1, "Nicht Gezeigtes wird gezählt: \(listing.foreign) \(listing.small) \(listing.skippedFolders)")
    let party = files.first { $0.url.lastPathComponent == "Fest.mov" }!
    expect(party.bytes == 3_000_000_000 && party.localBytes == 0 && !party.isLocal, "Größe in iCloud, nicht auf dem Mac")

    let folders = Dictionary(uniqueKeysWithValues: files.map { ($0.url.lastPathComponent, $0.url.deletingLastPathComponent().shortPath(home: box.home)) })
    expect(folders["Fest.mov"] == "iCloud Drive/Videos" && folders["Archiv.zip"] == "iCloud Drive" && folders["Vortrag.key"] == "Keynote", "Orte heißen wie im Finder: \(folders)")

    // Alle Kombinationen gegen eine unabhängige Erwartung
    var combinations = 0
    for kind in [FileKind?.none] + FileKind.allCases.map(Optional.some) {
        for place in CloudFileArrangement.Place.allCases {
            let wanted = Set(files.filter { file in (kind == nil || FileKind.of(file.url.pathExtension) == kind) && (place == .any || (place == .mac ? file.localBytes > 0 : file.localBytes == 0)) }.map(\.url))
            for order in CloudFileArrangement.Order.allCases {
                combinations += 1
                let shown = CloudFileArrangement(kind: kind, place: place, order: order).apply(to: files.shuffled()), pairs = zip(shown, shown.dropFirst())
                expect(Set(shown.map(\.url)) == wanted && shown.count == wanted.count, "Filter \(String(describing: kind)) \(place)")
                expect(pairs.allSatisfy { a, b in
                    switch order {
                    case .largest: a.bytes >= b.bytes
                    case .newest: a.modified >= b.modified
                    case .oldest: a.modified <= b.modified
                    case .name: a.url.lastPathComponent.lowercased() <= b.url.lastPathComponent.lowercased()
                    }
                }, "Reihenfolge \(order)")
            }
        }
    }
    print("  \(combinations) Kombinationen aus Art, Ort und Reihenfolge")
    let odd = CloudFileArrangement(kind: .photo, place: .mac).fitting(files)
    expect(odd.kind == nil && odd.place == .mac, "Gibt es eine Art nicht mehr, zeigt die Ansicht wieder alles")

    // „Schreibtisch & Dokumente“ nur, wenn sie abgeglichen werden, und nichts doppelt
    struct Synced: CloudProbe {
        func state(of url: URL, info: stat) -> CloudState { CloudState(isInCloud: true, isLocal: info.st_blocks > 0) }
        func offload(_ url: URL) throws {}
    }
    try FileManager.default.createSymbolicLink(at: box.root.appending(path: "\(drive)/Documents"), withDestinationURL: box.home.appending(path: "Documents"))
    let synced = try CloudDrive(places: box.places, probe: Synced()).scan(meter: meter).files
    expect(names(synced).count { $0 == "nur-lokal.mov" } == 1 && Set(synced.map(\.url)).count == synced.count, "Abgeglichene Dokumente erscheinen genau einmal")

    // Nur vom Mac entfernen
    let policy = box.policy, balcony = files.first { $0.url.lastPathComponent == "Balkon.mov" }!, early = files.first { $0.url.lastPathComponent == "not uploaded.pdf" }!
    expect(balcony.canOffload && !early.canOffload && !party.canOffload, "Nur Hochgeladenes darf den Mac verlassen")
    let changed = files.first { $0.url.lastPathComponent == "Probe.wav" }!
    try bytes(1_300_000, seed: 9).write(to: shared)
    let report = cloud.offload([balcony, early, changed], policy: policy)
    expect(report.done == [balcony.url] && report.bytes == balcony.localBytes && report.bytes > 0, "Frei wird, was wirklich belegt war: \(report.bytes)")
    expect(report.failed.count == 2 && exists(pending) && FileStamp(url: pending)! == early.stamp && FileStamp(url: shared)!.size == 1_300_000, "Nicht Hochgeladenes und Geändertes bleibt unberührt")
    let after = try cloud.scan(meter: meter).files.first { $0.url.lastPathComponent == "Balkon.mov" }!
    expect(!after.isLocal && after.bytes == 2_000_000 && exists(local), "Bleibt in iCloud, liegt nur nicht mehr auf dem Mac")

    // Überall löschen und zurückholen
    func removal(_ file: CloudFile) -> RemovalItem { RemovalItem(url: file.url, title: Phrase(file.url.lastPathComponent), bytes: file.bytes, scope: .cloudFile, stamp: file.stamp, risk: .high, onDisk: file.localBytes) }
    let removed = box.service.remove([removal(party)])
    expect(removed.removed.count == 1 && removed.isFromCloud && removed.bytes == 3_000_000_000 && !exists(party.url), "Gelöscht, mit der Größe in iCloud")
    let session = SessionReport.group(box.history.entries)[0]
    expect(session.moved == 0 && session.fromCloud == 3_000_000_000, "Der Verlauf zählt iCloud nicht als Platz auf dem Mac")
    try box.service.restore(box.history.entries[0])
    expect(FileStamp(url: party.url)?.size == 3_000_000_000, "Zurückgeholt")
}

section("iCloud Drive: Sicherheitsregeln") { box in
    let p = box.policy, base = "Home/Library/Mobile Documents"
    for path in ["com~apple~CloudDocs/a.pdf", "com~apple~CloudDocs/Ordner/b.pdf", "com~apple~Pages/Documents/c.pages"] { try p.check(box.file("\(base)/\(path)"), scope: .cloudFile) }
    try p.check(box.file("Home/Documents/d.pdf"), scope: .cloudFile)
    for path in ["iCloud~com~example~spiel/Documents/stand.bin", "com~apple~Pages/intern.db", "com~apple~CloudDocs/.Trash/x.pdf", "com~apple~CloudDocs/a/.versteckt/x.pdf"] {
        refuses(.protectedLocation, path) { try p.check(box.file("\(base)/\(path)"), scope: .cloudFile) }
    }
    refuses(.protectedLocation, "Ordner") { try p.check(box.root.appending(path: "\(base)/com~apple~CloudDocs/Ordner"), scope: .cloudFile) }
    refuses(.protectedLocation, "iCloud Drive selbst") { try p.check(box.root.appending(path: "\(base)/com~apple~CloudDocs"), scope: .cloudFile) }
    refuses(.insidePackage, "Mediathek") { try p.check(box.file("\(base)/com~apple~CloudDocs/Bilder.photoslibrary/x.jpg"), scope: .cloudFile) }
    refuses(.protectedLocation, "Andere App-Daten") { try p.check(box.file("Home/Library/Preferences/x.plist"), scope: .cloudFile) }
    refuses(.protectedLocation, "Der bisherige Weg bleibt gesperrt") { try p.check(box.file("\(base)/com~apple~CloudDocs/a.pdf"), scope: .personalFile) }
    let link = box.root.appending(path: "\(base)/com~apple~CloudDocs/link.pdf")
    try FileManager.default.createSymbolicLink(at: link, withDestinationURL: box.file("Home/Documents/e.pdf"))
    refuses(.symlink, "Verweis") { try p.check(link, scope: .cloudFile) }
}

section("Netzwerktest") { box in
    func report(_ down: Double, _ up: Double) -> NetworkReport { NetworkReport(down: down * 1e6, up: up * 1e6) }
    expect([report(300, 90), report(60, 12), report(8, 2), report(3, 1), report(0.2, 0.1)].map(\.grade) == [.strong, .good, .fair, .weak, .weak], "Urteil")
    expect(report(300, 2).grade == .fair && report(300, 2).isHeldBackByUpload && !report(8, 90).isHeldBackByUpload, "Schwacher Upload bremst")
    expect([-50, -65, -75, -90].map { NetworkReport(down: 1, up: 1, signal: $0).signalGrade } == [.strong, .good, .fair, .weak], "Empfang")
    func parsed(_ text: String) throws -> NetworkReport? { try NetworkTest.parse(Data(text.utf8))?.0 }
    func failure(_ text: String) -> NetworkFailure? { do { _ = try parsed(text); return nil } catch { return error as? NetworkFailure } }
    expect(try parsed(#"{"dl_throughput":313685664,"ul_throughput":88034576,"base_rtt":25.5,"interface_name":"en0"}"#) == NetworkReport(down: 313_685_664, up: 88_034_576, delay: 25.5), "Ergebnis")
    expect(try parsed(#"{"dl_throughput":1000000,"ul_throughput":1000000}"#)?.delay == nil && parsed("usage: networkQuality") == nil && parsed("") == nil, "Ältere Ausgaben")
    expect(failure(#"{"error_code":-1009,"error_domain":"NSURLErrorDomain"}"#) == .offline, "Offline")
    expect(failure(#"{"error_code":-1003,"error_domain":"NSURLErrorDomain"}"#) == .unreachable && failure(#"{"error_code":-1001,"error_domain":"NSURLErrorDomain"}"#) == .unreachable, "Server nicht erreichbar")
    expect(failure(#"{"error_code":5,"error_domain":"Anderes"}"#) == .failed && failure(#"{"dl_throughput":0,"ul_throughput":0}"#) == .failed, "Fehler und leere Messung")

    func tool(_ name: String, _ script: String) throws -> NetworkTest {
        let url = box.file("Temp/\(name)", Data(("#!/bin/sh\n" + script).utf8))
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: url.path)
        return NetworkTest(tool: url.path, timeout: 1.5)
    }
    let old = try tool("alt", #"[ "$2" = "-M" ] && { echo usage; exit 1; }; echo '{"dl_throughput":7000000,"ul_throughput":2000000}'"#)
    expect(try old.run().grade == .fair, "Älteres macOS ohne „-M“")
    let long = try tool("lang", #"head -c 300000 /dev/zero | tr '\0' ' '; echo '{"dl_throughput":7000000,"ul_throughput":2000000}'"#)
    expect(try long.run().down == 7_000_000, "Lange Ausgabe blockiert nicht")
    func ending(_ test: NetworkTest) -> NetworkFailure? { do { _ = try test.run(); return nil } catch { return error as? NetworkFailure } }
    let begin = Date()
    let stuck = try tool("haengt", "exec sleep 30")
    expect(ending(stuck) == .unreachable && Date().timeIntervalSince(begin) < 4, "Hängender Test endet")
    let broken = try tool("kaputt", "exit 3")
    expect(ending(NetworkTest(tool: "/gibt/es/nicht")) == .failed && ending(broken) == .failed, "Fehlendes oder kaputtes Werkzeug")
}

section("RAM") { _ in
    expect(MemoryReport(before: 500, after: 900).freed == 0, "Mehr belegt als vorher zeigt nie einen Gewinn")
    expect(!MemoryReport(before: 1_050_000_000, after: 1_000_000_000).isNoticeable && MemoryReport(before: 900_000_000, after: 100_000_000).isNoticeable, "Rauschen gilt nicht als Erfolg")
    let processes: [(path: String, bytes: Int64)] = [("/Applications/A.app/Contents/MacOS/A", 5), ("/Applications/A.app/Contents/Frameworks/H.app/Contents/MacOS/H", 7), ("/Applications/A.app2/x", 100)]
    expect(ProcessMemory.sum(processes, inside: "/Applications/A.app") == 12, "Hilfsprozesse zählen mit, Nachbarn nicht")
    expect(ProcessMemory.all().contains { $0.path.hasSuffix("/tests") && $0.bytes > 1_000_000 }, "Eigener Speicher lesbar")
    var small = MemoryRelief(); small.limit = 128 << 20; small.settle = 0.1
    expect(try small.run() != nil, "Kleiner Durchgang misst zweimal")
    expect(MemoryRelief().limit <= 4 << 30, "Obergrenze")
}

section("Speicherkarte") { box in
    let a = FolderNode(url: box.home.appending(path: "A"), bytes: 100, files: 4, children: [FolderNode(url: box.home.appending(path: "A/B"), bytes: 70, files: 3)])
    var map = StorageMap(root: FolderNode(url: box.home, bytes: 150, files: 6, children: [a]))
    let file = box.home.appending(path: "A/B/x").path, other = box.home.appending(path: "AB/x").path
    map.remove([file], bytes: [file: 30, other: 5])
    expect(map.root.bytes == 120 && map.root.children[0].bytes == 70 && map.root.children[0].children[0].bytes == 40, "Entferntes verkleinert die Ordner darüber")
    map.remove([box.home.appending(path: "A").path], bytes: [box.home.appending(path: "A").path: 70])
    expect(map.root.bytes == 50 && map.root.children.isEmpty, "Entfernter Ordner verschwindet")
}

section("Erklärungen") { box in
    let unknown = Explanation.cleanup(.caches, url: URL(filePath: "/x/de.beispiel.app"), title: "Muster").effect
    for name in CleanupScanner.knownCaches.keys { expect(Explanation.cleanup(.caches, url: URL(filePath: "/x/\(name)"), title: "Muster").effect != unknown, "Eigener Text für \(name)") }
    let vague = Explanation.cleanup(.developer, url: URL(filePath: "/x/unbekannt"), title: "Muster").effect
    for path in SafetyPolicy.rebuildableFolders + ["Library/Developer/Xcode/iOS DeviceSupport/17.0"] {
        expect(Explanation.cleanup(.developer, url: box.home.appending(path: path), title: "Muster").effect != vague, "Eigener Text für \(path)")
    }
    let settings = Explanation.leftover(URL(filePath: "/x/Unbekannt/y"), app: "Muster").effect
    for area in SafetyPolicy.leftoverFolders where !area.hasPrefix("Preferences") { expect(Explanation.leftover(box.home.appending(path: "Library/\(area)/y"), app: "Muster").effect != settings, "Eigener Text für \(area)") }
    for name in ["JetBrains", "Google", "ms-playwright"] { expect(Explanation.cleanup(.caches, url: URL(filePath: "/x/\(name)"), title: Phrase(name)).warning != nil, "Warnung bei \(name)") }
    expect(Explanation.trash(box.home, from: nil).isFinal && Explanation.file(box.home, isInCloud: true).warning!.text.contains("allen deinen Geräten"), "Endgültiges und iCloud werden benannt")
    _ = box.file("Home/Library/Caches/de.beispiel.app/gross.db", Data(count: 90_000)); _ = box.file("Home/Library/Caches/de.beispiel.app/klein.db", Data(count: 10))
    let peek = try ContentPeek.read(box.home.appending(path: "Library/Caches/de.beispiel.app"), limit: 1)
    expect(peek?.parts.map(\.name) == ["gross.db"] && peek?.others == 1 && peek?.files == 2, "Zeigt den echten Inhalt")
}

section("Sprache") { box in
    let name = "app.abucleaner.test.\(UUID().uuidString)", store = UserDefaults(suiteName: name)!
    defer { store.removePersistentDomain(forName: name); Language.current = .german }
    expect(Language.saved(in: store) == .english && Language.saved(in: nil) == .english, "Ohne Wahl ist die App englisch")
    store.set("fr", forKey: Language.key)
    expect(Language.saved(in: store) == .english, "Unbekannte Sprache wird englisch")
    store.set(Language.german.rawValue, forKey: Language.key)
    expect(Language.saved(in: UserDefaults(suiteName: name)) == .german, "Die Wahl bleibt gespeichert")

    let sizes = P("\(1.5.formatted(.number.locale(Language.current.locale))) GB free", "\(1.5.formatted(.number.locale(Language.current.locale))) GB frei")
    expect(sizes.english == "1.5 GB free" && sizes.german == "1,5 GB frei", "Jede Fassung mit ihren Zahlen: \(sizes.english), \(sizes.german)")
    Language.current = .english
    expect(sizes.text == "1.5 GB free" && L("a", "b") == "a" && CleanupKind.caches.title == "Caches", "Englisch")
    let failure = Refusal.missing.reason
    Language.current = .german
    expect(sizes.text == "1,5 GB frei" && L("a", "b") == "b" && CleanupKind.caches.title == "Zwischenspeicher" && failure.text == "Ist nicht mehr vorhanden.", "Schon Gefundenes wechselt mit")

    // Der Verlauf steht deutsch auf der Festplatte und muss sich vollständig wiedererkennen lassen.
    var known: [Phrase] = [CleanupItem.loginItem("Muster"), CleanupKind.developer.label(for: CleanupItem.deviceSupport("17.0"))]
    for kind in CleanupKind.allCases { known.append(kind.label(for: Phrase("Muster"))) }
    known += CleanupScanner.knownCaches.values.map { CleanupKind.caches.label(for: $0) } + CleanupScanner.developerTitles.values.map { CleanupKind.developer.label(for: $0) }
    for area in SafetyPolicy.leftoverFolders {
        known.append(Leftover(url: box.home, area: AppScanner.title(of: area), bytes: 0, certainty: .exact, mayHoldUserData: false, stamp: FileStamp(url: box.home)!).title(app: "Muster"))
    }
    for phrase in known where !(phrase.english == "Muster: Caches" || phrase.english == "Muster: Logs") {
        expect(CleanupItem.phrase(from: phrase.german) == phrase, "Verlauf erkennt „\(phrase.german)“: \(CleanupItem.phrase(from: phrase.german).english)")
    }
    expect(CleanupItem.phrase(from: "Mietvertrag.pdf").english == "Mietvertrag.pdf", "Dateinamen bleiben, wie sie sind")

    // Wie in Ausgabe 2.1 gespeichert: Alte Einträge bleiben lesbar und werden übersetzt.
    let url = box.file("Home/Library/Caches/de.beispiel.app/x.db", Data(count: 10))
    let folder = url.deletingLastPathComponent()
    let report = box.service.remove([RemovalItem(url: folder, title: CleanupKind.caches.label(for: Phrase("Muster")), bytes: 10, scope: .cleanup, stamp: FileStamp(url: folder)!)])
    let saved = try String(contentsOf: box.places.support.appending(path: "verlauf.json"), encoding: .utf8)
    expect(report.removed.first?.title == "Muster: Zwischenspeicher" && saved.contains("Muster: Zwischenspeicher"), "Auf der Festplatte bleibt das Format gleich")
    expect(box.history.entries.first?.name.english == "Muster: cache", "Im Verlauf englisch")
}

if CommandLine.arguments.contains("--echter-papierkorb") {
    section("Echter Papierkorb: hin und zurück") { box in
        let url = box.file("Home/Documents/abucleaner-test-\(UUID().uuidString).txt", Data("Test".utf8))
        let service = RemovalService(policy: box.policy, trasher: SystemTrasher(), history: box.history)
        let report = service.remove([box.item(url, .personalFile)])
        expect(report.removed.count == 1, "In den Papierkorb: \(report.failed.map(\.message))")
        guard let entry = report.removed.first else { return }
        print("  Papierkorb-Ordner: \((entry.trashPath as NSString).deletingLastPathComponent)")
        try service.restore(entry)
        expect(exists(url) && !exists(URL(filePath: entry.trashPath)), "Zurückgelegt")
    }
}

print(failures == 0 ? "\n✓ \(passed) Prüfungen bestanden" : "\n✗ \(failures) fehlgeschlagen, \(passed) bestanden")
exit(failures == 0 ? 0 : 1)
