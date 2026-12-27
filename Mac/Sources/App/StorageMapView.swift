import SwiftUI

/// Ein Ordner, ein Paket oder eine Datei in der Speicheransicht.
struct MapEntry: Identifiable {
    let url: URL
    let title: String
    let bytes: Int64
    /// Nur Ordner lassen sich öffnen. Alles andere zeigt die Vorschau.
    let opens: Bool
    let color: Color
    var id: String { url.path }
}

/// Eine Ordnerebene, fertig für Lichtspeicher und Liste.
private struct MapLevel {
    let folder: FolderNode
    let entries: [MapEntry]
    /// Was keinem Eintrag gehört: viele kleine Dateien.
    let rest: Int64
    let strata: [Stratum]
    static let restID = "rest"

    @MainActor init(folder: FolderNode, files: [FoundFile], places: Places) {
        let found: [(url: URL, bytes: Int64, opens: Bool)] = folder.children.map { ($0.url, $0.bytes, !$0.isPackage) } + files.map { ($0.url, $0.bytes, false) }
        var used: [String: Int] = [:]
        let entries = found.filter { $0.bytes > 0 }.sorted { $0.bytes > $1.bytes }.map { item in
            let category = Self.category(item.url, places), isHidden = item.url.path.contains("/."), group = category?.id ?? (isHidden ? "versteckt" : "eigene"), step = used[group, default: 0]
            used[group] = step + 1
            return MapEntry(url: item.url, title: friendlyName(item.url, home: places.home), bytes: item.bytes, opens: item.opens, color: Tone.folder(category, isHidden: isHidden, step: step))
        }
        let rest = max(0, folder.bytes - entries.reduce(0) { $0 + $1.bytes })
        // Was nur ein Strich wäre, wird eine gemeinsame Schicht. In der Liste steht trotzdem alles.
        let shown = entries.prefix(9).prefix { Double($0.bytes) >= Double(folder.bytes) * 0.012 }
        let small = entries.dropFirst(shown.count), others = small.reduce(rest) { $0 + $1.bytes }
        self.folder = folder; self.entries = entries; self.rest = rest
        strata = shown.map { Stratum(id: $0.id, title: $0.title, bytes: $0.bytes, color: $0.color) }
            + (others > 0 ? [Stratum(id: Self.restID, title: small.isEmpty ? L("Small files", "Kleine Dateien") : L("Everything smaller", "Alles Kleinere"), bytes: others, color: Tone.rest)] : [])
    }

    /// Jeder Bereich behält seine Farbe aus der Übersicht, egal wie tief man hineingeht.
    private static func category(_ url: URL, _ places: Places) -> StorageCategory? {
        StorageCategory.allCases.first { category in
            category.folders(in: places).contains { url.path == $0.path || url.path.hasPrefix($0.path + "/") }
        }
    }
}

/// Links der Lichtspeicher, rechts dieselben Einträge der Größe nach. Beides öffnet mit einem Klick die nächste Ebene.
struct FolderList: View {
    @Environment(AppModel.self) private var model
    let map: StorageMap
    @State private var level: MapLevel?
    @State private var hovered: String?
    /// Aus welchem Bereich der vorigen Ebene die jetzige hervorgeht.
    @State private var origin: ClosedRange<Double>?
    @State private var volume: VolumeInfo?

    private var trail: [FolderNode] {
        var nodes = [map.root]
        for url in model.folderPath {
            guard let next = nodes.last?.children.first(where: { $0.url == url }) else { break }
            nodes.append(next)
        }
        return nodes
    }

