import SwiftUI

struct CloudScreen: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var cloud = model.cloud
        VStack(spacing: 0) {
            ScreenHeader(title: "iCloud", text: cloud.tab == .files ? L("Off this Mac only, or gone everywhere", "Nur vom Mac oder überall weg") : L("Deleted here, gone on all your devices", "Hier gelöscht, überall weg")) {
                switch cloud.tab {
                case .copies: if cloud.copies.state == .done { Button(L("Scan again", "Neu suchen")) { cloud.compare() }.buttonStyle(SideButtonStyle()) }
                case .all: if cloud.all.state == .done { Button(L("Reload", "Neu laden")) { cloud.load() }.buttonStyle(SideButtonStyle()) }
                case .files: if model.cloudFiles.scan.state == .done { Button(L("Scan again", "Neu suchen")) { model.cloudFiles.load() }.buttonStyle(SideButtonStyle()) }
                }
            }
            SubBar { TabPicker(selection: $cloud.tab) } trailing: {
                switch cloud.tab {
                case .copies: TabPicker(selection: $cloud.copyKind)
                case .all: if cloud.all.state == .done, let photos = cloud.all.value, !photos.isEmpty { ArrangementMenus(photos: photos) }
                case .files: if model.cloudFiles.scan.state == .done, !model.cloudFiles.files.isEmpty { FileMenus(files: model.cloudFiles) }
                }
            }
            if cloud.tab == .files { CloudFileList(files: model.cloudFiles) }
            else if cloud.isDenied {
                Message(symbol: "lock", title: L("Photos are locked", "Fotos sind gesperrt"), text: L("Allow access for Abu Cleaner under “Photos” in System Settings.", "Erlaube Abu Cleaner den Zugriff in den Systemeinstellungen unter „Fotos“.")) {
                    Button(L("Try again", "Erneut versuchen")) { cloud.tab == .copies ? cloud.compare() : cloud.load() }.buttonStyle(SideButtonStyle())
                    Button(L("Open Settings", "Einstellungen öffnen")) { model.openSettings("x-apple.systempreferences:com.apple.preference.security?Privacy_Photos") }.buttonStyle(MainButtonStyle())
                }
            } else {
                switch cloud.tab {
                case .copies: CopyList(cloud: cloud)
                case .all, .files: PhotoGrid(cloud: cloud)
                }
            }
        }
        .sheet(isPresented: Binding(get: { if case .none = cloud.stage { false } else { true } }, set: { if !$0 { cloud.close() } })) { CloudSheet().environment(model) }
        .sheet(isPresented: Binding(get: { if case .none = model.cloudFiles.stage { false } else { true } }, set: { if !$0 { model.cloudFiles.close() } })) { OffloadSheet(files: model.cloudFiles).environment(model) }
    }
}

/// Jahr und Reihenfolge. Zur Wahl steht nur, was die Sammlung hergibt.
private struct ArrangementMenus: View {
    @Environment(AppModel.self) private var model
    let photos: [LibraryPhoto]
    var body: some View {
        let cloud = model.cloud, active = cloud.active
        let period = Binding(get: { active.period }, set: { cloud.arrangement = active; cloud.arrangement.period = $0 })
        let order = Binding(get: { active.order }, set: { cloud.arrangement = active; cloud.arrangement.order = $0 })
        HStack(spacing: 8) {
            ChoiceMenu(title: L("Year", "Jahr"), current: active.period.title) {
                Picker(L("Year", "Jahr"), selection: period) { ForEach(PhotoArrangement.periods(in: photos.filter(active.filter.matches)), id: \.self) { Text($0.title) } }
            }
            ChoiceMenu(title: L("Sort by", "Reihenfolge"), current: active.order.title) {
                Picker(L("Sort by", "Reihenfolge"), selection: order) { ForEach(PhotoArrangement.orders(in: photos.filter(active.filter.matches)), id: \.self) { Text($0.title) } }
            }
        }
    }
}

// MARK: Kopien

