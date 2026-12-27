import Foundation

/// Bewegt etwas mit den Rechten, die sich die Person dafür selbst geben muss.
protocol PrivilegedMover: Trasher {
    func move(_ url: URL, into folder: URL) throws
}

/// Beauftragt den Finder. Er fragt bei Bedarf nach dem Administrator-Passwort oder nach Touch ID, Abu Cleaner bekommt davon nichts mit.
/// `NSWorkspace.recycle` reicht dafür nicht: Es verschiebt mit den Rechten der eigenen App und scheitert genauso wie `FileManager.trashItem`.
struct FinderMover: PrivilegedMover {
    /// So lange darf die Passwortabfrage offen stehen.
    static let patience: TimeInterval = 600
    /// Nur für die Prüfung: ein anderer Empfänger als der Finder.
    var receiver: pid_t?

    func trash(_ url: URL) throws -> URL {
        guard let before = FileStamp(url: url) else { throw Refusal.missing }
        // Ohne Papierkorb auf diesem Laufwerk würde der Finder endgültig löschen.
        let bin = try FileManager.default.url(for: .trashDirectory, in: .userDomainMask, appropriateFor: url, create: false)
        // Der offene Verweis folgt dem Objekt, egal unter welchem Namen es im Papierkorb landet.
        let handle = open(url.path, O_EVTONLY)
        defer { if handle >= 0 { close(handle) } }
        try send(Self.delete, url)
        if FileStamp(url: url)?.isSameObject(as: before) == true { throw Obstacle.finder(0) }
        var path = [CChar](repeating: 0, count: Int(MAXPATHLEN))
        if handle >= 0, fcntl(handle, F_GETPATH, &path) == 0 {
            let place = URL(filePath: String(decoding: path.prefix { $0 != 0 }.map(UInt8.init(bitPattern:)), as: UTF8.self))
            if FileStamp(url: place)?.isSameObject(as: before) == true { return place }
        }
        return bin.appending(path: url.lastPathComponent)
    }

    func move(_ url: URL, into folder: URL) throws {
        guard let before = FileStamp(url: url) else { throw Refusal.missing }
        try send(Self.move, url, into: folder)
        if FileStamp(url: url)?.isSameObject(as: before) == true { throw Obstacle.finder(0) }
    }

    // MARK: Apple Events an den Finder

    private static let core = code("core"), delete = code("delo"), move = code("move"), destination = code("insh")
    private static func code(_ text: String) -> FourCharCode { text.utf8.reduce(0) { $0 << 8 | FourCharCode($1) } }

    private func send(_ order: AEEventID, _ url: URL, into folder: URL? = nil) throws {
        let event = NSAppleEventDescriptor(eventClass: Self.core, eventID: order,
                                           targetDescriptor: receiver.map(NSAppleEventDescriptor.init(processIdentifier:)) ?? NSAppleEventDescriptor(bundleIdentifier: "com.apple.finder"),
                                           returnID: AEReturnID(kAutoGenerateReturnID), transactionID: AETransactionID(kAnyTransactionID))
        event.setParam(NSAppleEventDescriptor(fileURL: url), forKeyword: AEKeyword(keyDirectObject))
        if let folder { event.setParam(NSAppleEventDescriptor(fileURL: folder), forKeyword: Self.destination) }
        let answer: NSAppleEventDescriptor
        do { answer = try event.sendEvent(options: [.waitForReply, .canInteract, .canSwitchLayer], timeout: Self.patience) }
        catch { throw Self.obstacle((error as NSError).code) }
        if let problem = answer.paramDescriptor(forKeyword: AEKeyword(keyErrorNumber))?.int32Value, problem != 0 { throw Self.obstacle(Int(problem)) }
    }

    static func obstacle(_ code: Int) -> Obstacle {
        switch code {
        case -128: .cancelled
        case -1712: .noAnswer
        case -1743, -1744: .automation
        default: .finder(code)
        }
    }
}
