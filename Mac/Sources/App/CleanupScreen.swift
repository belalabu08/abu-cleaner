import SwiftUI

/// „Einzeln“: dieselben Gruppen wie im geführten Ablauf, aber jede Datei von Hand gewählt.
struct CleanupScreen: View {
    @Environment(AppModel.self) private var model
    @State private var opened: Set<CleanupKind> = []

    var body: some View {
        @Bindable var model = model
        let items = model.visibleCleanup
        let selected = items.filter { model.cleanupSelection.contains($0.url) }
            ScanContent(scan: model.cleanup, progress: L("Look at temporary files", "Zwischendateien ansehen"), restart: model.scanCleanup) {
                Message(title: L("What can go?", "Was kann weg?")) {
                    Button(L("Scan", "Suchen")) { model.scanCleanup() }.buttonStyle(MainButtonStyle())
                }
            } done: { _ in
                if items.isEmpty {
                    Message(mood: .content, title: L("All clean", "Alles sauber")) {
                        Button(L("Scan again", "Neu suchen")) { model.scanCleanup() }.buttonStyle(SideButtonStyle())
                    }
                } else {
                ScrollView {
                    let kinds = CleanupKind.allCases.filter { kind in items.contains { $0.kind == kind } }
                    VStack(spacing: 0) {
                        ForEach(kinds) { kind in
                            if kind != kinds.first { RowDivider() }
                            section(kind, items.filter { $0.kind == kind })
                        }
                    }
                    .card().padding(.horizontal, 32).padding(.bottom, 24)
                }
                .softEdges()
                ActionBar(count: selected.count, bytes: selected.reduce(0) { $0 + $1.bytes }) {
                    model.review(RemovalPlan(
                        title: P("Clean up these files?", "Diese Dateien aufräumen?"),
                        items: selected.map { item in
                            RemovalItem(url: item.url, title: item.kind.label(for: item.title), bytes: item.bytes, scope: .cleanup, stamp: item.stamp,
                                        note: item.inUseBy.map { P("\($0) is running. Better quit it first.", "\($0) läuft gerade. Besser vorher beenden.") }, risk: item.risk, about: item.about)
                        }))
                } extra: {
                    if items.contains(where: { $0.risk == .low }) {
                        Button(L("Select the safe ones", "Unbedenkliche auswählen")) { model.cleanupSelection.formUnion(items.filter { $0.risk == .low }.map(\.url)) }.buttonStyle(SideButtonStyle())
                    }
                }
                }
            }
    }

    private func section(_ kind: CleanupKind, _ items: [CleanupItem]) -> some View {
        @Bindable var model = model
        let urls = Set(items.map(\.url))
        let chosen = urls.intersection(model.cleanupSelection).count
        let isOpen = Binding(get: { opened.contains(kind) }, set: { if $0 { opened.insert(kind) } else { opened.remove(kind) } })
        return VStack(spacing: 0) {
            GroupHead(symbol: kind.symbol, title: kind.title, text: kind.explanation, count: items.count, bytes: items.reduce(0) { $0 + $1.bytes }, chosen: chosen, isOpen: isOpen,
                      toggle: { if chosen == urls.count { model.cleanupSelection.subtract(urls) } else { model.cleanupSelection.formUnion(urls) } }) {}
            if isOpen.wrappedValue {
                LazyVStack(spacing: 0) {
                    ForEach(items) { item in
                        RowDivider()
                        SelectRow(url: item.url, title: item.title.text, bytes: item.bytes, isOn: .member(item.url, of: $model.cleanupSelection), about: { item.about }) {
                            if let user = item.inUseBy { Tag(text: L("\(user) is running", "\(user) läuft"), tint: Tone.alert) }
                            RiskBadge(risk: item.risk).frame(width: 98, alignment: .leading)
                        }
                    }
                }
                .padding(.leading, 32).transition(.opacity)
            }
        }
        .clipped()
    }
}