private struct CopyList: View {
    @Environment(AppModel.self) private var model
    let cloud: CloudModel
    private var isVideo: Bool { cloud.copyKind == .videos }
    private func counted(_ count: Int) -> String { isVideo ? count.counted("Video", "Videos") : count.counted(L("photo", "Foto"), L("photos", "Fotos")) }
    var body: some View {
        ScanContent(scan: cloud.copies, progress: L("Listing photos and videos", "Fotos und Videos erfassen"), restart: cloud.compare) {
            Message(title: L("What do you have twice?", "Was hast du doppelt?"), text: L("Compares photos and videos, only on this Mac. macOS asks once for access.", "Vergleicht Fotos und Videos, nur auf diesem Mac. macOS fragt einmal nach Zugriff.")) {
                Button(L("Compare", "Vergleichen")) { cloud.compare() }.buttonStyle(MainButtonStyle())
            }
        } done: { result in
            let part = result[cloud.copyKind]
            if part.groups.isEmpty {
                Message(mood: .content, title: isVideo ? L("No video copies", "Keine Video-Kopien") : L("No photo copies", "Keine Foto-Kopien"),
                        text: [L("Looked at \(counted(part.examined))", "\(counted(part.examined)) angesehen"), part.unseen > 0 ? L("\(counted(part.unseen)) had no preview on this Mac", "\(counted(part.unseen)) ohne Vorschau auf diesem Mac") : nil].compactMap { $0 }.joined(separator: " · ")) {
                    Button(L("Scan again", "Neu suchen")) { cloud.compare() }.buttonStyle(SideButtonStyle())
                }
            } else {
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 14) {
                        summary(part).padding(.horizontal, 4)
                        if part.unseen > 0 { Notice(text: L("\(counted(part.unseen)) without a preview on this Mac not compared", "\(counted(part.unseen)) ohne Vorschau auf diesem Mac nicht verglichen")) }
                        ForEach(part.groups) { group($0) }
                    }
                    .padding(.horizontal, 32).padding(.bottom, 24)
                }
                .id(cloud.copyKind) // Jeder Bereich fängt oben an.
                .softEdges()
                let chosen = cloud.chosenCopies
                PhotoBar(photos: chosen, hidden: 0) { cloud.review(chosen) } extra: {
                    if !chosen.isEmpty { Button(L("None", "Keine")) { cloud.clearCopies() }.buttonStyle(SideButtonStyle()) }
                    Button(L("Select copies", "Kopien auswählen")) { cloud.chooseCopies() }.buttonStyle(SideButtonStyle()).disabled(part.groups.allSatisfy(\.copies.isEmpty))
                        .help(L("Only copies of the same shot. The best one and your favorites stay.", "Nur Kopien derselben Aufnahme. Die beste und deine Favoriten bleiben."))
                }
            }
        }
    }

    private func summary(_ part: PhotoCopyResult.Part) -> some View {
        HStack(spacing: 6) {
            Text(L("\(part.groups.count.counted(L("group", "Gruppe"), L("groups", "Gruppen"))) from \(counted(part.examined))", "\(part.groups.count.counted(L("group", "Gruppe"), L("groups", "Gruppen"))) aus \(counted(part.examined))")).fontWeight(.semibold).foregroundStyle(Tone.ink)
            if isVideo { Text(L("· Compared by preview image, length and date", "· Verglichen nach Vorschaubild, Länge und Datum")).foregroundStyle(Tone.inkSoft) }
        }
        .font(.system(size: 13)).monospacedDigit()
    }

    private func title(_ group: PhotoCopyGroup) -> String {
        let count = group.photos.count
        if group.isSameShot { return isVideo ? L("\(count) × the same video", "\(count) × dasselbe Video") : L("\(count) × the same shot", "\(count) × dieselbe Aufnahme") }
        return isVideo ? L("\(count) similar videos", "\(count) ähnliche Videos") : L("\(count) similar photos", "\(count) ähnliche Fotos")
    }

    private func group(_ group: PhotoCopyGroup) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 8) {
                Text(title(group))
                    .font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
                if let taken = group.best.taken { Text(taken.asDay).font(.system(size: 12)).foregroundStyle(Tone.inkSoft) }
            }
            ScrollView(.horizontal) {
                HStack(alignment: .top, spacing: 14) {
                    ForEach(group.photos) { photo in
                        let isKept = cloud.isKept(photo, in: group)
                        PhotoTile(photo: photo, isOn: cloud.copySelection.contains(photo.id), isKept: isKept, caption: photo.dimensions) { cloud.toggleCopy(photo, in: group) } tags: {
                            if isKept { Tag(text: L("Stays", "Bleibt"), tint: Tone.accent) }
                            else if group.isSameShot, photo == group.best { Tag(text: isVideo ? L("Best", "Bestes") : L("Best", "Beste"), tint: Tone.accent) }
                        }
                        .frame(width: 216)
                    }
                }
                .padding(.bottom, 4)
            }
        }
        .padding(16).frame(maxWidth: .infinity, alignment: .leading).card()
    }
}

