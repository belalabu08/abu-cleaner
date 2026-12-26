import CoreWLAN
import Foundation

/// Gesamturteil aus Download und Upload. Die Antwortzeit zählt nicht mit: Sie hängt vor allem davon ab,
/// wie weit Apples nächster Testserver entfernt ist, nicht davon, wie gut die eigene Verbindung ist.
enum NetworkGrade: Int, CaseIterable, Sendable { case weak = 1, fair, good, strong }

struct NetworkReport: Equatable, Sendable {
    /// Bit pro Sekunde.
    var down: Double
    var up: Double
    /// Millisekunden bis zum Testserver und zurück, ohne Last. Ältere macOS-Fassungen liefern sie nicht.
    var delay: Double?
    /// Empfangsstärke in dBm. `nil` bei Kabel oder wenn macOS keinen Wert liefert.
    var signal: Int?
    var isWireless = false

    var grade: NetworkGrade {
        let down = down / 1e6, up = up / 1e6
        return switch true {
        case down >= 100 && up >= 10: .strong
        case down >= 25 && up >= 3: .good
        case down >= 6 && up >= 1: .fair
        default: .weak
        }
    }
    /// Der Download allein hätte für mehr gereicht.
    var isHeldBackByUpload: Bool { NetworkReport(down: down, up: .infinity).grade.rawValue > grade.rawValue }
    var signalGrade: NetworkGrade? {
        signal.map { $0 >= -60 ? .strong : $0 >= -70 ? .good : $0 >= -80 ? .fair : .weak }
    }
}

enum NetworkFailure: Error, Equatable {
    /// Der Mac hat gerade gar keine Verbindung.
    case offline
    /// Verbunden, aber der Testserver ist nicht zu erreichen.
    case unreachable
    case failed
}

/// Misst mit `networkQuality`, dem Netzwerktest von macOS. Er lädt Zufallsdaten von Apples Servern und wieder hinauf.
struct NetworkTest: Sendable {
    var tool = "/usr/bin/networkQuality"
    /// Länger bringt kaum genauere Werte, kostet aber Datenvolumen.
    var seconds = 10
    var timeout: TimeInterval = 40

    func run() throws -> NetworkReport {
        // Ältere Fassungen kennen „-M“ nicht und antworten dann mit einer Hilfe statt mit Werten.
        guard let (measured, link) = try Self.parse(output(["-c", "-M", "\(seconds)"])) ?? Self.parse(output(["-c"])) else { throw NetworkFailure.failed }
        var report = measured
        if let wireless = CWWiFiClient.shared().interface(), wireless.powerOn(), link == nil || wireless.interfaceName == link {
            let strength = wireless.rssiValue()
            report.isWireless = strength != 0
            report.signal = strength == 0 ? nil : strength
        }
        return report
    }

    /// `nil`, wenn die Ausgabe gar kein Ergebnis ist.
    static func parse(_ data: Data) throws -> (NetworkReport, link: String?)? {
        guard let fields = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return nil }
        if let code = fields["error_code"] as? Int, code != 0 {
            guard fields["error_domain"] as? String == NSURLErrorDomain else { throw NetworkFailure.failed }
            throw code == NSURLErrorNotConnectedToInternet ? NetworkFailure.offline : .unreachable
        }
        guard let down = fields["dl_throughput"] as? Double, let up = fields["ul_throughput"] as? Double, down > 0, up > 0 else { throw NetworkFailure.failed }
        return (NetworkReport(down: down, up: up, delay: (fields["base_rtt"] as? Double).flatMap { $0 > 0 ? $0 : nil }), fields["interface_name"] as? String)
    }

    /// Endet auch, wenn der Test abgebrochen wird oder hängt.
    private func output(_ arguments: [String]) throws -> Data {
        let process = Process(), pipe = Pipe()
        process.executableURL = URL(filePath: tool)
        process.arguments = arguments
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice
        process.standardInput = FileHandle.nullDevice
        do { try process.run() } catch { throw NetworkFailure.failed }
        let reader = Reader(pipe.fileHandleForReading), end = Date(timeIntervalSinceNow: timeout)
        while process.isRunning {
            if Task.isCancelled || Date() > end {
                let wasCancelled = Task.isCancelled
                process.terminate()
                Thread.sleep(forTimeInterval: 0.3)
                if process.isRunning { kill(process.processIdentifier, SIGKILL) }
                process.waitUntilExit()
                throw wasCancelled ? CancellationError() as any Error : NetworkFailure.unreachable
            }
            Thread.sleep(forTimeInterval: 0.1)
        }
        return reader.finish()
    }

    /// Liest nebenher mit, damit das Programm nie auf eine volle Leitung wartet.
    private final class Reader: @unchecked Sendable {
        private var data = Data()
        private let done = DispatchSemaphore(value: 0)
        init(_ handle: FileHandle) {
            DispatchQueue.global(qos: .userInitiated).async { [self] in
                data = handle.readDataToEndOfFile()
                done.signal()
            }
        }
        func finish() -> Data { done.wait(timeout: .now() + 2) == .success ? data : Data() }
    }
}
