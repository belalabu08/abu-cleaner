import Foundation

struct MaintenanceTask: Identifiable, Sendable {
    let id: String
    let title: Phrase
    let purpose: Phrase
    let effect: Phrase
    let symbol: String
    let button: Phrase
    /// Feste Befehle ohne Administratorrechte und ohne Eingaben von außen.
    let commands: [[String]]

    static let all: [MaintenanceTask] = [
        MaintenanceTask(id: "dns", title: P("Refresh internet addresses", "Internetadressen auffrischen"),
                        purpose: P("Website not found?", "Website nicht gefunden?"),
                        effect: P("Your connections stay up.", "Verbindungen bleiben bestehen."),
                        symbol: "network", button: P("Refresh", "Auffrischen"), commands: [["/usr/bin/dscacheutil", "-flushcache"]]),
        MaintenanceTask(id: "quicklook", title: P("Rebuild thumbnails", "Vorschaubilder erneuern"),
                        purpose: P("Thumbnails missing?", "Vorschaubilder fehlen?"),
                        effect: P("They’re recreated the next time you look at a folder.", "Sie entstehen beim nächsten Ansehen neu."),
                        symbol: "eye", button: P("Rebuild", "Erneuern"),
                        commands: [["/usr/bin/qlmanage", "-r"], ["/usr/bin/qlmanage", "-r", "cache"]]),
        MaintenanceTask(id: "finder", title: P("Restart Finder", "Finder neu starten"),
                        purpose: P("Finder stuck?", "Finder hängt?"),
                        effect: P("Any copying in progress will stop.", "Laufende Kopiervorgänge brechen ab."),
                        symbol: "macwindow", button: P("Restart", "Neu starten"), commands: [["/usr/bin/killall", "Finder"]]),
        MaintenanceTask(id: "dock", title: P("Restart Dock", "Dock neu starten"),
                        purpose: P("Dock stuck?", "Dock hängt?"),
                        effect: P("Minimized windows will open.", "Minimierte Fenster klappen auf."),
                        symbol: "dock.rectangle", button: P("Restart", "Neu starten"), commands: [["/usr/bin/killall", "Dock"]]),
    ]
}

struct CommandFailure: LocalizedError {
    let output: String
    let status: Int32
    var errorDescription: String? {
        output.isEmpty ? L("macOS reported error code \(status).", "macOS meldete den Fehlercode \(status).") : output
    }
}

enum CommandRunner {
    @discardableResult
    static func run(_ command: [String], timeout: TimeInterval = 30) throws -> String {
        let process = Process()
        process.executableURL = URL(filePath: command[0])
        process.arguments = Array(command.dropFirst())
        let pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = pipe
        process.standardInput = FileHandle.nullDevice
        try process.run()
        let watchdog = DispatchWorkItem { if process.isRunning { process.terminate() } }
        DispatchQueue.global().asyncAfter(deadline: .now() + timeout, execute: watchdog)
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        watchdog.cancel()
        let output = String(decoding: data, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
        guard process.terminationStatus == 0 else { throw CommandFailure(output: output, status: process.terminationStatus) }
        return output
    }
}