// MARK: Alle Fotos

private struct PhotoGrid: View {
    let cloud: CloudModel
    var body: some View {
        ScanContent(scan: cloud.all, progress: L("Listing photos and videos", "Fotos und Videos erfassen"), restart: cloud.load) {
            Message(title: L("What’s in your photo library?", "Was steckt in deiner Mediathek?"), text: L("macOS asks once for access. Only previews may come from iCloud.", "macOS fragt einmal nach Zugriff. Aus iCloud kommen höchstens Vorschaubilder.")) {
                Button(L("Show", "Zeigen")) { cloud.load() }.buttonStyle(MainButtonStyle())
            }
        } done: { photos in
            if photos.isEmpty {
                Message(mood: .content, title: L("No photos", "Keine Fotos")) { Button(L("Reload", "Neu laden")) { cloud.load() }.buttonStyle(SideButtonStyle()) }
            } else {
                let shown = cloud.shown, active = cloud.active
                ScrollView {
                    VStack(alignment: .leading, spacing: 14) {
                        FilterChips(options: cloud.filterCounts.map { .init(value: $0.filter, title: $0.filter.title, count: $0.count) }, selected: active.filter) { cloud.arrangement = active; cloud.arrangement.filter = $0 }
                        summary(shown, of: photos.count)
                        LazyVGrid(columns: [GridItem(.adaptive(minimum: 168), spacing: 14)], spacing: 16) {
                            ForEach(shown) { photo in
                                PhotoTile(photo: photo, isOn: cloud.selection.contains(photo.id), isKept: false,
                                          caption: active.order == .sharpest ? photo.dimensions : photo.taken?.asDay ?? L("No date", "Ohne Datum")) { cloud.selection.formSymmetricDifference([photo.id]) } tags: {}
                            }
                        }
                    }
                    .padding(18).card().padding(.horizontal, 32).padding(.bottom, 24)
                }
                .id(active) // Nach dem Umsortieren wieder oben anfangen.
                .softEdges()
                let chosen = cloud.chosen
                PhotoBar(photos: chosen, hidden: cloud.hiddenCount) { cloud.review(chosen) } extra: {
                    if !chosen.isEmpty { Button(L("None", "Keine")) { cloud.selection = [] }.buttonStyle(SideButtonStyle()) }
                    Button(L("Select all", "Alle auswählen")) { cloud.chooseShown() }.buttonStyle(SideButtonStyle()).disabled(shown.isEmpty || cloud.isEverythingShownChosen)
                        .help(L("Everything shown here, also further down", "Alles, was hier gezeigt wird, auch weiter unten"))
                }
            }
        }
    }

    private func summary(_ shown: [LibraryPhoto], of total: Int) -> some View {
        HStack(spacing: 6) {
            Text(shown.count == total ? total.counted(L("item", "Objekt"), L("items", "Objekte")) : L("\(shown.count.formatted(.number.locale(Language.current.locale))) of \(total.counted(L("item", "Objekt"), L("items", "Objekte")))", "\(shown.count.formatted(.number.locale(Language.current.locale))) von \(total.counted(L("item", "Objekt"), L("items", "Objekten")))"))
                .fontWeight(.semibold).foregroundStyle(Tone.ink)
            if let bytes = CloudModel.bytes(shown) { Text("· \(bytes.asSize)").foregroundStyle(Tone.inkSoft) }
            let unknown = shown.count { $0.bytes == nil }
            if unknown > 0 { Text(L("· \(unknown) without a size", "· \(unknown) ohne Größe")).foregroundStyle(Tone.inkSoft).help(L("Photos doesn’t know their size on this Mac yet. When sorted by size, they come last.", "Fotos kennt ihre Größe auf diesem Mac noch nicht. Nach Größe sortiert stehen sie am Ende.")) }
        }
        .font(.system(size: 13)).monospacedDigit()
    }
}

// MARK: Bausteine