    var body: some View {
        let trail = trail, folder = trail.last!
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .top, spacing: 16) {
                stage(trail)
                if let level, !level.entries.isEmpty || level.rest > 0 { list(level).frame(width: 312) }
            }
            if folder.url.path == model.places.library.path || folder.url.path.hasPrefix(model.places.library.path + "/") {
                Notice(text: L("Apps keep their data here. Please don’t delete anything by hand.", "Hier liegen App-Daten. Bitte nichts von Hand löschen."))
            }
        }
        .padding(.horizontal, 32).padding(.bottom, 28)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .task(id: "\(folder.url.path)|\(folder.bytes)") {
            let mapper = StorageMapper(places: model.places), url = folder.url
            let files = (try? await inBackground { mapper.files(directlyIn: url).filter { $0.bytes >= 1_000_000 } }) ?? []
            guard !Task.isCancelled else { return }
            hovered = nil
            let next = MapLevel(folder: folder, files: files, places: model.places)
            volume = VolumeInfo.read(for: model.places, at: map.root.url)
            if let old = level, old.folder.url != url { origin = Self.origin(of: next, after: old) }
            withAnimation(level == nil ? nil : Motion.quick) { level = next }
        }
    }

    /// Hinein wächst der Ordner aus seiner Schicht, zurück schrumpft er wieder auf sie.
    private static func origin(of next: MapLevel, after old: MapLevel) -> ClosedRange<Double>? {
        func span(_ folder: FolderNode, in level: MapLevel) -> (Double, Double)? {
            VesselView.spans(level.strata, capacity: nil).first { $0.stratum.id == folder.url.path }.map { ($0.from, max($0.to, $0.from + 0.01)) }
        }
        if let (from, to) = span(next.folder, in: old) { return from...to }
        if let (from, to) = span(old.folder, in: next) { return -from / (to - from)...(1 - from) / (to - from) }
        return nil
    }

    private func open(_ id: String) {
        guard let entry = level?.entries.first(where: { $0.id == id }) else { return }
        if entry.opens { model.folderPath.append(entry.url) } else { model.preview = entry.url }
    }

    // MARK: Lichtspeicher

    /// Links der ganze Speicher mit Pegel, rechts der offene Ordner in Schichten. Dazwischen zeigt ein Lichtkegel, welcher Ausschnitt gerade offen ist.
    private func stage(_ trail: [FolderNode]) -> some View {
        VStack(spacing: 10) {
            HStack(spacing: Self.gap) {
                if let volume { figure(volume.available, L("free", "frei")).frame(width: Self.columnWidth + 24, alignment: .leading).padding(.trailing, -24) }
                path(trail)
            }
            HStack(spacing: Self.gap) {
                if let volume { VesselView(strata: column(trail, volume), capacity: volume.total, key: "ganz").frame(width: Self.columnWidth).help(L("\(volume.used.asSize) of \(volume.total.asSize) used", "\(volume.used.asSize) von \(volume.total.asSize) belegt")) }
                if let level {
                    VesselView(strata: level.strata, showsNames: true, key: level.folder.url.path, origin: origin,
                               // Kleine Einträge haben keine eigene Schicht, dann leuchtet die gemeinsame.
                               highlighted: hovered.map { id in level.strata.contains { $0.id == id } ? id : MapLevel.restID }, onHover: { hovered = $0 }, onSelect: open)
                } else { Color.clear }
            }
            .frame(maxHeight: .infinity)
            HStack(spacing: Self.gap) {
                if let volume { figure(volume.used, L("used", "belegt")).frame(width: Self.columnWidth + 24, alignment: .leading).padding(.trailing, -24) }
                if let level {
                    let shown = shown(level)
                    VStack(alignment: .leading, spacing: 1) {
                        Text(shown.bytes.asSize).font(.display(26)).foregroundStyle(Tone.ink).contentTransition(.numericText(value: Double(shown.bytes)))
                        Text(shown.text).font(.system(size: 13)).foregroundStyle(Tone.inkSoft).truncationMode(.middle)
                    }
                    .lineLimit(1).frame(maxWidth: .infinity, alignment: .leading).animation(Motion.quick, value: hovered)
                } else { Spacer() }
            }
            .frame(height: 50)
        }
        .padding(.horizontal, 20).padding(.top, 14).padding(.bottom, 16)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .nightStage()
    }

    private static let columnWidth: CGFloat = 68, gap: CGFloat = 38

    private func figure(_ bytes: Int64, _ title: String) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(bytes.asSize).font(.system(size: 13, weight: .semibold)).monospacedDigit().foregroundStyle(Tone.ink)
            Text(title).font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
        }
        .lineLimit(1).minimumScaleFactor(0.8).accessibilityElement(children: .combine)
    }

    /// Alles Belegte, darin hell der offene Ordner. Er liegt so tief wie im Ordner darüber.
    private func column(_ trail: [FolderNode], _ volume: VolumeInfo) -> [Stratum] {
        let above = zip(trail, trail.dropFirst()).reduce(Int64(0)) { sum, step in sum + step.0.children.filter { $0.bytes > step.1.bytes }.reduce(0) { $0 + $1.bytes } }
        // Kopien ohne eigenen Platz zählen beim Messen mehrfach, der Ausschnitt darf nicht über das Belegte hinausragen.
        let open = min(volume.used, trail.last!.bytes), before = min(above, volume.used - open)
        return [Stratum(id: "darüber", title: "", bytes: before, color: Tone.bar, style: .sea),
                Stratum(id: "offen", title: friendlyName(trail.last!.url, home: model.places.home), bytes: open, color: Tone.glow, style: .beam),
                Stratum(id: "darunter", title: L("Other", "Übriges"), bytes: volume.used - open - before, color: Tone.bar, style: .sea)]
    }

    /// Der ganze Ordner oder das, worauf der Zeiger steht.
    private func shown(_ level: MapLevel) -> (bytes: Int64, text: String) {
        let all = level.folder.bytes
        func named(_ title: String, _ bytes: Int64) -> (Int64, String) { (bytes, "\(title) · \((Double(bytes) / Double(max(1, all))).asShare)") }
        if let entry = level.entries.first(where: { $0.id == hovered }) { return named(entry.title, entry.bytes) }
        if let rest = level.strata.first(where: { $0.id == hovered }) { return named(rest.title, rest.bytes) }
        return (all, all == 0 ? L("This folder is empty", "Dieser Ordner ist leer") : "in \(level.folder.files.counted(L("file", "Datei"), L("files", "Dateien")))")
    }

    /// Der ganze Weg, solange er passt. Sonst wird der Anfang zum Symbol und die Mitte fällt weg; beide Enden bleiben erreichbar.
    private func path(_ trail: [FolderNode]) -> some View {
        ViewThatFits(in: .horizontal) {
            crumbs(trail, from: 0).fixedSize()
            if trail.count > 1 { crumbs(trail, from: 1).fixedSize() }
            if trail.count > 3 { crumbs(trail, from: trail.count - 2).fixedSize() }
            crumbs(trail, from: trail.count - 1)
        }
        .frame(maxWidth: .infinity, alignment: .leading).frame(height: 28)
    }

    private func crumbs(_ trail: [FolderNode], from start: Int) -> some View {
        HStack(spacing: 6) {
            if trail.count > 1 {
                Button { up(to: trail.count - 2) } label: { Image(systemName: "chevron.left").font(.system(size: 12, weight: .semibold)).frame(width: 28, height: 28).background(Tone.glass, in: .circle).contentShape(.circle) }
                    .buttonStyle(PressStyle()).foregroundStyle(Tone.ink).help(L("Up one level", "Eine Ebene zurück")).accessibilityLabel(L("Up one level", "Eine Ebene zurück")).padding(.trailing, 4)
            }
            if start > 0 {
                let root = trail[0].url, name = friendlyName(root, home: model.places.home)
                Button { up(to: 0) } label: { Image(systemName: root.path == model.places.home.path ? "house" : "folder").font(.system(size: 12)).frame(width: 20, height: 28).contentShape(.rect) }
                    .buttonStyle(.plain).foregroundStyle(Tone.ink.opacity(0.86)).help(name).accessibilityLabel(name)
                Image(systemName: start > 1 ? "ellipsis" : "chevron.right").font(.system(size: 10)).foregroundStyle(Tone.inkSoft)
            }
            ForEach(Array(trail.enumerated()).dropFirst(start), id: \.element.id) { index, node in
                let isLast = index == trail.count - 1
                if index > start { Image(systemName: "chevron.right").font(.system(size: 10)).foregroundStyle(Tone.inkSoft) }
                Button(friendlyName(node.url, home: model.places.home)) { up(to: index) }
                    .buttonStyle(.plain).font(.system(size: 13, weight: isLast ? .semibold : .regular)).foregroundStyle(Tone.ink.opacity(isLast ? 1 : 0.86))
                    .lineLimit(1).truncationMode(.middle).allowsHitTesting(!isLast).help(node.url.path)
            }
        }
    }

    private func up(to index: Int) { model.folderPath = Array(model.folderPath.prefix(index)) }

    // MARK: Liste

    private func list(_ level: MapLevel) -> some View {
        ViewThatFits(in: .vertical) {
            if level.entries.count <= 14 { rows(level) }
            ScrollView { rows(level) }.scrollBounceBehavior(.basedOnSize)
        }
        .card().frame(maxHeight: .infinity, alignment: .top)
        .id(level.folder.url).transition(.opacity)
    }

    private func rows(_ level: MapLevel) -> some View {
        LazyVStack(spacing: 0) {
            ForEach(level.entries) { entry in
                if entry.id != level.entries.first?.id { RowDivider() }
                FolderRow(entry: entry, share: Double(entry.bytes) / Double(max(1, level.folder.bytes)), isHovered: hovered == entry.id) { open(entry.id) }
                    .onHover { hovered = $0 ? entry.id : hovered == entry.id ? nil : hovered }
            }
            if level.rest >= 1000 {
                if !level.entries.isEmpty { RowDivider() }
                HStack {
                    Text(level.entries.isEmpty ? L("Only small files", "Nur kleine Dateien") : L("Small files", "Kleine Dateien"))
                    Spacer()
                    Text(level.rest.asSize).monospacedDigit()
                }
                .font(.system(size: 12)).foregroundStyle(Tone.inkSoft).padding(.horizontal, 16).padding(.vertical, 11)
            }
        }
    }
}

