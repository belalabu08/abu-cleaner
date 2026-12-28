import SwiftUI

/// Bekannte Ordner so benennen, wie der Finder sie in der gewählten Sprache zeigt.
@MainActor func friendlyName(_ url: URL, home: URL) -> String {
    let path = url.path, base = home.path
    if path == base { return L("Home folder", "Benutzerordner") }
    if url.deletingLastPathComponent().path == base, let name = Places.finderNames[url.lastPathComponent] { return name.text }
    return url.lastPathComponent
}

/// Ordnerwahl für alle Suchen.
struct FolderMenu: View {
    @Environment(AppModel.self) private var model
    let folder: URL
    let choose: (URL) -> Void
    var body: some View {
        Menu {
            Button(L("Entire home folder", "Ganzer Benutzerordner")) { choose(model.places.home) }
            Button(L("Choose folder…", "Ordner wählen …")) { model.chooseFolder(choose) }
        } label: { MenuFace(text: friendlyName(folder, home: model.places.home), symbol: "folder") }
        .menuStyle(.button).menuIndicator(.hidden).buttonStyle(SideButtonStyle()).fixedSize().help(folder.path)
    }
}

/// Beschriftung aller Aufklappmenüs, passend zu den übrigen Knöpfen.
private struct MenuFace: View {
    let text: String
    var symbol: String?
    var body: some View {
        HStack(spacing: 7) {
            if let symbol { Image(systemName: symbol).foregroundStyle(Tone.accent) }
            Text(text).lineLimit(1).truncationMode(.middle)
            Image(systemName: "chevron.down").font(.system(size: 9, weight: .bold)).foregroundStyle(Tone.inkSoft)
        }
    }
}

struct ChoiceMenu<Choices: View>: View {
    let title: String
    let current: String
    @ViewBuilder var choices: Choices
    var body: some View {
        Menu { choices.pickerStyle(.inline).labelsHidden() } label: { MenuFace(text: current) }
            .menuStyle(.button).menuIndicator(.hidden).buttonStyle(SideButtonStyle()).fixedSize()
            .help(title).accessibilityLabel(title).accessibilityValue(current)
    }
}

private enum LargeOrder: Choice {
    case size, age
    var title: String { switch self { case .size: L("Largest first", "Größte zuerst"); case .age: L("Oldest first", "Älteste zuerst") } }
}

struct StorageScreen: View {
    @Environment(AppModel.self) private var model
    @State private var order = LargeOrder.size

    var body: some View {
        @Bindable var model = model
        VStack(spacing: 0) {
            ScreenHeader(title: L("Storage", "Speicher"), text: L("What takes up how much space", "Was wie viel Platz braucht")) {
                if model.storage.state == .done {
                    FolderMenu(folder: model.storageRoot) { model.scanStorage($0) }
                    Button(L("Measure again", "Neu messen")) { model.scanStorage(model.storageRoot) }.buttonStyle(SideButtonStyle())
                }
            }
            ScanContent(scan: model.storage, progress: L("Measuring folders", "Ordner messen"), restart: { model.scanStorage(model.storageRoot) }) {
                Message(title: L("Where’s all the space?", "Wo steckt der Platz?")) {
                    FolderMenu(folder: model.storageRoot) { model.scanStorage($0) }
                    Button(L("Measure", "Messen")) { model.scanStorage(model.storageRoot) }.buttonStyle(MainButtonStyle())
                }
            } done: { map in
                SubBar { TabPicker(selection: $model.storageTab) } trailing: {
                    switch model.storageTab {
                    case .folders, .kinds: EmptyView()
                    case .large:
                        if !map.largeFiles.isEmpty {
                            Text("\(map.largeFiles.count.counted(L("file", "Datei"), L("files", "Dateien"))) · \(map.largeFiles.reduce(0) { $0 + $1.bytes }.asSize)")
                            ChoiceMenu(title: L("Sort by", "Reihenfolge"), current: order.title) { Picker(L("Sort by", "Reihenfolge"), selection: $order) { ForEach(LargeOrder.allCases, id: \.self) { Text($0.title) } } }
                        }
                    }
                }
                if map.skippedProtected {
                    Notice(symbol: "lock", tint: Tone.caution, text: L("Protected folders not included", "Geschützte Ordner fehlen")) {
                        Button(L("Allow access", "Zugriff erlauben")) { model.showsSettings = true }.buttonStyle(SideButtonStyle())
                    }
                    .padding(.horizontal, 32).padding(.bottom, 14)
                }
                switch model.storageTab {
                case .folders: FolderList(map: map)
                case .kinds: KindList(map: map)
                case .large: LargeList(map: map, order: order)
                }
            }
        }
    }
}

