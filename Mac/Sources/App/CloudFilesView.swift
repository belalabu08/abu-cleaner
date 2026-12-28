import SwiftUI

/// Ort und Reihenfolge der Dateien in iCloud Drive.
struct FileMenus: View {
    let files: CloudFilesModel
    var body: some View {
        let active = files.active, all = files.files
        let place = Binding(get: { active.place }, set: { files.arrangement = active; files.arrangement.place = $0 })
        let order = Binding(get: { active.order }, set: { files.arrangement = active; files.arrangement.order = $0 })
        HStack(spacing: 8) {
            ChoiceMenu(title: L("Location", "Ort"), current: active.place.shortTitle) {
                Picker(L("Location", "Ort"), selection: place) { ForEach(CloudFileArrangement.places(in: all.filter { active.kind == nil || $0.kind == active.kind }), id: \.self) { Text($0.title) } }
            }
            ChoiceMenu(title: L("Sort by", "Reihenfolge"), current: active.order.title) {
                Picker(L("Sort by", "Reihenfolge"), selection: order) { ForEach(CloudFileArrangement.Order.allCases, id: \.self) { Text($0.title) } }
            }
        }
    }
}

@MainActor private func number(_ count: Int) -> String { count.formatted(.number.locale(Language.current.locale)) }

struct CloudFileList: View {
    @Environment(AppModel.self) private var model
    @Bindable var files: CloudFilesModel
    var body: some View {
        ScanContent(scan: files.scan, progress: L("Listing iCloud Drive", "iCloud Drive erfassen"), restart: files.load) {
            Message(title: L("What’s big in iCloud Drive?", "Was ist groß in iCloud Drive?"), text: L("macOS may ask once for access. Nothing is downloaded.", "macOS fragt vielleicht einmal nach Zugriff. Es wird nichts geladen.")) {
                Button(L("Scan", "Suchen")) { files.load() }.buttonStyle(MainButtonStyle())
            }
        } done: { listing in
            switch listing.access {
            case .off:
                Message(symbol: "icloud.slash", title: L("iCloud Drive is off", "iCloud Drive ist aus"), text: L("You can turn it on in System Settings under your name.", "Einschalten kannst du es in den Systemeinstellungen unter deinem Namen.")) { again }
            case .denied:
                Message(symbol: "lock", title: L("iCloud Drive is locked", "iCloud Drive ist gesperrt"), text: L("Allow access for Abu Cleaner under “Files & Folders” in System Settings.", "Erlaube Abu Cleaner den Zugriff in den Systemeinstellungen unter „Dateien und Ordner“.")) {
                    again
                    Button(L("Open Settings", "Einstellungen öffnen")) { model.openSettings("x-apple.systempreferences:com.apple.preference.security?Privacy_FilesAndFolders") }.buttonStyle(MainButtonStyle())
                }
            case .ok:
                if listing.files.isEmpty {
                    Message(mood: .content, title: L("Nothing of \(CloudDrive.minimumBytes.asSize) or more", "Nichts ab \(CloudDrive.minimumBytes.asSize)"), text: gaps(listing)) { again }
                } else { list(listing) }
            }
        }
    }

    private var again: some View { Button(L("Try again", "Erneut versuchen")) { files.load() }.buttonStyle(SideButtonStyle()) }

