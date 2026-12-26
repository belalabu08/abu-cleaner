import SwiftUI

extension NetworkGrade {
    var title: String { switch self { case .weak: "Schwach"; case .fair: "Mittel"; case .good: "Gut"; case .strong: "Sehr gut" } }
    var tint: AnyShapeStyle { switch self { case .weak: AnyShapeStyle(Tone.alert); case .fair: AnyShapeStyle(Tone.caution); default: AnyShapeStyle(Brand.orbit) } }
}

extension NetworkReport {
    /// Wofür es reicht, oder was bremst.
    var advice: String {
        if grade.rawValue <= 2, let signalGrade, signalGrade.rawValue <= 2 { return "Näher am Router wird es besser" }
        if isHeldBackByUpload { return "Der Upload bremst" }
        return switch grade { case .weak: "Reicht zum Surfen"; case .fair: "Reicht für HD-Videos"; case .good: "Reicht für 4K-Videos"; case .strong: "Reicht für alles" }
    }
}

extension Double {
    /// Bit pro Sekunde, wie Internetanbieter sie angeben.
    var asMegabits: String {
        let value = self / 1e6
        return value.formatted(.number.precision(.fractionLength(value < 9.95 ? 1 : 0)).locale(german))
    }
}

/// Netzwerktest im Menüleisten-Fenster: oben das Urteil, darunter die Messwerte.
struct NetworkPanel: View {
    @Environment(AppModel.self) private var model
    let back: () -> Void

    var body: some View {
        let network = model.network
        VStack(alignment: .leading, spacing: 14) {
            PanelHeader(title: "Netzwerktest", back: back)
            HStack(spacing: 18) {
                emblem(network.state)
                VStack(alignment: .leading, spacing: 10) {
                    outcome(network.state).id("\(network.state)").transition(Motion.arrive)
                    switch network.state {
                    case .running: Button("Abbrechen") { network.cancel() }.buttonStyle(SideButtonStyle())
                    case .asking: Button("Trotzdem testen") { network.start(evenIfCostly: true) }.buttonStyle(MainButtonStyle())
                    case .idle: Button("Testen") { network.start() }.buttonStyle(MainButtonStyle())
                    case .done, .failed: Button("Neu testen") { network.start() }.buttonStyle(MainButtonStyle())
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .frame(height: 118)
            if hasValues(network.state) { values(network.state).transition(.opacity) }
            Text("Lädt kurz Testdaten von Apple.").font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
        }
        .animation(Motion.quick, value: network.state)
    }

    private func emblem(_ state: NetworkModel.State) -> some View {
        ZStack {
            switch state {
            case .running:
                CoreMark(mood: .searching, size: 82, onDisc: false).transition(.scale(scale: 0.6).combined(with: .opacity))
            case .done(let report):
                Circle().fill(.white.opacity(0.06))
                StrengthBars(grade: report.grade).frame(width: 52, height: 44).transition(.opacity)
                if report.grade.rawValue >= 3 { Ripple(size: 104) }
            case .idle, .asking, .failed:
                Circle().fill(.white.opacity(0.06))
                Image(systemName: symbol(state)).font(.system(size: 34, weight: .light)).foregroundStyle(isFailure(state) ? Tone.alert : Tone.accent).transition(.opacity)
            }
        }
        .frame(width: 104, height: 104).accessibilityHidden(true)
        .background { if state == .running { Sparks(flow: .inward).frame(width: 150, height: 150).transition(.opacity) } }
    }

    private func hasValues(_ state: NetworkModel.State) -> Bool { switch state { case .running, .done: true; default: false } }
    private func isFailure(_ state: NetworkModel.State) -> Bool { if case .failed = state { true } else { false } }

    private func symbol(_ state: NetworkModel.State) -> String {
        switch state {
        case .asking: "personalhotspot"
        case .failed(.offline): "wifi.slash"
        case .failed(.unreachable): "wifi.exclamationmark"
        case .failed: "exclamationmark.triangle"
        default: "wifi"
        }
    }

    @ViewBuilder private func outcome(_ state: NetworkModel.State) -> some View {
        switch state {
        case .idle: line("Bereit", "Dauert etwa 10 Sekunden")
        case .running: line("Test läuft …", "Dauert etwa 10 Sekunden")
        case .asking: line("Datenvolumen sparen?", "Der Test braucht viel davon")
        case .done(let report): line(report.grade.title, report.advice, size: 19)
        case .failed(.offline): line("Keine Verbindung", "WLAN oder Kabel prüfen")
        case .failed(.unreachable): line("Kein Internet", "Testserver antwortet nicht")
        case .failed(.failed): line("Test fehlgeschlagen", "Versuch es noch mal")
        }
    }

    private func line(_ title: String, _ text: String, size: CGFloat = 14) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title).font(size > 14 ? .display(size) : .system(size: size, weight: .semibold)).foregroundStyle(Tone.ink)
            Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
        }
        .lineLimit(1).minimumScaleFactor(0.85).accessibilityElement(children: .combine)
    }

    /// Während des Tests steht hier, was gerade wirklich übertragen wird, danach das Ergebnis.
    private func values(_ state: NetworkModel.State) -> some View {
        let report: NetworkReport? = if case .done(let report) = state { report } else { nil }
        let live = state == .running ? model.monitor.network : nil
        return HStack(alignment: .top, spacing: 0) {
            Reading(symbol: "arrow.down", title: "Download", value: (report?.down ?? live.map { $0.down * 8 })?.asMegabits, unit: "Mbit/s")
            Reading(symbol: "arrow.up", title: "Upload", value: (report?.up ?? live.map { $0.up * 8 })?.asMegabits, unit: "Mbit/s")
            Reading(symbol: "stopwatch", title: "Antwort", value: report?.delay.map { "\(Int($0.rounded()))" }, unit: "ms")
                .help("Zeit bis zu Apples Testserver und zurück. Steht er weit weg, ist sie höher.")
            if let report, !report.isWireless { Reading(symbol: "cable.connector", title: "Anschluss", value: "Kabel", unit: " ") }
            else {
                Reading(symbol: "wifi", title: "WLAN", value: report?.signalGrade.map { ["Schwach", "Mittel", "Gut", "Stark"][$0.rawValue - 1] }, unit: "Signal")
                    .help(report?.signal.map { "Empfang \($0) dBm" } ?? "Empfang")
            }
        }
        .padding(.vertical, 10).background(.white.opacity(0.06), in: .rect(cornerRadius: 14))
    }
}

/// Vier Balken, wie beim Handyempfang.
private struct StrengthBars: View {
    let grade: NetworkGrade
    @State private var isUp = false
    var body: some View {
        GeometryReader { area in
            HStack(alignment: .bottom, spacing: 5) {
                ForEach(1...4, id: \.self) { step in
                    let isLit = step <= grade.rawValue
                    RoundedRectangle(cornerRadius: 3.5).fill(isLit ? grade.tint : AnyShapeStyle(.white.opacity(0.16)))
                        .frame(height: area.size.height * (isUp || !isLit ? 0.25 + 0.25 * Double(step - 1) : 0.12))
                        .animation(Motion.isReduced ? nil : .spring(duration: 0.55, bounce: 0.3).delay(Double(step) * 0.07), value: isUp)
                }
            }
            .frame(maxHeight: .infinity, alignment: .bottom)
        }
        .onAppear { isUp = true }
    }
}
