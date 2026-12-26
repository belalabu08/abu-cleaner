import Charts
import SwiftUI

struct HistoryScreen: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var model = model
        VStack(spacing: 0) {
            ScreenHeader(title: "Verlauf", text: model.historyTab == .cleaned ? "Was du entfernt hast" : "Wie sich dein Platz verändert") {}
            SubBar { TabPicker(selection: $model.historyTab) }
            switch model.historyTab {
            case .cleaned: sessions
            case .space: SpaceChart(samples: model.spaceSamples)
            }
        }
    }

    @ViewBuilder private var sessions: some View {
        if model.historyEntries.isEmpty {
            Message(title: "Noch nichts entfernt") { EmptyView() }
        } else {
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 20) {
                    ForEach(SessionReport.group(model.historyEntries)) { report in
                        VStack(alignment: .leading, spacing: 10) {
                            HStack(alignment: .firstTextBaseline) {
                                VStack(alignment: .leading, spacing: 3) {
                                    Text(report.date.asDay).font(.system(size: 15, weight: .semibold)).foregroundStyle(Tone.ink)
                                    Text(report.summary).font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
                                }
                                Spacer()
                                let open = report.entries.filter(\.canRestore)
                                if open.count > 1 { Button("Alle zurückholen") { model.restore(open) }.buttonStyle(SideButtonStyle()) }
                            }
                            VStack(spacing: 0) {
                                ForEach(report.entries) { entry in
                                    if entry != report.entries.first { RowDivider() }
                                    row(entry)
                                }
                            }
                            .card()
                        }
                    }
                }
                .padding(.horizontal, 32).padding(.bottom, 32)
            }
            .softEdges()
        }
    }

    private func row(_ entry: HistoryEntry) -> some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text(entry.title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink).lineLimit(1).truncationMode(.middle)
                Text("\(URL(filePath: entry.originalPath).shortPath(home: model.places.home)), \(entry.date.asMoment)")
                    .font(.system(size: 11)).foregroundStyle(Tone.inkSoft).lineLimit(1).truncationMode(.middle).help(entry.originalPath)
            }
            Spacer(minLength: 12)
            Text(entry.bytes.asSize).font(.system(size: 13)).monospacedDigit().foregroundStyle(Tone.ink)
            if entry.restoredAt != nil { Tag(text: "Zurückgeholt", tint: Tone.accent) }
            else if entry.emptiedAt != nil { Tag(text: "Gelöscht") }
            else {
                Button("Zurückholen") { model.restore([entry]) }.buttonStyle(SideButtonStyle()).accessibilityLabel("\(entry.title) zurückholen")
            }
        }
        .padding(.horizontal, 16).padding(.vertical, 9)
    }
}

private struct SpaceChart: View {
    let samples: [SpaceSample]
    @State private var picked: Date?

    var body: some View {
        if samples.count < 2 {
            Message(title: "Ab dem zweiten Tag gibt es eine Kurve") { EmptyView() }
        } else {
            let marked = picked.flatMap { date in samples.min { abs($0.date.timeIntervalSince(date)) < abs($1.date.timeIntervalSince(date)) } }
            ScrollView {
                VStack(alignment: .leading, spacing: 20) {
                    VStack(alignment: .leading, spacing: 12) {
                        Text((marked ?? samples.last!).available.asSize).font(.display(23)).foregroundStyle(Tone.ink)
                        Text("frei, \((marked ?? samples.last!).date.asDay)").font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
                        Chart {
                            ForEach(samples) { sample in
                                LineMark(x: .value("Tag", sample.date), y: .value("Frei", sample.available))
                                    .foregroundStyle(Tone.accent).lineStyle(StrokeStyle(lineWidth: 2, lineCap: .round, lineJoin: .round))
                            }
                            if let marked {
                                RuleMark(x: .value("Tag", marked.date)).foregroundStyle(Tone.inkSoft.opacity(0.4)).lineStyle(StrokeStyle(lineWidth: 1))
                            }
                            if let dot = marked ?? samples.last {
                                PointMark(x: .value("Tag", dot.date), y: .value("Frei", dot.available)).foregroundStyle(Tone.accent).symbolSize(70)
                            }
                        }
                        .chartXSelection(value: $picked)
                        .chartYScale(domain: .automatic(includesZero: false))
                        .chartYAxis {
                            AxisMarks(values: .automatic(desiredCount: 4)) { value in
                                AxisGridLine().foregroundStyle(Tone.line)
                                AxisValueLabel { if let bytes = value.as(Int64.self) { Text(bytes.asSize).foregroundStyle(Tone.inkSoft) } }
                            }
                        }
                        .chartXAxis {
                            AxisMarks(values: .automatic(desiredCount: 5)) { _ in
                                AxisValueLabel(format: .dateTime.day().month(.abbreviated).locale(german)).foregroundStyle(Tone.inkSoft)
                            }
                        }
                        .chartXScale(range: .plotDimension(startPadding: 4, endPadding: 48))
                        .frame(height: 240)
                        .accessibilityLabel("Freier Speicher im Zeitverlauf")
                        Text("Achse beginnt nicht bei null").font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
                    }
                    .padding(20).card()
                    VStack(spacing: 0) {
                        let recent = Array(samples.enumerated().reversed().prefix(10))
                        ForEach(recent, id: \.element.id) { index, sample in
                            HStack {
                                Text(sample.date.asDay).foregroundStyle(Tone.ink)
                                Spacer()
                                if index > 0 {
                                    let change = sample.available - samples[index - 1].available
                                    Text(change == 0 ? "unverändert" : (change > 0 ? "+" : "−") + abs(change).asSize).foregroundStyle(Tone.inkSoft)
                                }
                                Text(sample.available.asSize).monospacedDigit().foregroundStyle(Tone.ink).frame(width: 90, alignment: .trailing)
                            }
                            .font(.system(size: 13)).padding(.horizontal, 16).padding(.vertical, 8)
                            if index != recent.last?.offset { RowDivider() }
                        }
                    }
                    .card()
                }
                .padding(.horizontal, 32).padding(.bottom, 32)
            }
            .softEdges()
        }
    }
}