extension LibraryPhoto {
    var dimensions: String { "\(width) × \(height)" }
    var length: String { Duration.seconds(seconds.rounded()).formatted(.time(pattern: seconds >= 3_600 ? .hourMinuteSecond : .minuteSecond)) }
    @MainActor var name: String {
        switch kind { case .photo: L("Photo", "Foto"); case .live: "Live Photo"; case .screenshot: L("Screenshot", "Bildschirmfoto"); case .video: "Video" }
    }
    /// Alles Bekannte in einer Zeile.
    @MainActor var details: String {
        [name, taken?.asDay, kind == .video ? length : nil, dimensions, bytes?.asSize, isFavorite ? L("Favorite", "Favorit") : nil].compactMap { $0 }.joined(separator: ", ")
    }
}

/// Vorschaubild aus der Mediathek, erst geladen, wenn es zu sehen ist.
private struct LibraryImage: View {
    @Environment(AppModel.self) private var model
    let photo: LibraryPhoto
    /// Lange Seite in Pixeln, genug für Hochformat auf scharfen Bildschirmen.
    var size = 800
    var fills = true
    @State private var image: CGImage?
    @State private var isMissing = false
    var body: some View {
        ZStack {
            Rectangle().fill(Tone.canvas)
            if let image { Image(decorative: image, scale: 1).resizable().interpolation(.high).aspectRatio(contentMode: fills ? .fill : .fit) }
            else if isMissing { Image(systemName: photo.kind == .video ? "video" : "photo").font(.system(size: 22, weight: .light)).foregroundStyle(Tone.inkSoft) }
        }
        .task(id: photo.id) {
            for await next in model.cloud.library.previews(photo.id, size: size) { image = next }
            isMissing = image == nil
        }
        .onDisappear { image = nil } // Was nicht zu sehen ist, soll keinen Arbeitsspeicher belegen.
    }
}

private struct PhotoTile<Tags: View>: View {
    let photo: LibraryPhoto
    let isOn: Bool
    let isKept: Bool
    let caption: String
    let toggle: () -> Void
    @ViewBuilder var tags: Tags
    @State private var isHovered = false
    @State private var isOpen = false
    var body: some View {
        VStack(alignment: .leading, spacing: 7) {
            Button { if !isKept { toggle() } } label: {
                Color.clear.aspectRatio(4 / 3, contentMode: .fit).overlay { LibraryImage(photo: photo) }.clipShape(.rect(cornerRadius: 10))
                    .overlay(alignment: .bottomTrailing) {
                        if photo.kind == .video { Text(photo.length).font(.system(size: 11, weight: .semibold)).monospacedDigit().foregroundStyle(.white).padding(.horizontal, 7).padding(.vertical, 3).background(.black.opacity(0.62), in: .capsule).padding(8) }
                        else if photo.kind == .live { mark("livephoto") }
                    }
                    .overlay(alignment: .bottomLeading) { if photo.isFavorite { mark("heart.fill") } }
                    .overlay(alignment: .topLeading) {
                        if !isKept {
                            Image(systemName: isOn ? "checkmark.circle.fill" : "circle").font(.system(size: 20, weight: .medium)).symbolRenderingMode(.palette)
                                .foregroundStyle(.white, isOn ? AnyShapeStyle(Tone.alert) : AnyShapeStyle(.white)).shadow(color: .black.opacity(0.5), radius: 3).padding(8)
                        }
                    }
                    .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(isOn ? Tone.alert : isKept ? Tone.accent : Tone.line, lineWidth: isOn || isKept ? 2.5 : 1))
                    .opacity(isOn ? 0.55 : 1).scaleEffect(isOn && !Motion.isReduced ? 0.97 : 1).animation(Motion.quick, value: isOn)
                    .contentShape(.rect)
            }
            .buttonStyle(.plain).help(photo.details).accessibilityLabel(photo.details)
            .accessibilityValue(isKept ? L("stays", "bleibt") : "").accessibilityAddTraits(isOn ? .isSelected : [])
            .overlay(alignment: .topTrailing) {
                Button { isOpen = true } label: { Image(systemName: "eye").font(.system(size: 12, weight: .semibold)).foregroundStyle(.white).frame(width: 26, height: 26).background(.black.opacity(0.55), in: .circle) }
                    .buttonStyle(.plain).padding(7).opacity(isHovered || isOpen ? 1 : 0).help(L("View larger", "Groß ansehen")).accessibilityLabel(L("View larger", "Groß ansehen"))
                    .popover(isPresented: $isOpen, arrowEdge: .bottom) { PhotoPeek(photo: photo) }
            }
            HStack(spacing: 6) {
                Text(caption).lineLimit(1)
                Spacer(minLength: 0)
                tags
                if let bytes = photo.bytes { Text(bytes.asSize).foregroundStyle(Tone.ink).fixedSize() }
            }
            .font(.system(size: 11)).monospacedDigit().foregroundStyle(Tone.inkSoft).frame(height: 18)
        }
        .onHover { isHovered = $0 }.animation(Motion.quick, value: isHovered)
    }
    private func mark(_ symbol: String) -> some View {
        Image(systemName: symbol).font(.system(size: 12, weight: .semibold)).foregroundStyle(.white).shadow(color: .black.opacity(0.7), radius: 3).padding(9)
    }
}