private struct FolderRow: View {
    @Environment(AppModel.self) private var model
    let entry: MapEntry
    let share: Double
    let isHovered: Bool
    let action: () -> Void
    var body: some View {
        HStack(spacing: 11) {
            RoundedRectangle(cornerRadius: 3).fill(entry.color).frame(width: 12, height: 12)
            VStack(alignment: .leading, spacing: 2) {
                Text(entry.title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink).lineLimit(1).truncationMode(.middle)
                Text(share.asShare).font(.system(size: 11)).monospacedDigit().foregroundStyle(Tone.inkSoft)
            }
            Spacer(minLength: 6)
            VStack(alignment: .trailing, spacing: 2) {
                Text(entry.bytes.asSize).font(.system(size: 13, weight: .semibold)).monospacedDigit().foregroundStyle(Tone.ink).fixedSize()
                FileButtons(url: entry.url, title: entry.title).font(.system(size: 11)).frame(height: 13).opacity(isHovered ? 1 : 0)
            }
            Image(systemName: "chevron.right").font(.system(size: 11, weight: .semibold)).foregroundStyle(isHovered ? Tone.accent : Tone.inkSoft).opacity(entry.opens ? 1 : 0)
        }
        .padding(.horizontal, 16).padding(.vertical, 7)
        .background { Rectangle().fill(Tone.accent.opacity(isHovered ? 0.09 : 0)) }.contentShape(.rect)
        .onTapGesture(perform: action)
        .contextMenu {
            Button(L("Preview", "Vorschau")) { model.preview = entry.url }
            Button(L("Show in Finder", "Im Finder zeigen")) { model.reveal(entry.url) }
        }
        .help(entry.title)
        .accessibilityElement(children: .contain).accessibilityLabel("\(entry.title), \(entry.bytes.asSize), \(share.asShare)")
        .accessibilityAddTraits(.isButton).accessibilityAction(.default, action)
    }
}

