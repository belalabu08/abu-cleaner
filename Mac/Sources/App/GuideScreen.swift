import SwiftUI

/// Zwei Karten, ein Klick startet die Suche.
struct ModeChoice: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        HStack(spacing: 14) {
            ForEach(CleanMode.allCases) { ModeCard(mode: $0) }
        }
        .fixedSize(horizontal: false, vertical: true)
        .disabled(model.guide.isBusy)
    }
}

private struct ModeCard: View {
    @Environment(AppModel.self) private var model
    let mode: CleanMode
    @State private var isHovered = false
    var body: some View {
        Button {
            // Erst starten, dann wechseln: Sonst bleibt der neue Bereich beim Einblenden auf der Auswahl stehen.
            model.guide.start(mode)
            model.screen = .guide
        } label: {
            HStack(spacing: 16) {
                Image(systemName: mode.symbol).font(.system(size: 21, weight: .medium)).foregroundStyle(.white)
                    .symbolEffect(.bounce, value: isHovered && !Motion.isReduced)
                    .frame(width: 50, height: 50).background(Brand.action, in: .circle)
                VStack(alignment: .leading, spacing: 5) {
                    Text(L("\(mode.title) clean", "\(mode.title) bereinigen")).font(.display(16)).lineLimit(1).minimumScaleFactor(0.8).foregroundStyle(Tone.ink)
                    Text(mode.summary).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 0)
                Image(systemName: "chevron.right").font(.system(size: 12, weight: .semibold)).foregroundStyle(Tone.accent)
                    .offset(x: isHovered && !Motion.isReduced ? 4 : 0)
            }
            .multilineTextAlignment(.leading).padding(18).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
            .spotlit().card().lifts(isHovered).contentShape(.rect)
        }
        .buttonStyle(PressStyle()).onHover { isHovered = $0 }.animation(Motion.quick, value: isHovered)
        .accessibilityLabel(L("\(mode.title) clean", "\(mode.title) bereinigen")).accessibilityHint(mode.summary)
    }
}

/// „Bereinigen“ mit seinen zwei Ansichten. Kopf und zweite Zeile bleiben in jedem Schritt stehen.
struct CleanScreen: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        let isSingle = model.screen == .cleanup, isChoosing = isSingle || model.guide.stage == 0
        VStack(spacing: 0) {
            ScreenHeader(title: L("Clean Up", "Bereinigen"), text: isSingle ? L("Pick every file yourself", "Jede Datei selbst wählen") : L("Clears out what your Mac doesn’t need", "Räumt weg, was dein Mac nicht braucht")) {
                if isSingle, model.cleanup.state == .done { Button(L("Scan again", "Neu suchen")) { model.scanCleanup() }.buttonStyle(SideButtonStyle()) }
            }
            SubBar {
                if !isChoosing { Text(L("\(model.guide.mode.title) clean", "\(model.guide.mode.title) bereinigen")).font(.system(size: 14, weight: .semibold)).foregroundStyle(Tone.ink) }
                else if isSingle || !model.settings.simpleMode {
                    TabPicker(selection: Binding(get: { isSingle ? CleanTab.single : .guided }, set: { model.screen = $0 == .single ? .cleanup : .guide }))
                }
            } trailing: {
                if !isSingle { StepTrail(stage: model.guide.stage) }
            }
            ZStack {
                if isSingle { CleanupScreen().place("bereich", "cleanup").transition(Motion.arrive) }
                else { GuideScreen().place("bereich", "guide").transition(Motion.arrive) }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .animation(Motion.quick, value: isSingle).animation(Motion.quick, value: model.guide.stage)
    }
}

extension GuidedRun {
    /// 0 Auswahl, 1 Suche, 2 Ansehen, 3 Aufräumen, 4 fertig.
    var stage: Int { switch step { case .choose: 0; case .search: scan.state == .done ? 2 : 1; case .clean: 3; case .done: 4 } }
}