/// Vorschau und Finder, überall gleich.
struct FileButtons: View {
    @Environment(AppModel.self) private var model
    let url: URL
    let title: String
    /// Aus, wenn die Vorschau die Datei erst herunterladen müsste.
    var canPreview = true
    var body: some View {
        HStack(spacing: 8) {
            if canPreview { Button { model.preview = url } label: { Image(systemName: "eye") }
                .help(L("Preview", "Vorschau")).accessibilityLabel(L("Preview \(title)", "Vorschau von \(title)")) }
            Button { model.reveal(url) } label: { Image(systemName: "folder") }
                .help(L("Show in Finder", "Im Finder zeigen")).accessibilityLabel(L("Show \(title) in Finder", "\(title) im Finder zeigen"))
        }
        .buttonStyle(.borderless).foregroundStyle(Tone.inkSoft)
    }
}

/// Auswählbare Liste persönlicher Dateien mit Fußleiste, gemeinsam für Dateitypen und große Dateien.
private struct FileRows: View {
    @Environment(AppModel.self) private var model
    let files: [FoundFile]
    var body: some View {
        @Bindable var model = model
        ForEach(files) { file in
            if file != files.first { RowDivider() }
            SelectRow(url: file.url, title: file.url.lastPathComponent,
                      detail: "\(file.url.deletingLastPathComponent().shortPath(home: model.places.home)) · \(file.modified.asDay)",
                      bytes: file.bytes, isOn: .member(file.url, of: $model.fileSelection), about: { .file(file.url, isInCloud: file.isInCloud) }) {
                if file.isInCloud { Tag(text: "iCloud") }
            }
        }
    }
}

private struct FileBar: View {
    @Environment(AppModel.self) private var model
    let map: StorageMap
    var body: some View {
        var seen = Set<URL>()
        let selected = (map.largeFiles + map.kinds.flatMap(\.largest)).filter { model.fileSelection.contains($0.url) && seen.insert($0.url).inserted }
        ActionBar(count: selected.count, bytes: selected.reduce(0) { $0 + $1.bytes }) {
            model.review(RemovalPlan(title: P("Remove these files?", "Diese Dateien entfernen?"), items: selected.map { RemovalItem(file: $0) }, hint: cloudHint(selected)))
        }
    }
}

private struct KindList: View {
    @Environment(AppModel.self) private var model
    let map: StorageMap
    @State private var open: FileKind?
    @State private var hovered: FileKind?

