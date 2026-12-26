import SwiftUI

struct DuplicatesScreen: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var model = model
        VStack(spacing: 0) {
            ScreenHeader(title: "Doppeltes", text: model.duplicateTab == .exact
                ? "Eine Fassung bleibt immer"
                : "Du entscheidest Bild für Bild") {
                switch model.duplicateTab {
                case .exact:
                    if model.duplicates.state == .done, model.duplicates.value?.groups.isEmpty == false {
                        DuplicateControls()
                        Button("Neu suchen") { model.scanDuplicates() }.buttonStyle(SideButtonStyle())
                    }
                case .photos:
                    if model.photos.state == .done, model.photos.value?.groups.isEmpty == false {
                        FolderMenu(folder: model.duplicateFolder) { model.duplicateFolder = $0 }
                        Button("Neu suchen") { model.scanPhotos() }.buttonStyle(SideButtonStyle())
                    }
                }
            }
            SubBar { TabPicker(selection: $model.duplicateTab) } trailing: {
                switch model.duplicateTab {
                case .exact: if model.duplicates.state == .done, let groups = model.duplicates.value?.groups, !groups.isEmpty { Text(groups.count.counted("Gruppe", "Gruppen")) }
                case .photos: if model.photos.state == .done, let found = model.photos.value, !found.groups.isEmpty { Text("\(found.groups.count.counted("Gruppe", "Gruppen")) aus \(found.examined.counted("Bild", "Bildern"))") }
                }
            }
            switch model.duplicateTab {
            case .exact: ExactList()
            case .photos: PhotoList()
            }
        }
    }
}

/// Wo und ab welcher Größe gesucht wird.
private struct DuplicateControls: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var model = model
        FolderMenu(folder: model.duplicateFolder) { model.duplicateFolder = $0 }
        ChoiceMenu(title: "Mindestgröße", current: "Ab \(model.duplicateMinimum.asSize)") {
            Picker("Ab", selection: $model.duplicateMinimum) {
                ForEach([100_000, 1_000_000, 10_000_000, 100_000_000] as [Int64], id: \.self) { Text($0.asSize).tag($0) }
            }
        }
    }
}