/// Wo im Ablauf man gerade steht.
struct StepTrail: View {
    let stage: Int
    var body: some View {
        HStack(spacing: 8) {
            ForEach(1...3, id: \.self) { step in
                let isNow = stage == step, isPast = stage > step
                if step > 1 { Capsule().fill(stage >= step ? Tone.accent : Tone.inkSoft.opacity(0.3)).frame(width: 18, height: 2) }
                HStack(spacing: 7) {
                    ZStack {
                        Circle().fill(isNow ? AnyShapeStyle(Brand.action) : AnyShapeStyle(isPast ? Tone.accent.opacity(0.16) : Tone.glass))
                        if !isNow { Circle().strokeBorder(isPast ? Tone.accent.opacity(0.5) : Tone.rim) }
                        if isPast { Image(systemName: "checkmark").font(.system(size: 10, weight: .bold)).foregroundStyle(Tone.accent) }
                        else { Text("\(step)").font(.system(size: 11, weight: .semibold)).foregroundStyle(isNow ? .white : Tone.inkSoft) }
                    }
                    .frame(width: 22, height: 22)
                    Text([L("Scan", "Suchen"), L("Review", "Ansehen"), L("Clean Up", "Bereinigen")][step - 1]).font(.system(size: 13, weight: isNow ? .semibold : .regular)).foregroundStyle(isNow ? Tone.ink : Tone.inkSoft).fixedSize()
                }
            }
        }
        .accessibilityElement().accessibilityLabel(L("Progress", "Ablauf"))
        .accessibilityValue(stage == 0 ? L("Scan, review, clean", "Suchen, ansehen, bereinigen") : stage > 3 ? L("Done", "Fertig") : L("Step \(stage) of 3", "Schritt \(stage) von 3"))
    }
}

struct GuideScreen: View {
    @Environment(AppModel.self) private var model
    private var guide: GuidedRun { model.guide }

    var body: some View {
        ZStack {
            switch guide.step {
            case .choose: choose.transition(Motion.arrive)
            case .search: search.transition(Motion.arrive)
            case .clean(let meter, let total): GuideProgress(meter: meter, total: total).transition(.opacity)
            case .done: GuideResult().transition(Motion.arrive)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .animation(Motion.quick, value: guide.stage)
    }

    private var choose: some View {
        VStack(spacing: 18) {
            Stage(mood: .awake, size: 210, onDisc: false, words: .none)
                .frame(maxWidth: .infinity, maxHeight: .infinity).nightStage()
            ModeChoice().arrives(1)
        }
        .padding(.horizontal, 32).padding(.bottom, 28)
    }

    @ViewBuilder private var search: some View {
        switch guide.scan.state {
        case .done:
            if guide.findings.groups.isEmpty { nothing } else { GuideReview() }
        case .failed(let reason):
            Message(symbol: "exclamationmark.triangle", title: L("Scan cancelled", "Suche abgebrochen"), text: reason) {
                Button(L("Back", "Zurück")) { guide.reset() }.buttonStyle(SideButtonStyle())
                Button(L("Search again", "Erneut suchen")) { guide.start(guide.mode) }.buttonStyle(MainButtonStyle())
            }
        default:
            Progressing(meter: guide.scan.meter, home: model.places.home, title: L("Scanning", "Suche läuft")) { guide.reset() }
        }
    }

    private var nothing: some View {
        VStack(spacing: 0) {
            Message(mood: .content, title: guide.findings.isPartial ? L("Nothing found in the short time", "In der kurzen Zeit nichts gefunden") : L("All clean", "Alles sauber"),
                    text: guide.mode == .quick ? L("“Deep” takes a closer look", "„Gründlich“ sieht genauer hin") : nil) {
                Button(L("Done", "Fertig")) { guide.reset() }.buttonStyle(SideButtonStyle())
                if guide.mode == .quick { Button(L("Run a deep scan", "Gründlich suchen")) { guide.start(.thorough) }.buttonStyle(MainButtonStyle()) }
            }
            GuideNotices().padding(.horizontal, 32).padding(.bottom, 32)
        }
    }
}

/// Was die Suche auslassen musste, und was dagegen hilft.
private struct GuideNotices: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        let found = model.guide.findings
        VStack(spacing: 10) {
            if !found.busyApps.isEmpty {
                Notice(symbol: "app.badge", text: L("\(found.busyApps.prefix(3).joined(separator: ", "))\(found.busyApps.count > 3 ? " +\(found.busyApps.count - 3)" : "") open: skipped \(found.busyBytes.asSize)", "\(found.busyApps.prefix(3).joined(separator: ", "))\(found.busyApps.count > 3 ? " +\(found.busyApps.count - 3)" : "") offen: \(found.busyBytes.asSize) ausgelassen")) {
                    Button(L("Scan again", "Neu suchen")) { model.guide.start(model.guide.mode) }.buttonStyle(SideButtonStyle())
                }
            }
            if found.isPartial {
                Notice(symbol: "clock", tint: Tone.caution, text: model.guide.mode == .quick ? L("Not everything was checked. “Deep” finds more.", "Nicht alles geprüft. „Gründlich“ findet mehr.") : L("Not everything was checked", "Nicht alles geprüft"))
            }
            if !found.trashIsReadable {
                Notice(symbol: "lock", tint: Tone.caution, text: L("Trash and protected folders not included", "Papierkorb und geschützte Ordner fehlen")) {
                    Button(L("Allow access", "Zugriff erlauben")) { model.showsSettings = true }.buttonStyle(SideButtonStyle())
                }
            }
        }
    }
}

