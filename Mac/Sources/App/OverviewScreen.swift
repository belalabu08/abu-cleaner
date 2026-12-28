import SwiftUI

struct OverviewScreen: View {
    @Environment(AppModel.self) private var model
    @State private var highlighted: String?
    @State private var isNarrow = false

    private var measured: Bool { model.lastAnalysis != nil && model.homeMap != nil && !model.isAnalyzing }

    /// Von oben nach unten, wie sie im Lichtspeicher liegen. macOS ist der Grund.
    private func strata(_ volume: VolumeInfo) -> [Stratum] {
        let parts = !measured ? [] : StorageCategory.allCases.compactMap { category -> Stratum? in
            let bytes = model.usage(category)
            return bytes > 0 ? Stratum(id: category.id, title: category.title, bytes: bytes, color: Tone.category(category)) : nil
        }
        // Klone zählen beim Messen mehrfach; der Rest darf deshalb nicht negativ werden.
        let rest = max(0, volume.used - parts.reduce(0) { $0 + $1.bytes })
        return parts + [Stratum(id: "system", title: measured ? L("macOS, other", "macOS, Übriges") : L("Used", "Belegt"), bytes: rest, color: Tone.system, style: measured ? .plain : .sea)]
    }

    var body: some View {
        VStack(spacing: 0) {
            ScreenHeader(title: L("Overview", "Übersicht"), text: L("Your Mac at a glance", "Dein Mac auf einen Blick")) {
                if model.isAnalyzing { Button(L("Cancel", "Abbrechen")) { model.cancelAnalysis() }.buttonStyle(SideButtonStyle()) }
                else if measured { Button(L("Scan again", "Neu untersuchen")) { model.analyze() }.buttonStyle(SideButtonStyle()) }
            }
            // Misst den angebotenen Platz, nicht den, den der Inhalt gern hätte.
            Color.clear.frame(height: 0).onGeometryChange(for: Bool.self) { $0.size.width < 830 } action: { isNarrow = $0 }
            if let volume = model.volume { storage(volume).frame(minWidth: 0, maxWidth: .infinity).padding(.horizontal, 32) }
            ScrollView {
                VStack(alignment: .leading, spacing: 18) {
                    if model.volume == nil {
                        Message(symbol: "externaldrive.badge.questionmark", title: L("Couldn’t read storage", "Speicher nicht lesbar"),
                                text: nil) {
                            Button(L("Try again", "Erneut versuchen")) { model.refreshEnvironment() }.buttonStyle(SideButtonStyle())
                        }.card()
                    }
                    if let report = model.currentReport { sessionCard(report) }
                    if measured {
                        if model.homeMap?.skippedProtected == true {
                            Notice(symbol: "lock", tint: Tone.caution, text: L("Protected folders not included", "Geschützte Ordner fehlen")) {
                                Button(L("Allow access", "Zugriff erlauben")) { model.showsSettings = true }.buttonStyle(SideButtonStyle())
                            }
                        }
                        suggestions.transition(Motion.arrive)
                    } else {
                        shortcuts.arrives(1).transition(Motion.arrive)
                    }
                }
                .padding(.horizontal, 32).padding(.top, 18).padding(.bottom, 28)
                .animation(Motion.quick, value: measured)
            }
            .softEdges()
        }
    }

