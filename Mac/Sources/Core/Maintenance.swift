import Foundation

struct MaintenanceTask: Identifiable, Sendable {
    let id: String
    let title: String
    let purpose: String
    let effect: String
    let symbol: String
    let button: String
    /// Feste Befehle ohne Administratorrechte und ohne Eingaben von außen.
    let commands: [[String]]

    static let all: [MaintenanceTask] = [
        MaintenanceTask(id: "dns", title: "Internetadressen auffrischen",
                        purpose: "Website nicht gefunden?",
                        effect: "Verbindungen bleiben bestehen.",
                        symbol: "network", button: "Auffrischen", commands: [["/usr/bin/dscacheutil", "-flushcache"]]),
        MaintenanceTask(id: "quicklook", title: "Vorschaubilder erneuern",
                        purpose: "Vorschaubilder fehlen?",
                        effect: "Sie entstehen beim nächsten Ansehen neu.",
                        symbol: "eye", button: "Erneuern",
                        commands: [["/usr/bin/qlmanage", "-r"], ["/usr/bin/qlmanage", "-r", "cache"]]),
        MaintenanceTask(id: "finder", title: "Finder neu starten",
                        purpose: "Finder hängt?",
                        effect: "Laufende Kopiervorgänge brechen ab.",
                        symbol: "macwindow", button: "Neu starten", commands: [["/usr/bin/killall", "Finder"]]),
        MaintenanceTask(id: "dock", title: "Dock neu starten",
                        purpose: "Dock hängt?",
                        effect: "Minimierte Fenster klappen auf.",
                        symbol: "dock.rectangle", button: "Neu starten", commands: [["/usr/bin/killall", "Dock"]]),
    ]
}

struct CommandFailure: LocalizedError {
    let output: String
    let status: Int32
    var errorDescription: String? {
        output.isEmpty ? "macOS meldete den Fehlercode \(status)." : output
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