private struct GuideReview: View {
    @Environment(AppModel.self) private var model
    @State private var opened: Set<GuidedGroup.Kind> = []
    @State private var asksForTrash = false

    var body: some View {
        let guide = model.guide, chosen = guide.chosen
        let bytes = chosen.reduce(0) { $0 + $1.bytes }
        let final = chosen.filter { if case .delete = $0.step { true } else { false } }
        let groups = guide.findings.groups, sure = groups.filter { $0.items.contains(where: \.preselected) }, open = groups.filter { !$0.items.contains(where: \.preselected) }
        VStack(spacing: 0) {
            HStack(spacing: 28) {
                Stage(mood: .content, size: 92, onDisc: false, words: .beside)
                VStack(alignment: .leading, spacing: 4) {
                    Text(bytes.asSize).font(.display(42)).monospacedDigit().foregroundStyle(Tone.ink).contentTransition(.numericText(value: Double(bytes)))
                    Text(L("selected of \(guide.findings.items.reduce(0) { $0 + $1.bytes }.asSize)", "ausgewählt von \(guide.findings.items.reduce(0) { $0 + $1.bytes }.asSize)")).font(.system(size: 13)).foregroundStyle(Tone.inkSoft)
                }
                Spacer(minLength: 0)
            }
            .padding(.horizontal, 32).frame(height: 128).animation(Motion.quick, value: bytes).nightStage().padding(.horizontal, 32)
            ScrollView {
                VStack(alignment: .leading, spacing: 18) {
                    section(L("Selected for you", "Vorausgewählt"), sure).arrives(1)
                    section(L("Your call", "Du entscheidest"), open).arrives(2)
                    GuideNotices().arrives(3)
                }
                .padding(.horizontal, 32).padding(.top, 18).padding(.bottom, 24)
            }
            .softEdges()
            HStack(spacing: 14) {
                Button(L("Back", "Zurück")) { guide.reset() }.buttonStyle(SideButtonStyle()).keyboardShortcut(.cancelAction)
                VStack(alignment: .leading, spacing: 2) {
                    Text(chosen.isEmpty ? L("Nothing selected", "Nichts ausgewählt") : chosen.count.counted(L("item", "Objekt"), L("items", "Objekte")))
                        .font(.system(size: 13, weight: .medium)).monospacedDigit().foregroundStyle(Tone.ink)
                    if !chosen.isEmpty {
                        Text(final.isEmpty ? L("Can be restored", "Lässt sich zurückholen") : L("Trash items will be deleted for good", "Papierkorb-Inhalt wird endgültig gelöscht"))
                            .font(.system(size: 12)).foregroundStyle(final.isEmpty ? Tone.inkSoft : Tone.alert)
                    }
                }
                Spacer()
                // Bewusst ohne Eingabetaste: Entfernen soll nie aus Versehen passieren.
                Button(L("Clean Up", "Bereinigen")) { if final.isEmpty { guide.confirm() } else { asksForTrash = true } }
                    .buttonStyle(MainButtonStyle()).disabled(chosen.isEmpty)
            }
            .actionBar()
        }
        .alert(L("Permanently delete the items in the Trash?", "Papierkorb-Inhalt endgültig löschen?"), isPresented: $asksForTrash) {
            Button(L("Delete permanently", "Endgültig löschen"), role: .destructive) { guide.confirm() }
            Button(L("Cancel", "Abbrechen"), role: .cancel) {}
        } message: {
            Text(L("\(final.count.counted(L("item", "Objekt"), L("items", "Objekte"))) · \(final.reduce(0) { $0 + $1.bytes }.asSize). This can’t be undone.", "\(final.count.counted(L("item", "Objekt"), L("items", "Objekte"))) · \(final.reduce(0) { $0 + $1.bytes }.asSize). Das lässt sich nicht rückgängig machen."))
        }
    }