private struct ExactList: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        @Bindable var model = model
        let result = model.duplicates.value ?? DuplicateResult()
        let groups = result.groups
        let selection = model.duplicateSelection
        VStack(spacing: 0) {
            ScanContent(scan: model.duplicates, progress: "Dateien erfassen", restart: model.scanDuplicates) {
                Message(title: "Was gibt es doppelt?") {
                    DuplicateControls()
                    Button("Suchen") { model.scanDuplicates() }.buttonStyle(MainButtonStyle())
                }
            } done: { _ in
                if groups.isEmpty {
                    Message(mood: .content, title: "Nichts doppelt ab \(model.duplicateMinimum.asSize)") {
                        DuplicateControls()
                        Button("Neu suchen") { model.scanDuplicates() }.buttonStyle(SideButtonStyle())
                    }
                } else {
                ScrollView {
                    LazyVStack(spacing: 14) {
                        if result.unreadable > 0 { UnreadableNotice(count: result.unreadable) }
                        ForEach(groups) { group in card(group) }
                    }
                    .padding(.horizontal, 32).padding(.bottom, 24)
                }
                .softEdges()
                let shared = groups.contains { group in group.clones.contains { selection.contains($0) } }
                ActionBar(count: selection.count, bytes: groups.reduce(0) { $0 + $1.savings(removing: selection) },
                          note: shared ? "Klone zählen nicht mit" : nil, action: { review(groups, selection) }) {
                    if !selection.isEmpty { Button("Keine") { model.duplicateSelection = [] }.buttonStyle(SideButtonStyle()) }
                    Button("Kopien auswählen") {
                        model.duplicateSelection = Set(groups.flatMap { group in
                            let keeper = group.files.first { $0.url == group.suggestedKeeper } ?? group.files[0]
                            return group.files.map(\.url).filter { $0 != keeper.url }
                        })
                    }
                    .buttonStyle(SideButtonStyle())
                    .help("Wählt in jeder Gruppe alle Dateien außer dem wahrscheinlichen Original aus")
                }
                }
            }
        }
    }
    private func review(_ groups: [DuplicateGroup], _ selection: Set<URL>) {
        var items: [RemovalItem] = [], files: [FoundFile] = []
        for group in groups {
            guard let keeper = group.files.first(where: { !selection.contains($0.url) }) else { continue }
            for file in group.files where selection.contains(file.url) {
                var item = RemovalItem(file: file, risk: .low, twin: keeper.url, isClone: group.clones.contains(file.url))
                let stays = "Es bleibt: \(keeper.url.shortPath(home: model.places.home))"
                item.note = [stays, item.note].compactMap { $0 }.joined(separator: ". ")
                items.append(item)
                files.append(file)
            }
        }
        let clones = groups.contains { !$0.clones.isDisjoint(with: selection) }
        let hint = [cloudHint(files), clones ? "Manche Kopien teilen sich den Speicher und schaffen kaum Platz." : nil]
            .compactMap { $0 }.joined(separator: " ")
        model.review(RemovalPlan(title: "Diese Kopien entfernen?", items: items, hint: hint.isEmpty ? nil : hint))
    }

    private func card(_ group: DuplicateGroup) -> some View {
        @Bindable var model = model
        let free = group.files.filter { !model.duplicateSelection.contains($0.url) }
        return VStack(spacing: 0) {
            HStack {
                Text("\(group.files.count) × \(group.bytesEach.asSize)")
                    .font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
                Spacer()
            }
            .padding(.horizontal, 16).padding(.vertical, 11)
            ForEach(group.files) { file in
                RowDivider()
                let last = free.count == 1 && free.first == file
                SelectRow(url: file.url, title: file.url.lastPathComponent,
                          detail: "\(file.url.deletingLastPathComponent().shortPath(home: model.places.home)) · \(file.modified.asDay)",
                          bytes: file.bytes,
                          isOn: .member(file.url, of: $model.duplicateSelection), isLocked: last,
                          about: last ? nil : { .file(file.url, isInCloud: file.isInCloud, twin: (free.first { $0 != file } ?? file).url.shortPath(home: model.places.home), isClone: group.clones.contains(file.url)) }) {
                    if last { Tag(text: "Bleibt", tint: Tone.accent) }
                    if group.clones.contains(file.url) { Tag(text: "Teilt Speicher").help("Diese Datei belegt keinen eigenen Platz (APFS-Klon)") }
                    if file.isInCloud { Tag(text: "iCloud") }
                }
            }
        }
        .card()
    }
}

/// Ähnliche Fotos nebeneinander, mit Größe und Datum zum Vergleichen.
private struct PhotoList: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        @Bindable var model = model
        let result = model.photos.value ?? PhotoResult()
        ScanContent(scan: model.photos, progress: "Fotos erfassen", restart: model.scanPhotos) {
            Message(title: "Welche Fotos ähneln sich?", text: "Ohne Fotos-App: Sie hat links einen eigenen Bereich „Duplikate“.") {
                FolderMenu(folder: model.duplicateFolder) { model.duplicateFolder = $0 }
                Button("Vergleichen") { model.scanPhotos() }.buttonStyle(MainButtonStyle())
            }
        } done: { _ in
            if result.groups.isEmpty {
                Message(mood: .content, title: "Keine ähnlichen Fotos",
                        text: "\(result.examined.counted("Bild", "Bilder")) angesehen") {
                    FolderMenu(folder: model.duplicateFolder) { model.duplicateFolder = $0 }
                    Button("Neu suchen") { model.scanPhotos() }.buttonStyle(SideButtonStyle())
                }
            } else {
                ScrollView {
                    LazyVStack(spacing: 14) { ForEach(result.groups) { group($0) } }.padding(.horizontal, 32).padding(.bottom, 24)
                }
                .softEdges()
                let selected = result.groups.flatMap { $0.photos }.filter { model.photoSelection.contains($0.url) }
                ActionBar(count: selected.count, bytes: selected.reduce(0) { $0 + $1.file.bytes }) { review(result.groups) }
            }
        }
    }

    private func review(_ groups: [PhotoGroup]) {
        var items: [RemovalItem] = []
        for group in groups {
            guard let keeper = group.photos.first(where: { !model.photoSelection.contains($0.url) }) else { continue }
            for photo in group.photos where model.photoSelection.contains(photo.url) {
                var item = RemovalItem(file: photo.file, risk: .high, companion: keeper.url)
                item.note = ["Es bleibt: \(keeper.url.shortPath(home: model.places.home))", item.note].compactMap { $0 }.joined(separator: ". ")
                items.append(item)
            }
        }
        model.review(RemovalPlan(title: "Diese Fotos entfernen?", items: items,
                                 hint: "Ähnlich, aber nicht gleich. Sieh sie dir vorher an."))
    }

    private func group(_ group: PhotoGroup) -> some View {
        @Bindable var model = model
        let free = group.photos.filter { !model.photoSelection.contains($0.url) }
        return VStack(alignment: .leading, spacing: 12) {
            Text("\(group.photos.count) ähnliche Bilder").font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
            ScrollView(.horizontal) {
                HStack(alignment: .top, spacing: 14) {
                    ForEach(group.photos) { photo in
                        PhotoCard(photo: photo, isBest: photo.url == group.best, isLast: free.count == 1 && free.first == photo,
                                  other: free.first { $0 != photo }?.url.lastPathComponent,
                                  isOn: .member(photo.url, of: $model.photoSelection))
                    }
                }
                .padding(.bottom, 4)
            }
        }
        .padding(16).frame(maxWidth: .infinity, alignment: .leading).card()
    }
}