    @ViewBuilder private func list(_ listing: CloudListing) -> some View {
        let shown = files.shown, chosen = files.chosen, hidden = files.selection.subtracting(shown.map(\.url)).count, ready = chosen.filter(\.canOffload)
        ScrollView {
            VStack(alignment: .leading, spacing: 0) {
                let active = files.active, kinds = CloudFileArrangement.kinds(in: listing.files).map { FilterChips<FileKind?>.Option(value: $0.kind, title: $0.kind.shortTitle, count: $0.count) }
                FilterChips(options: [.init(value: nil, title: L("Everything", "Alles"), count: listing.files.count)] + kinds, selected: active.kind) { files.arrangement = active; files.arrangement.kind = $0 }
                    .padding(.horizontal, 16).padding(.top, 16)
                HStack(spacing: 6) {
                    Text(shown.count == listing.files.count ? shown.count.counted(L("file", "Datei"), L("files", "Dateien")) : L("\(number(shown.count)) of \(listing.files.count.counted(L("file", "Datei"), L("files", "Dateien")))", "\(number(shown.count)) von \(listing.files.count.counted(L("file", "Datei"), L("files", "Dateien")))"))
                        .fontWeight(.semibold).foregroundStyle(Tone.ink)
                    Text("· \(shown.reduce(0) { $0 + $1.bytes }.asSize)")
                    if let gaps = gaps(listing) { Text("· \(gaps)").lineLimit(1).truncationMode(.tail).help(gaps) }
                }
                .font(.system(size: 13)).monospacedDigit().foregroundStyle(Tone.inkSoft).padding(.horizontal, 16).padding(.top, 12).padding(.bottom, 8)
                LazyVStack(spacing: 0) {
                    ForEach(shown) { file in
                        if file != shown.first { RowDivider() }
                        SelectRow(url: file.url, title: file.url.lastPathComponent, detail: "\(file.url.deletingLastPathComponent().shortPath(home: model.places.home)) · \(file.modified.asDay)", bytes: file.bytes,
                                  isOn: .member(file.url, of: $files.selection), canPreview: file.isLocal) {
                            if file.isShared { Tag(text: L("Shared", "Geteilt"), tint: Tone.caution) }
                            if file.isLocal && !file.isUploaded { Tag(text: L("Uploading", "Lädt noch hoch"), tint: Tone.caution) }
                            Image(systemName: file.isLocal ? "laptopcomputer" : "icloud").font(.system(size: 13)).foregroundStyle(file.isLocal ? Tone.accent : Tone.inkSoft).frame(width: 20)
                                .help(file.isLocal ? CloudFileArrangement.Place.mac.title : CloudFileArrangement.Place.cloudOnly.title)
                                .accessibilityLabel(file.isLocal ? CloudFileArrangement.Place.mac.title : CloudFileArrangement.Place.cloudOnly.title)
                        }
                    }
                }
            }
            .card().padding(.horizontal, 32).padding(.bottom, 24)
        }
        .id(files.active) // Nach dem Umsortieren wieder oben anfangen.
        .softEdges()
        ActionBar(count: chosen.count, bytes: chosen.reduce(0) { $0 + $1.bytes }, note: hidden > 0 ? L("\(hidden) not shown", "\(hidden) ausgeblendet") : nil,
                  button: L("Delete everywhere…", "Überall löschen …"), action: { model.review(plan(chosen)) }) {
            if chosen.isEmpty { Button(L("Select all", "Alle auswählen")) { files.selection.formUnion(shown.map(\.url)) }.buttonStyle(SideButtonStyle()).disabled(shown.isEmpty) }
            else {
                Button(L("None", "Keine")) { files.selection = [] }.buttonStyle(SideButtonStyle())
                Button(L("Off this Mac…", "Nur vom Mac …")) { files.reviewOffload(chosen) }.buttonStyle(SideButtonStyle()).disabled(ready.isEmpty)
                    .help(ready.isEmpty ? L("None of it is on this Mac", "Nichts davon liegt auf diesem Mac") : L("Stays in iCloud and downloads again when you open it", "Bleibt in iCloud und lädt beim Öffnen wieder"))
            }
        }
    }

    /// Was die Liste nicht zeigt.
    private func gaps(_ listing: CloudListing) -> String? {
        let parts = [listing.small > 0 ? L("\(number(listing.small)) under \(CloudDrive.minimumBytes.asSize)", "\(number(listing.small)) unter \(CloudDrive.minimumBytes.asSize)") : nil,
                     listing.foreign > 0 ? L("\(number(listing.foreign)) from others", "\(number(listing.foreign)) von anderen") : nil,
                     listing.skippedFolders > 0 ? L("\(listing.skippedFolders.counted(L("folder", "Ordner"), L("folders", "Ordner"))) not checked", "\(listing.skippedFolders.counted(L("folder", "Ordner"), L("folders", "Ordner"))) nicht geprüft") : nil].compactMap { $0 }
        return parts.isEmpty ? nil : L("Not listed: ", "Nicht dabei: ") + parts.joined(separator: ", ")
    }

    private func plan(_ chosen: [CloudFile]) -> RemovalPlan {
        let isShared = chosen.contains(where: \.isShared)
        return RemovalPlan(title: P("Delete from iCloud everywhere?", "Überall aus iCloud löschen?"), items: chosen.map(RemovalItem.init(cloud:)),
                           hint: P("Gone from iCloud and all your devices. In the Trash for 30 days, then gone for good.", "Weg aus iCloud und von allen Geräten. 30 Tage im Papierkorb, danach endgültig weg.")
                               + (isShared ? P(" Shared files may also disappear for others.", " Geteiltes kann auch für andere verschwinden.") : Phrase("")))
    }
}