    var body: some View {
        let kinds = map.kinds.filter { $0.bytes > 0 }.sorted { $0.bytes > $1.bytes }, total = max(1, kinds.reduce(0) { $0 + $1.bytes })
        if kinds.isEmpty {
            Message(title: L("No files", "Keine Dateien")) { EmptyView() }
        } else {
            VStack(spacing: 0) {
                KindStage(kinds: kinds, hovered: $hovered) { toggle($0) }
                ScrollView {
                    VStack(spacing: 0) {
                        ForEach(kinds) { usage in
                            if usage.kind != kinds.first?.kind { RowDivider() }
                            header(usage, total)
                            if open == usage.kind {
                                VStack(spacing: 0) {
                                    if usage.largest.isEmpty {
                                        Text(L("Only small files or media libraries", "Nur kleine Dateien oder Mediatheken")).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).padding(14)
                                    }
                                    FileRows(files: usage.largest)
                                }
                                .background(Tone.canvas.opacity(0.6)).transition(.opacity)
                            }
                        }
                    }
                    .card().padding(.horizontal, 32).padding(.bottom, 24)
                }
                .softEdges()
                FileBar(map: map)
            }
        }
    }

    private func toggle(_ kind: FileKind) { Motion.run { open = open == kind ? nil : kind } }

    private func header(_ usage: KindUsage, _ total: Int64) -> some View {
        Button { toggle(usage.kind) } label: {
            HStack(spacing: 12) {
                RoundedRectangle(cornerRadius: 3).fill(Tone.kind(usage.kind)).frame(width: 12, height: 12)
                Text(usage.kind.title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                Text(usage.files.counted(L("file", "Datei"), L("files", "Dateien"))).font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
                Spacer()
                Text((Double(usage.bytes) / Double(total)).asShare)
                    .font(.system(size: 12)).monospacedDigit().foregroundStyle(Tone.inkSoft)
                Text(usage.bytes.asSize).font(.system(size: 13, weight: .semibold)).monospacedDigit().foregroundStyle(Tone.ink)
                    .frame(width: 84, alignment: .trailing)
                Image(systemName: "chevron.right").font(.system(size: 11)).foregroundStyle(Tone.inkSoft).rotationEffect(.degrees(open == usage.kind ? 90 : 0)).frame(width: 12)
            }
            .padding(.horizontal, 16).padding(.vertical, 12)
            .background { Rectangle().fill(Tone.accent.opacity(hovered == usage.kind ? 0.09 : 0)) }.contentShape(.rect)
        }
        .buttonStyle(.plain).onHover { hovered = $0 ? usage.kind : hovered == usage.kind ? nil : hovered }
    }
}

private struct LargeList: View {
    @Environment(AppModel.self) private var model
    let map: StorageMap
    let order: LargeOrder

    var body: some View {
        let files = order == .size ? map.largeFiles : map.largeFiles.sorted { $0.modified < $1.modified }
        if files.isEmpty {
            Message(mood: .content, title: L("Nothing of \(StorageMapper.largeLimit.asSize) or more", "Nichts ab \(StorageMapper.largeLimit.asSize)")) { EmptyView() }
        } else {
            VStack(spacing: 0) {
                ScrollView {
                    LazyVStack(spacing: 0) { FileRows(files: files) }.card().padding(.horizontal, 32).padding(.bottom, 24)
                }
                .softEdges()
                FileBar(map: map)
            }
        }
    }
}

extension RemovalItem {
    init(file: FoundFile, risk: Risk? = nil, twin: URL? = nil, companion: URL? = nil, isClone: Bool = false) {
        self.init(url: file.url, title: Phrase(file.url.lastPathComponent), bytes: file.bytes, scope: .personalFile, stamp: file.stamp,
                  note: file.isInCloud ? P("iCloud: disappears from all your devices.", "iCloud: verschwindet auf allen Geräten.") : nil, twin: twin,
                  companion: companion, risk: file.isInCloud ? .high : risk ?? file.risk,
                  about: .file(file.url, isInCloud: file.isInCloud, twin: twin?.lastPathComponent, isClone: isClone, companion: companion?.lastPathComponent))
    }
}

func cloudHint(_ files: [FoundFile]) -> Phrase? {
    files.contains(where: \.isInCloud) ? P("iCloud files disappear from all your devices.", "iCloud-Dateien verschwinden auf allen deinen Geräten.") : nil
}

struct UnreadableNotice: View {
    @Environment(AppModel.self) private var model
    let count: Int
    var body: some View {
        Notice(symbol: "lock", tint: Tone.caution, text: L("\(count.formatted(.number.locale(Language.current.locale))) couldn’t be read", "\(count.formatted(.number.locale(Language.current.locale))) nicht lesbar")) {
            if !model.hasFullAccess { Button(L("Allow access", "Zugriff erlauben")) { model.showsSettings = true }.buttonStyle(SideButtonStyle()) }
        }
    }
}