private struct PhotoCard: View {
    @Environment(AppModel.self) private var model
    let photo: PhotoFile
    let isBest: Bool
    let isLast: Bool
    /// Ein Bild der Gruppe, das bleibt.
    let other: String?
    @Binding var isOn: Bool
    @State private var image: CGImage?

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Button { model.preview = photo.url } label: {
                ZStack {
                    RoundedRectangle(cornerRadius: 8).fill(Tone.canvas)
                    if let image {
                        Image(decorative: image, scale: 1).resizable().aspectRatio(contentMode: .fit).clipShape(.rect(cornerRadius: 4)).padding(4)
                    } else { ProgressView().controlSize(.small) }
                }
                .frame(width: 216, height: 150)
                .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(isOn ? Tone.alert : Tone.line, lineWidth: isOn ? 2 : 1))
                .opacity(isOn ? 0.6 : 1).scaleEffect(isOn && !Motion.isReduced ? 0.96 : 1).animation(Motion.quick, value: isOn)
            }
            .buttonStyle(.plain).help("Groß ansehen").accessibilityLabel("Vorschau von \(photo.url.lastPathComponent)")
            HStack(spacing: 8) {
                Toggle(isOn: $isOn) { Text(photo.url.lastPathComponent).font(.system(size: 12, weight: .medium)).lineLimit(1).truncationMode(.middle) }
                    .toggleStyle(.checkbox).disabled(isLast)
                Spacer(minLength: 0)
                if let other { AboutButton(title: photo.url.lastPathComponent, url: photo.url) { .file(photo.url, isInCloud: photo.file.isInCloud, companion: other) } }
                Button { model.reveal(photo.url) } label: { Image(systemName: "folder") }.buttonStyle(.borderless).foregroundStyle(Tone.inkSoft)
                    .help("Im Finder zeigen").accessibilityLabel("\(photo.url.lastPathComponent) im Finder zeigen")
            }
            Text("\(photo.width) × \(photo.height), \(photo.file.bytes.asSize)").font(.system(size: 11)).monospacedDigit().foregroundStyle(Tone.inkSoft).help("Geändert am \(photo.file.modified.asDay)")
            HStack(spacing: 6) {
                if isBest { Tag(text: "Größte Auflösung", tint: Tone.accent) }
                if isLast { Tag(text: "Bleibt", tint: Tone.accent) }
                if photo.file.isInCloud { Tag(text: "iCloud") }
            }
        }
        .frame(width: 216)
        .task {
            let url = photo.url
            image = try? await inBackground { SimilarPhotoScanner.thumbnail(url, size: 432) }
        }
    }
}