    @ViewBuilder private func section(_ title: String, _ groups: [GuidedGroup]) -> some View {
        if !groups.isEmpty {
            VStack(alignment: .leading, spacing: 9) {
                SectionTitle(title)
                VStack(spacing: 0) {
                    ForEach(groups) { group in
                        if group.id != groups.first?.id { RowDivider() }
                        GuideGroupRow(group: group, isOpen: Binding(get: { opened.contains(group.kind) }, set: { if $0 { opened.insert(group.kind) } else { opened.remove(group.kind) } }))
                    }
                }
                .card()
            }
        }
    }
}

/// Eine Gruppe. Aufgeklappt zeigt sie jedes Objekt mit Pfad.
private struct GuideGroupRow: View {
    @Environment(AppModel.self) private var model
    let group: GuidedGroup
    @Binding var isOpen: Bool

    var body: some View {
        @Bindable var guide = model.guide
        let urls = Set(group.items.map(\.url)), chosen = urls.intersection(guide.selection)
        VStack(spacing: 0) {
            GroupHead(symbol: group.kind.symbol, title: group.kind.title, text: group.kind.explanation, count: urls.count, bytes: group.bytes, chosen: chosen.count, isOpen: $isOpen, hint: names,
                      toggle: { if chosen.count == urls.count { guide.selection.subtract(urls) } else { guide.selection.formUnion(urls) } }, about: { group.kind.about }) {
                if group.kind == .trash { Tag(text: L("Permanent", "Endgültig"), tint: Tone.alert) }
            }
            if isOpen {
                LazyVStack(spacing: 0) {
                    ForEach(group.items) { item in
                        RowDivider()
                        SelectRow(url: item.url, title: item.title.text, detail: item.note.map { "\(item.url.shortPath(home: model.places.home)) · \($0)" }, bytes: item.bytes, isOn: .member(item.url, of: $guide.selection), about: { model.about(item) }) {}
                    }
                }
                .padding(.leading, 32).transition(.opacity)
            }
        }
        .clipped()
    }

    /// Ein Blick genügt, um zu sehen, worum es geht.
    private var names: String {
        let first = group.items.prefix(3).map(\.title.text).joined(separator: ", ")
        return group.items.count > 3 ? L("\(first) and \((group.items.count - 3).counted(L("more", "weiteres"), L("more", "weitere")))", "\(first) und \((group.items.count - 3).counted(L("more", "weiteres"), L("more", "weitere")))") : first
    }
}

private struct GuideProgress: View {
    @Environment(AppModel.self) private var model
    let meter: ScanMeter
    let total: Int
    var body: some View {
        TimelineView(.periodic(from: .now, by: 0.15)) { _ in
            let done = min(meter.snapshot.files, total)
            VStack(spacing: 14) {
                Stage(mood: .searching, size: 170, onDisc: false).padding(.bottom, 34)
                ProgressView(value: Double(done), total: Double(max(1, total))).frame(width: 280).tint(Tone.accent)
                Text(model.guide.isStopping ? L("Stopping", "Hält an") : L("Cleaning up", "Räumt auf")).font(.display(20)).foregroundStyle(Tone.ink)
                Text(L("\(done) of \(total)", "\(done) von \(total)")).font(.system(size: 13)).monospacedDigit().foregroundStyle(Tone.inkSoft)
                Button(L("Pause", "Anhalten")) { model.guide.stop() }.buttonStyle(SideButtonStyle()).disabled(model.guide.isStopping).keyboardShortcut(.cancelAction)
            }
            .padding(32).frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .nightStage().padding(.horizontal, 32).padding(.bottom, 28)
    }
}

private struct GuideResult: View {
    @Environment(AppModel.self) private var model
    @State private var asksToRelease = false