    /// Links wie voll, in der Mitte der nächste Schritt, rechts wofür der Platz draufgeht. Vor und nach der Untersuchung gleich aufgeteilt.
    private func storage(_ volume: VolumeInfo) -> some View {
        let strata = strata(volume), legend = [Stratum(id: VesselView.freeID, title: L("Free", "Frei"), bytes: volume.available, color: Tone.free)] + strata
        let shown = legend.first { $0.id == highlighted && $0.id != VesselView.freeID }, bytes = shown?.bytes ?? volume.available
        return HStack(spacing: isNarrow ? 18 : 26) {
            HStack(spacing: 12) {
                VesselView(strata: strata, capacity: volume.total, isSearching: model.isAnalyzing, highlighted: highlighted, onHover: { highlighted = $0 }) { _ in openFolders() }
                    .frame(width: isNarrow ? 104 : 140)
                TideMarks(volume: volume).frame(width: isNarrow ? 50 : 56)
            }
            .frame(height: 206)
            VStack(alignment: .leading, spacing: 0) {
                Text(bytes.asSize)
                    .font(.display(isNarrow ? 30 : 38)).lineLimit(1).minimumScaleFactor(0.6).contentTransition(.numericText(value: Double(bytes))).foregroundStyle(Tone.ink)
                Text(shown.map { "\($0.title) · \((Double($0.bytes) / Double(max(1, volume.total))).asShare)" } ?? L("free of \(volume.total.asSize)", "frei von \(volume.total.asSize)")).font(.system(size: 13)).foregroundStyle(Tone.inkSoft).lineLimit(1).padding(.top, 3)
                if let trend { Text(trend).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).lineLimit(1).minimumScaleFactor(0.8).padding(.top, 2) }
                VStack(alignment: .leading, spacing: 8) {
                    Button(L("Quick clean", "Schnell bereinigen")) { clean(.quick) }.buttonStyle(MainButtonStyle()).help(CleanMode.quick.summary)
                    Button(L("Deep clean", "Gründlich bereinigen")) { clean(.thorough) }.buttonStyle(SideButtonStyle()).help(CleanMode.thorough.summary)
                }
                .disabled(model.guide.isBusy).padding(.top, 18)
            }
            .animation(Motion.quick, value: highlighted)
            .frame(maxWidth: .infinity, alignment: .leading)
            Rectangle().fill(.white.opacity(0.14)).frame(width: 1).padding(.vertical, 10)
            Group {
                if measured { self.legend(legend) }
                else if model.isAnalyzing { progress }
                else {
                    VStack(alignment: .leading, spacing: 14) {
                        Text(L("Where did all\nthe space go?", "Wohin geht\nder Platz?")).font(.display(17)).foregroundStyle(Tone.ink)
                        Button(L("Scan Mac", "Mac untersuchen")) { model.analyze() }.buttonStyle(SideButtonStyle())
                    }
                }
            }
            .frame(width: isNarrow ? 236 : 276, alignment: .leading)
        }
        .padding(.leading, isNarrow ? 18 : 26).padding(.trailing, isNarrow ? 16 : 22).frame(height: 250)
        .nightStage()
    }

    /// Erst starten, dann wechseln: Sonst bleibt der neue Bereich beim Einblenden auf der Auswahl stehen.
    private func clean(_ mode: CleanMode) { model.guide.start(mode); model.screen = .guide }

    /// Einstieg für alle, die schon wissen, was sie suchen.
    private var shortcuts: some View {
        VStack(alignment: .leading, spacing: 10) {
            SectionTitle(L("Look for yourself", "Selbst nachsehen"))
            HStack(spacing: 14) {
                ShortcutCard(symbol: "doc.badge.clock", title: L("Large files", "Große Dateien"), text: L("What takes up the most space", "Was viel Platz braucht")) { model.storageTab = .large; model.screen = .storage }
                ShortcutCard(symbol: "square.on.square", title: L("Duplicates", "Doppeltes"), text: L("Identical files and photos", "Gleiche Dateien und Fotos")) { model.screen = .duplicates }
                ShortcutCard(symbol: "square.grid.2x2", title: L("Apps", "Programme"), text: L("Remove apps, leftovers included", "Samt Resten entfernen")) { model.appsTab = .installed; model.screen = .apps }
            }
            .fixedSize(horizontal: false, vertical: true)
        }
    }

    private var trend: String? {
        guard let change = SpaceHistory.change(in: model.spaceSamples, days: 30), abs(change.bytes) >= 100_000_000 else { return nil }
        return L("\(change.bytes > 0 ? "+" : "−")\(abs(change.bytes).asSize) since \(change.since.asDay)", "\(change.bytes > 0 ? "+" : "−")\(abs(change.bytes).asSize) seit \(change.since.asDay)")
    }

    private var progress: some View {
        TimelineView(.periodic(from: .now, by: 0.2)) { _ in
            let now = model.storage.meter.snapshot
            HStack(spacing: 14) {
                VStack(alignment: .leading, spacing: 4) {
                    Text(L("Scanning", "Suche läuft")).font(.display(16)).foregroundStyle(Tone.ink)
                    Text(model.storage.state == .running ? now.files.counted(L("file", "Datei"), L("files", "Dateien")) : L("Almost done", "Gleich fertig"))
                        .font(.system(size: 13)).monospacedDigit().foregroundStyle(Tone.inkSoft)
                }
            }
        }
    }

    private func openFolders() { model.storageTab = .folders; model.screen = .storage }

    private func legend(_ strata: [Stratum]) -> some View {
        VStack(spacing: 1) {
            ForEach(strata) { stratum in
                HStack(spacing: 10) {
                    RoundedRectangle(cornerRadius: 3).fill(stratum.color).frame(width: 12, height: 12)
                        .overlay(RoundedRectangle(cornerRadius: 3).strokeBorder(Tone.inkSoft.opacity(stratum.id == VesselView.freeID ? 0.6 : 0)))
                    Text(stratum.title).foregroundStyle(Tone.ink)
                    Spacer()
                    Text(stratum.bytes.asSize).monospacedDigit().foregroundStyle(Tone.ink)
                }
                .font(.system(size: isNarrow ? 12 : 13))
                .lineLimit(1).minimumScaleFactor(0.85).padding(.horizontal, 8).padding(.vertical, 4)
                .background(highlighted == stratum.id ? Tone.selection : .clear, in: .rect(cornerRadius: 8))
                .contentShape(.rect)
                .onHover { highlighted = $0 ? stratum.id : nil }
                .onTapGesture(perform: openFolders)
                .help(L("View in Storage", "Im Speicher ansehen"))
            }
        }
    }

    private var suggestions: some View {
        VStack(alignment: .leading, spacing: 10) {
            SectionTitle(L("Suggestions", "Vorschläge"))
            VStack(spacing: 0) {
                if model.suggestions.isEmpty {
                    HStack(spacing: 14) {
                        CoreMark(mood: .content, size: 44)
                        Text(L("All clean", "Alles sauber")).font(.system(size: 13)).foregroundStyle(Tone.ink)
                        Spacer()
                    }
                    .padding(16)
                }
                ForEach(model.suggestions) { suggestion in
                    SuggestionRow(title: suggestion.title.text, text: suggestion.reason.text, risk: suggestion.risk, bytes: suggestion.bytes) { model.follow(suggestion) }
                    RowDivider()
                }
                SuggestionRow(title: L("Duplicates", "Doppeltes"), text: L("Find identical files and photos", "Gleiche Dateien und Fotos suchen")) { model.screen = .duplicates }
            }
            .card()
        }
    }

    private func sessionCard(_ report: SessionReport) -> some View {
        HStack(spacing: 14) {
            CoreMark(mood: .content, size: 44)
            VStack(alignment: .leading, spacing: 3) {
                Text(L("Just cleaned up", "Gerade aufgeräumt")).font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
                Text(report.summary).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
            }
            Spacer()
            Button(L("Review", "Ansehen")) { model.historyTab = .cleaned; model.screen = .history }.buttonStyle(SideButtonStyle())
        }
        .padding(16).card()
    }
}