/// Dateitypen als Schichten. Unter dem Zeiger nennt die Zahl daneben den einzelnen Typ.
struct KindStage: View {
    let kinds: [KindUsage]
    @Binding var hovered: FileKind?
    let choose: (FileKind) -> Void
    var body: some View {
        let shown = kinds.first { $0.kind == hovered }, bytes = shown?.bytes ?? kinds.reduce(0) { $0 + $1.bytes }
        HStack(spacing: 28) {
            VesselView(strata: kinds.map { Stratum(id: $0.id.rawValue, title: $0.kind.title, bytes: $0.bytes, color: Tone.kind($0.kind)) }, showsNames: true, key: "typen",
                       highlighted: hovered?.rawValue, onHover: { hovered = $0.flatMap(FileKind.init) }) { if let kind = FileKind(rawValue: $0) { choose(kind) } }
                .frame(width: 300)
            VStack(alignment: .leading, spacing: 3) {
                Text(bytes.asSize).font(.display(36)).foregroundStyle(Tone.ink).lineLimit(1).contentTransition(.numericText(value: Double(bytes)))
                Text(shown?.kind.title ?? "in \(kinds.reduce(0) { $0 + $1.files }.counted(L("file", "Datei"), L("files", "Dateien")))").font(.system(size: 13)).foregroundStyle(Tone.inkSoft)
            }
            Spacer(minLength: 0)
        }
        .animation(Motion.quick, value: hovered)
        .padding(16).frame(height: 188).nightStage().padding(.horizontal, 32).padding(.bottom, 16)
    }
}

extension Double {
    var asShare: String {
        // Fast voll ist nicht voll: Auch oben steht nie eine Zahl, die der Rest widerlegt.
        self > 0 && self < 0.01 ? L("< 1%", "< 1 %") : self > 0.99 && self < 1 ? L("> 99%", "> 99 %") : formatted(.percent.precision(.fractionLength(0)).locale(Language.current.locale))
    }
}