extension RemovalItem {
    init(cloud file: CloudFile) {
        self.init(url: file.url, title: Phrase(file.url.lastPathComponent), bytes: file.bytes, scope: .cloudFile, stamp: file.stamp,
                  note: file.isShared ? P("Shared: may also disappear for others.", "Geteilt: kann auch für andere verschwinden.") : nil,
                  risk: .high, about: .file(file.url, isInCloud: true), onDisk: file.isLocal ? file.localBytes : 0)
    }
}

/// Nimmt Dateien nur von diesem Mac. In iCloud ändert sich nichts.
struct OffloadSheet: View {
    @Environment(AppModel.self) private var model
    let files: CloudFilesModel
    var body: some View {
        Group {
            switch files.stage {
            case .none: Color.clear.frame(height: 200)
            case .review(let chosen): review(chosen)
            case .working(let meter, let total): working(meter, total)
            case .done(let report): done(report)
            }
        }
        .padding(24).frame(width: 560).background(Backdrop()).tint(Tone.accent)
    }

    private func review(_ chosen: [CloudFile]) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(L("Remove from this Mac only?", "Nur vom Mac entfernen?")).font(.display(18)).foregroundStyle(Tone.ink)
            Text("\(chosen.count.counted(L("file", "Datei"), L("files", "Dateien"))) · \(chosen.reduce(0) { $0 + $1.localBytes }.asSize)").font(.system(size: 13)).foregroundStyle(Tone.inkSoft).padding(.top, 5).padding(.bottom, 14)
            ScrollView {
                LazyVStack(spacing: 0) {
                    ForEach(chosen) { file in
                        if file != chosen.first { RowDivider() }
                        HStack(spacing: 12) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(file.url.lastPathComponent).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                                Text(file.url.deletingLastPathComponent().shortPath(home: model.places.home)).font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
                            }
                            .lineLimit(1).truncationMode(.middle)
                            Spacer(minLength: 8)
                            Text(file.localBytes.asSize).font(.system(size: 12)).monospacedDigit().foregroundStyle(Tone.ink)
                        }
                        .padding(.horizontal, 16).padding(.vertical, 8)
                    }
                }
            }
            .frame(height: min(240, CGFloat(chosen.count) * 50)).card()
            Notice(symbol: "icloud", text: L("They stay in iCloud and download again when you open them.", "Sie bleiben in iCloud und laden beim Öffnen wieder.")).padding(.top, 14)
            HStack {
                Spacer()
                Button(L("Cancel", "Abbrechen")) { files.close() }.buttonStyle(SideButtonStyle()).keyboardShortcut(.cancelAction)
                Button(L("Remove from Mac", "Vom Mac entfernen")) { files.confirmOffload() }.buttonStyle(MainButtonStyle())
            }
            .padding(.top, 20)
        }
    }

    private func working(_ meter: ScanMeter, _ total: Int) -> some View {
        TimelineView(.periodic(from: .now, by: 0.1)) { _ in
            VStack(spacing: 14) {
                Stage(mood: .searching).padding(.bottom, 14)
                ProgressView(value: Double(min(meter.snapshot.files, total)), total: Double(max(1, total))).frame(width: 260)
                Text(L("Removing from this Mac", "Wird vom Mac entfernt")).font(.display(14)).foregroundStyle(Tone.ink)
            }
            .frame(maxWidth: .infinity)
        }
        .frame(height: 340).interactiveDismissDisabled()
    }

    private func done(_ report: OffloadReport) -> some View {
        VStack(spacing: 14) {
            Spacer(minLength: 0)
            Stage(mood: report.done.isEmpty ? .awake : .content)
            Text(report.done.isEmpty ? L("Nothing removed", "Nichts entfernt") : L("\(report.bytes.asSize) freed on this Mac", "\(report.bytes.asSize) auf dem Mac frei")).font(.display(18)).foregroundStyle(Tone.ink)
            if !report.done.isEmpty { Text(L("The files are still in iCloud.", "Die Dateien liegen weiter in iCloud.")).font(.system(size: 13)).foregroundStyle(Tone.inkSoft) }
            if !report.failed.isEmpty {
                ScrollView {
                    VStack(alignment: .leading, spacing: 8) {
                        ForEach(report.failed.indices, id: \.self) { index in
                            VStack(alignment: .leading, spacing: 1) {
                                Text(report.failed[index].name).font(.system(size: 12, weight: .medium)).foregroundStyle(Tone.ink)
                                Text(report.failed[index].reason).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                            }
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading).padding(14)
                }
                .frame(maxHeight: 120).card()
            }
            Spacer(minLength: 0)
            HStack { Spacer(); Button(L("Done", "Fertig")) { files.close() }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction) }
        }
        .frame(height: 380)
    }
}