/// Größer ansehen.
private struct PhotoPeek: View {
    @Environment(AppModel.self) private var model
    let photo: LibraryPhoto
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            LibraryImage(photo: photo, size: 1_600, fills: false).frame(width: 520, height: 390).clipShape(.rect(cornerRadius: 10))
            Text(photo.details).font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
        }
        .padding(14)
    }
}

private struct PhotoBar<Extra: View>: View {
    let photos: [LibraryPhoto]
    let hidden: Int
    let action: () -> Void
    @ViewBuilder var extra: Extra
    var body: some View {
        let unknown = photos.count { $0.bytes == nil }
        let notes = [hidden > 0 ? L("\(hidden) not shown", "\(hidden) ausgeblendet") : nil, unknown > 0 && unknown < photos.count ? L("\(unknown) without a size", "\(unknown) ohne Größe") : nil].compactMap { $0 }
        return ActionBar(count: photos.count, bytes: CloudModel.bytes(photos), note: notes.isEmpty ? nil : notes.joined(separator: " · "),
                  button: L("Delete everywhere…", "Überall löschen …"), action: action) { extra }
    }
}

// MARK: Löschen

/// Letzter Blick vor dem Löschen. Danach fragt macOS selbst noch einmal.
struct CloudSheet: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        Group {
            switch model.cloud.stage {
            case .none: Color.clear.frame(height: 200)
            case .review(let photos): review(photos)
            case .working(let count):
                VStack(spacing: 14) {
                    Stage(mood: .searching).padding(.bottom, 14)
                    Text(L("Waiting for macOS", "Warten auf macOS")).font(.display(16)).foregroundStyle(Tone.ink)
                    Text(L("Confirm deleting \(count.counted(L("item", "Objekt"), L("items", "Objekte"))) there.", "Bestätige dort das Löschen: \(count.counted(L("item", "Objekt"), L("items", "Objekte"))).")).font(.system(size: 13)).foregroundStyle(Tone.inkSoft)
                }
                .frame(maxWidth: .infinity).frame(height: 380).interactiveDismissDisabled()
            case .done(let gone, let bytes, let stayed):
                result(mood: gone > 0 ? .content : .awake, title: gone == 0 ? L("Nothing deleted", "Nichts gelöscht") : [L("\(gone.counted(L("item", "Objekt"), L("items", "Objekte"))) deleted", "\(gone.counted(L("item", "Objekt"), L("items", "Objekte"))) gelöscht"), bytes?.asSize].compactMap { $0 }.joined(separator: " · "),
                       text: stayed > 0 ? L("\(stayed.counted(L("item", "Objekt"), L("items", "Objekte"))) stayed. Photos doesn’t allow deleting them.", "Geblieben: \(stayed.counted(L("item", "Objekt"), L("items", "Objekte"))). Fotos erlaubt das Löschen dort nicht.") : L("You can get them back in Photos under “Recently Deleted”.", "Zurückholen kannst du sie in Fotos unter „Zuletzt gelöscht“."))
            case .failed(let reason): result(mood: .awake, title: L("That didn’t work", "Das hat nicht geklappt"), text: reason)
            }
        }
        .padding(24).frame(width: 600).background(Backdrop()).tint(Tone.accent)
    }

    private func review(_ photos: [LibraryPhoto]) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(L("Delete \(photos.count.counted(L("item", "Objekt"), L("items", "Objekte"))) everywhere?", "\(photos.count.counted(L("item", "Objekt"), L("items", "Objekte"))) überall löschen?")).font(.display(18)).foregroundStyle(Tone.ink)
            Text(summary(photos)).font(.system(size: 13)).foregroundStyle(Tone.inkSoft).padding(.top, 5).padding(.bottom, 14)
            ScrollView {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 12), count: 4), spacing: 12) {
                    ForEach(photos) { photo in
                        VStack(alignment: .leading, spacing: 5) {
                            Color.clear.aspectRatio(4 / 3, contentMode: .fit).overlay { LibraryImage(photo: photo, size: 480) }.clipShape(.rect(cornerRadius: 8))
                                .overlay(alignment: .bottomLeading) { if photo.isFavorite { Image(systemName: "heart.fill").font(.system(size: 11)).foregroundStyle(.white).shadow(color: .black.opacity(0.7), radius: 3).padding(7) } }
                                .overlay(alignment: .bottomTrailing) { if photo.kind == .video { Text(photo.length).font(.system(size: 10, weight: .semibold)).monospacedDigit().foregroundStyle(.white).padding(.horizontal, 6).padding(.vertical, 2).background(.black.opacity(0.62), in: .capsule).padding(6) } }
                            Text(photo.bytes?.asSize ?? photo.dimensions).font(.system(size: 11)).monospacedDigit().foregroundStyle(Tone.inkSoft)
                        }
                        .help(photo.details).accessibilityElement(children: .ignore).accessibilityLabel(photo.details)
                    }
                }
                .padding(14)
            }
            .frame(height: photos.count > 8 ? 270 : photos.count > 4 ? 248 : 138).card()
            VStack(alignment: .leading, spacing: 9) {
                fact("icloud.slash", L("Gone from iCloud and all your devices, shared library included", "Weg aus iCloud und von allen Geräten, auch aus geteilter Mediathek"), Tone.alert)
                fact("clock.arrow.circlepath", L("30 days in “Recently Deleted” in Photos", "30 Tage in Fotos unter „Zuletzt gelöscht“"), Tone.accent)
                fact("exclamationmark.triangle", L("If iCloud is over its limit, they’re gone right away", "Ist iCloud übervoll, sind sie sofort endgültig weg"), Tone.caution)
                fact("hand.raised", L("macOS asks you once more", "macOS fragt noch einmal nach"), Tone.accent)
            }
            .padding(.top, 18)
            HStack {
                Spacer()
                Button(L("Cancel", "Abbrechen")) { model.cloud.close() }.buttonStyle(SideButtonStyle()).keyboardShortcut(.cancelAction)
                Button(L("Delete everywhere", "Überall löschen")) { model.cloud.confirm() }.buttonStyle(MainButtonStyle(isRemoval: true))
            }
            .padding(.top, 22)
        }
    }

    /// Etwa „3 Fotos, 2 Videos · 1,2 GB“.
    private func summary(_ photos: [LibraryPhoto]) -> String {
        let videos = photos.count { $0.kind == .video }, stills = photos.count - videos, favorites = photos.count(where: \.isFavorite)
        let parts = [stills > 0 ? stills.counted(L("photo", "Foto"), L("photos", "Fotos")) : nil, videos > 0 ? videos.counted("Video", "Videos") : nil,
                     favorites > 0 ? L("including \(favorites.counted(L("favorite", "Favorit"), L("favorites", "Favoriten")))", "davon \(favorites.counted(L("favorite", "Favorit"), L("favorites", "Favoriten")))") : nil].compactMap { $0 }.joined(separator: ", ")
        return [parts, CloudModel.bytes(photos)?.asSize].compactMap { $0 }.joined(separator: " · ")
    }
    private func fact(_ symbol: String, _ text: String, _ tint: Color) -> some View {
        HStack(spacing: 10) { Image(systemName: symbol).foregroundStyle(tint).frame(width: 20); Text(text).foregroundStyle(Tone.ink) }.font(.system(size: 13))
    }
    private func result(mood: Mood, title: String, text: String) -> some View {
        VStack(spacing: 14) {
            Spacer(minLength: 0)
            Stage(mood: mood)
            Text(title).font(.display(18)).foregroundStyle(Tone.ink)
            Text(text).font(.system(size: 13)).foregroundStyle(Tone.inkSoft).multilineTextAlignment(.center).frame(maxWidth: 400)
            Spacer(minLength: 0)
            HStack { Spacer(); Button(L("Done", "Fertig")) { model.cloud.close() }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction) }
        }
        .frame(height: 380)
    }
}