    var body: some View {
        let guide = model.guide, report = guide.report, waiting = guide.restorable
        let moved = report.removal.bytes, freed = report.trash.bytes + (guide.released?.bytes ?? 0)
        let left = waiting.reduce(0) { $0 + $1.bytes }
        VStack(spacing: 0) {
            HStack(spacing: 34) {
                Stage(mood: report.didAnything ? .content : .awake, size: 128, onDisc: false, words: .beside)
                VStack(alignment: .leading, spacing: 5) {
                    if report.didAnything {
                        let isFree = freed > 0 && waiting.isEmpty, amount = isFree ? freed : moved + report.trash.bytes
                        CountUp(value: amount).font(.display(50)).foregroundStyle(Tone.ink).id(amount)
                        Text(isFree ? L("freed up", "frei geworden") : L("cleaned up", "bereinigt")).font(.display(16)).foregroundStyle(Tone.ink)
                    } else { Text(L("Nothing removed", "Nichts entfernt")).font(.display(24)).foregroundStyle(Tone.ink) }
                    if let text = summary(report) { Text(text).font(.system(size: 13)).foregroundStyle(Tone.inkSoft) }
                }
                Spacer(minLength: 0)
            }
            .padding(.horizontal, 36).frame(height: 200).nightStage().padding(.horizontal, 32)
            ScrollView {
                VStack(spacing: 16) {
                    if !waiting.isEmpty {
                        HStack(spacing: 14) {
                            VStack(alignment: .leading, spacing: 3) {
                                Text(L("\(left.asSize) in the Trash", "\(left.asSize) im Papierkorb")).font(.system(size: 14, weight: .semibold)).foregroundStyle(Tone.ink)
                                Text(canRelease ? L("Not freed up yet", "Noch nicht frei") : L("Empty it in Finder to free up the space", "Zum Freigeben im Finder leeren"))
                                    .font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                            }
                            Spacer(minLength: 12)
                            if guide.isReleasing { ProgressView().controlSize(.small) } else {
                                Button(L("Restore", "Zurückholen")) { Motion.run { guide.undo() } }.buttonStyle(SideButtonStyle())
                                if canRelease { Button(L("Free up the space", "Platz freigeben")) { asksToRelease = true }.buttonStyle(MainButtonStyle()) }
                                else { Button(L("Open Trash", "Papierkorb öffnen")) { model.openTrash() }.buttonStyle(MainButtonStyle()) }
                            }
                        }
                        .padding(18).card().arrives(2)
                    }
                    if let failed = guide.released?.failed, failed > 0 {
                        Notice(symbol: "exclamationmark.triangle", tint: Tone.alert, text: L("\(failed.counted(L("item", "Objekt"), L("items", "Objekte"))) not deleted", "\(failed.counted(L("item", "Objekt"), L("items", "Objekte"))) nicht gelöscht")) {
                            Button(L("Open Trash", "Papierkorb öffnen")) { model.openTrash() }.buttonStyle(SideButtonStyle())
                        }
                    }
                    if report.removal.historyProblem {
                        Notice(symbol: "exclamationmark.triangle", tint: Tone.alert, text: L("History wasn’t saved. You can only restore from the Trash itself.", "Verlauf nicht gespeichert. Zurückholen geht nur im Papierkorb."))
                    }
                    if report.trash.failed > 0 {
                        Notice(symbol: "exclamationmark.triangle", tint: Tone.alert, text: L("\(report.trash.failed.counted(L("item", "Objekt"), L("items", "Objekte"))) in the Trash protected or changed", "\(report.trash.failed.counted(L("item", "Objekt"), L("items", "Objekte"))) im Papierkorb geschützt oder verändert"))
                    }
                    if !report.removal.failed.isEmpty { failures(report.removal.failed) }
                    if guide.mode == .thorough, !guide.isReleasing { more }
                }
                .padding(.horizontal, 32).padding(.top, 18).padding(.bottom, 24)
            }
            .softEdges()
            HStack {
                Spacer()
                Button(L("Done", "Fertig")) { Motion.run { guide.reset() } }.buttonStyle(SideButtonStyle()).keyboardShortcut(.defaultAction).disabled(guide.isBusy)
            }
            .padding(.horizontal, 32).padding(.vertical, 14)
        }
        .animation(Motion.quick, value: guide.isReleasing)
        .alert(L("Delete permanently?", "Endgültig löschen?"), isPresented: $asksToRelease) {
            Button(L("Delete permanently", "Endgültig löschen"), role: .destructive) { guide.release() }
            Button(L("Cancel", "Abbrechen"), role: .cancel) {}
        } message: {
            Text(L("\(waiting.count.counted(L("item you just cleaned up", "eben bereinigtes Objekt"), L("items you just cleaned up", "eben bereinigte Objekte"))) · \(left.asSize). This can’t be undone.", "\(waiting.count.counted(L("item you just cleaned up", "eben bereinigtes Objekt"), L("items you just cleaned up", "eben bereinigte Objekte"))) · \(left.asSize). Das lässt sich nicht rückgängig machen."))
        }
    }