/// Die ganze Zeile führt zum Vorschlag. Hinweis und Größe stehen in jeder Zeile an derselben Stelle.
private struct SuggestionRow: View {
    let title: String
    let text: String
    var risk: Risk?
    var bytes: Int64?
    let action: () -> Void
    @State private var isHovered = false
    var body: some View {
        Button(action: action) {
            HStack(spacing: 16) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(title).font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
                    Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).lineLimit(1)
                }
                Spacer(minLength: 12)
                if let risk { RiskBadge(risk: risk).frame(width: 98, alignment: .leading) }
                if let bytes { Text(bytes.asSize).font(.system(size: 13, weight: .semibold)).monospacedDigit().foregroundStyle(Tone.ink).lineLimit(1).frame(width: 78, alignment: .trailing) }
                Image(systemName: "chevron.right").font(.system(size: 11, weight: .semibold)).foregroundStyle(isHovered ? Tone.accent : Tone.inkSoft).offset(x: isHovered && !Motion.isReduced ? 3 : 0)
            }
            .multilineTextAlignment(.leading).padding(.horizontal, 18).padding(.vertical, 10)
            .background { Rectangle().fill(Tone.accent.opacity(isHovered ? 0.07 : 0)) }.contentShape(.rect)
        }
        .buttonStyle(.plain).onHover { isHovered = $0 }.animation(Motion.quick, value: isHovered)
        .accessibilityLabel([title, risk?.title, bytes?.asSize].compactMap { $0 }.joined(separator: ", ")).accessibilityHint(text)
    }
}

private struct ShortcutCard: View {
    let symbol: String
    let title: String
    let text: String
    let action: () -> Void
    @State private var isHovered = false
    var body: some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 14) {
                Image(systemName: symbol).font(.system(size: 20)).foregroundStyle(Tone.accent).symbolEffect(.bounce, value: isHovered && !Motion.isReduced).frame(height: 24)
                VStack(alignment: .leading, spacing: 3) {
                    Text(title).font(.system(size: 14, weight: .semibold)).foregroundStyle(Tone.ink)
                    Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).lineLimit(1)
                }
            }
            .multilineTextAlignment(.leading).padding(18).frame(maxWidth: .infinity, alignment: .leading).spotlit().card().lifts(isHovered).contentShape(.rect)
        }
        .buttonStyle(PressStyle()).onHover { isHovered = $0 }.animation(Motion.quick, value: isHovered)
    }
}

extension SessionReport {
    /// Kurzer Satz zum Ergebnis einer Sitzung.
    var summary: String {
        let kept = entries.filter { $0.restoredAt == nil }
        let waiting = moved - freed
        let count = kept.count.counted(L("item", "Objekt"), L("items", "Objekte"))
        var parts = [moved > 0 || fromCloud == 0 ? "\(count) · \(moved.asSize)" : count]
        if fromCloud > 0 { parts.append(L("\(fromCloud.asSize) from iCloud", "\(fromCloud.asSize) aus iCloud")) }
        if freed > 0 { parts.append(L("\(freed.asSize) free", "\(freed.asSize) frei")) }
        if waiting > 0 { parts.append(L("\(waiting.asSize) in the Trash", "\(waiting.asSize) im Papierkorb")) }
        if restored > 0 { parts.append(L("\(restored) restored", "\(restored) zurückgeholt")) }
        return parts.joined(separator: " · ")
    }
}