    private var canRelease: Bool { model.trashIsKnown ? model.trash != nil : true }

    private func summary(_ report: GuidedReport) -> String? {
        var parts: [String] = []
        if report.wasStopped { parts.append(L("Stopped, \((report.removal.untouched + report.trash.untouched).formatted(.number.locale(Language.current.locale))) untouched", "Angehalten, \((report.removal.untouched + report.trash.untouched).formatted(.number.locale(Language.current.locale))) unberührt")) }
        let count = report.removal.removed.count + report.trash.deleted.count
        if count > 0 { parts.append(count.counted(L("item", "Objekt"), L("items", "Objekte"))) }
        return parts.isEmpty ? nil : parts.joined(separator: " · ")
    }

    private func failures(_ failed: [RemovalFailure]) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(L("\(failed.count.counted(L("item stayed", "Objekt blieb"), L("items stayed", "Objekte blieben"))) behind", "\(failed.count.counted(L("item stayed", "Objekt blieb"), L("items stayed", "Objekte blieben"))) liegen")).font(.system(size: 14, weight: .semibold)).foregroundStyle(Tone.ink)
            ForEach(failed.prefix(20)) { failure in
                VStack(alignment: .leading, spacing: 1) {
                    Text(failure.item.title).font(.system(size: 12, weight: .medium)).foregroundStyle(Tone.ink).lineLimit(1).truncationMode(.middle)
                    Text(failure.message).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                }
            }
            if failed.count > 20 { Text(L("and \(failed.count - 20) more", "und \(failed.count - 20) weitere")).font(.system(size: 12)).foregroundStyle(Tone.inkSoft) }
        }
        .frame(maxWidth: .infinity, alignment: .leading).padding(18).card()
    }

    /// Was nur du entscheiden kannst, bleibt außerhalb des geführten Ablaufs.
    private var more: some View {
        Notice(symbol: "lightbulb", text: L("Need more space?", "Noch mehr Platz?")) {
            Button(L("Large files", "Große Dateien")) { model.storageTab = .large; model.screen = .storage }.buttonStyle(SideButtonStyle())
            Button(L("Apps", "Programme")) { model.appsTab = .installed; model.screen = .apps }.buttonStyle(SideButtonStyle())
        }
    }
}

extension GuidedGroup.Kind {
    var symbol: String {
        switch self {
        case .caches: "shippingbox"
        case .logs: "doc.text"
        case .temporary: "hourglass"
        case .partials: "arrow.down.circle.dotted"
        case .developer: "hammer"
        case .startup: "power"
        case .installers: "opticaldisc"
        case .duplicates: "square.on.square"
        case .trash: "trash"
        }
    }
}
