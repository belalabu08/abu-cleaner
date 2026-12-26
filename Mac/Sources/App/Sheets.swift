import QuickLook
import SwiftUI

struct RemovalSheet: View {
    @Environment(AppModel.self) private var model
    @State private var preview: URL?
    @State private var understood = false
    var body: some View {
        Group {
            switch model.flow {
            case .none: Color.clear
            case .review(let plan): review(plan)
            case .working(let meter, let total, let title): working(meter, total, title)
            case .finished(let report): finished(report)
            case .trash(let items): emptying(items)
            case .emptied(let report): emptied(report)
            }
        }
        .frame(width: 600, height: 560)
        .background(Backdrop())
        .quickLookPreview($preview)
        .tint(Tone.accent)
    }

    private func review(_ plan: RemovalPlan) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            VStack(alignment: .leading, spacing: 6) {
                Text(plan.title).font(.display(18)).foregroundStyle(Tone.ink)
                Text("\(plan.items.count.counted("Objekt", "Objekte")) · \(plan.bytes.asSize). Frei wird der Platz erst beim Leeren des Papierkorbs.")
                    .font(.system(size: 13)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
            }
            .padding(.horizontal, 24).padding(.top, 24).padding(.bottom, 14)
            assessment(plan.items.map(\.risk)).padding(.horizontal, 24).padding(.bottom, 14)
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    ForEach(plan.items) { item in
                        if item != plan.items.first { RowDivider() }
                        HStack(alignment: .firstTextBaseline, spacing: 12) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(item.title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                                Text(item.url.shortPath(home: model.places.home)).font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
                                    .textSelection(.enabled)
                                if let note = item.note {
                                    Text(note).font(.system(size: 11)).foregroundStyle(item.twin == nil && item.companion == nil ? Tone.alert : Tone.accent)
                                }
                            }
                            .fixedSize(horizontal: false, vertical: true)
                            Spacer(minLength: 8)
                            RiskBadge(risk: item.risk, compact: true)
                            Text(item.bytes.asSize).font(.system(size: 12)).monospacedDigit().foregroundStyle(Tone.ink)
                            if let about = item.about { AboutButton(title: item.title, url: item.url) { about } }
                            Button { preview = item.url } label: { Image(systemName: "eye") }.buttonStyle(.borderless).foregroundStyle(Tone.inkSoft)
                                .help("Vorschau").accessibilityLabel("Vorschau von \(item.title)")
                        }
                        .padding(.horizontal, 16).padding(.vertical, 8)
                    }
                }
            }
            .card().padding(.horizontal, 24)
            if let hint = plan.hint {
                Notice(symbol: "exclamationmark.circle", tint: Tone.alert, text: hint).padding(.horizontal, 24).padding(.top, 12)
            }
            HStack {
                Spacer()
                Button("Abbrechen") { model.closeFlow() }.buttonStyle(SideButtonStyle()).keyboardShortcut(.cancelAction)
                // Bewusst ohne Eingabetaste: Entfernen soll nie aus Versehen passieren.
                Button("In den Papierkorb") { model.confirmRemoval() }.buttonStyle(MainButtonStyle(isRemoval: true))
            }
            .padding(24)
        }
    }

    /// Wie viele Objekte welches Risiko tragen, jeweils mit Erklärung.
    private func assessment(_ risks: [Risk]) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            ForEach(Risk.allCases.filter { risks.contains($0) }, id: \.self) { risk in
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    RiskBadge(risk: risk)
                    Text("\(risks.count { $0 == risk })×").font(.system(size: 12)).monospacedDigit().foregroundStyle(Tone.ink)
                    Text(risk.explanation).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                }
            }
        }
    }

    private func emptying(_ items: [TrashItem]) -> some View {
        let known = Dictionary(model.historyEntries.filter(\.canRestore).map { ($0.trashPath, $0) }, uniquingKeysWith: { a, _ in a })
        return VStack(alignment: .leading, spacing: 0) {
            VStack(alignment: .leading, spacing: 6) {
                Text("Papierkorb endgültig leeren?").font(.display(18)).foregroundStyle(Tone.ink)
                Text("\(items.count.counted("Objekt", "Objekte")) · \(items.reduce(0) { $0 + $1.bytes }.asSize). Das lässt sich nicht rückgängig machen.")
                    .font(.system(size: 13)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
            }
            .padding(24)
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    ForEach(items) { item in
                        if item != items.first { RowDivider() }
                        HStack(spacing: 12) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(item.url.lastPathComponent).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink).lineLimit(1).truncationMode(.middle)
                                if let entry = known[item.url.path] {
                                    Text("Früher in \(URL(filePath: entry.originalPath).deletingLastPathComponent().shortPath(home: model.places.home))")
                                        .font(.system(size: 11)).foregroundStyle(Tone.inkSoft).lineLimit(1).truncationMode(.middle)
                                }
                            }
                            Spacer(minLength: 8)
                            Text(item.bytes.asSize).font(.system(size: 12)).monospacedDigit().foregroundStyle(Tone.ink)
                            AboutButton(title: item.url.lastPathComponent, url: item.url) { model.aboutTrash(item) }
                            Button { preview = item.url } label: { Image(systemName: "eye") }.buttonStyle(.borderless).foregroundStyle(Tone.inkSoft)
                                .help("Vorschau").accessibilityLabel("Vorschau von \(item.url.lastPathComponent)")
                        }
                        .padding(.horizontal, 16).padding(.vertical, 8)
                    }
                }
            }
            .card().padding(.horizontal, 24)
            Toggle("Ich brauche nichts davon mehr", isOn: $understood)
                .toggleStyle(.checkbox).font(.system(size: 13)).padding(.horizontal, 24).padding(.top, 14)
            HStack {
                Button("Im Finder ansehen") { model.openTrash() }.buttonStyle(SideButtonStyle())
                Spacer()
                Button("Abbrechen") { model.closeFlow() }.buttonStyle(SideButtonStyle()).keyboardShortcut(.cancelAction)
                Button("Endgültig löschen") { model.confirmEmptying() }.buttonStyle(MainButtonStyle(isRemoval: true)).disabled(!understood)
            }
            .padding(24)
        }
        .onAppear { understood = false }
    }

    private func emptied(_ report: TrashReport) -> some View {
        VStack(spacing: 14) {
            Spacer()
            Stage(mood: report.failed == 0 ? .content : .awake)
            Text(report.deleted.isEmpty ? "Nichts gelöscht" : "\(report.bytes.asSize) gelöscht")
                .font(.display(18)).foregroundStyle(Tone.ink)
            Text(report.failed == 0 ? "Der Platz ist frei."
                 : "\(report.failed.counted("Objekt blieb", "Objekte blieben")) liegen. Leere den Rest im Finder.")
                .font(.system(size: 13)).foregroundStyle(Tone.inkSoft).multilineTextAlignment(.center).frame(maxWidth: 400)
            Spacer()
            HStack { Spacer(); Button("Fertig") { model.closeFlow() }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction) }
        }
        .padding(24)
    }

    private func working(_ meter: ScanMeter, _ total: Int, _ title: String) -> some View {
        TimelineView(.periodic(from: .now, by: 0.1)) { _ in
            VStack(spacing: 14) {
                Stage(mood: .searching).padding(.bottom, 14)
                ProgressView(value: Double(min(meter.snapshot.files, total)), total: Double(max(1, total))).frame(width: 260)
                Text(title).font(.display(14)).foregroundStyle(Tone.ink)
                Text("\(min(meter.snapshot.files, total)) von \(total)").font(.system(size: 13)).monospacedDigit().foregroundStyle(Tone.inkSoft)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .interactiveDismissDisabled()
    }

    private func finished(_ report: RemovalReport) -> some View {
        let success = !report.removed.isEmpty
        return VStack(spacing: 14) {
            Spacer(minLength: 0)
            Stage(mood: success ? .content : .awake)
            Text(success ? "\(report.bytes.asSize) im Papierkorb" : "Nichts entfernt")
                .font(.display(18)).foregroundStyle(Tone.ink)
            if success {
                Text("Frei wird der Platz erst beim Leeren.")
                    .font(.system(size: 13)).foregroundStyle(Tone.inkSoft).multilineTextAlignment(.center).frame(maxWidth: 400)
            }
            if report.historyProblem {
                Notice(symbol: "exclamationmark.triangle", tint: Tone.alert, text: "Verlauf nicht gespeichert. Zurückholen geht nur im Papierkorb.")
            }
            if !report.failed.isEmpty { failures(report) }
            Spacer(minLength: 0)
            HStack {
                if success { Button("Rückgängig") { model.closeFlow(); model.restore(report.removed) }.buttonStyle(SideButtonStyle()) }
                if success { Button("Papierkorb öffnen") { model.openTrash() }.buttonStyle(SideButtonStyle()) }
                Spacer()
                Button("Fertig") { model.closeFlow() }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
    }

    private func failures(_ report: RemovalReport) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("\(report.failed.count.counted("Objekt blieb", "Objekte blieben")) liegen").font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
            ScrollView {
                VStack(alignment: .leading, spacing: 8) {
                    ForEach(report.failed) { failure in
                        VStack(alignment: .leading, spacing: 1) {
                            Text(failure.item.title).font(.system(size: 12, weight: .medium)).foregroundStyle(Tone.ink)
                            Text(failure.message).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .frame(maxHeight: 130)
            if report.failed.contains(where: \.needsPermission) {
                HStack {
                    Button("Mit Finder versuchen") { model.retryWithFinder(report) }.buttonStyle(SideButtonStyle())
                        .help("macOS fragt dann selbst nach der nötigen Freigabe")
                    Button("Berechtigungen") { model.closeFlow(); model.openSettings("x-apple.systempreferences:com.apple.preference.security?Privacy_AppBundles") }.buttonStyle(SideButtonStyle())
                }
            }
        }
        .padding(14).card()
    }
}

struct SettingsSheet: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            ScrollView {
                VStack(alignment: .leading, spacing: 18) {
                    Text("Einstellungen").font(.display(18)).foregroundStyle(Tone.ink)
                    LookPicker()
                    PreferenceToggles()
                    Text("Zugriff").font(.system(size: 15, weight: .semibold)).foregroundStyle(Tone.ink).padding(.top, 4)
                    AccessGuide()
                    Text("Deine Daten bleiben auf dem Mac. Nur der Netzwerktest nutzt das Internet.")
                        .font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                }
                .padding(24)
            }
            .softEdges()
            HStack {
                Button("Einführung") { model.showsSettings = false; model.settings.introStep = 0; model.settings.introDone = false }.buttonStyle(SideButtonStyle())
                Spacer()
                Button("Fertig") { model.showsSettings = false }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction)
            }
            .padding(24)
        }
        .frame(width: 640, height: model.hasFullAccess ? 600 : 660).background(Backdrop()).tint(Tone.accent)
    }
}

/// Erscheint, wenn Dateien oder Ordner von außen kommen: Drag and Drop, Finder oder Dock.
struct InspectSheet: View {
    @Environment(AppModel.self) private var model
    let urls: [URL]
    /// Schließt das Blatt und führt danach den gewählten Schritt aus.
    let proceed: (@escaping () -> Void) -> Void
    @State private var sizes: [URL: Int64] = [:]
    @State private var preview: URL?

    private var folder: URL? {
        guard urls.count == 1, let url = urls.first, FileStamp(url: url)?.isDirectory == true, !SafetyPolicy.isPackage(url) else { return nil }
        return url
    }
    private var app: URL? { urls.count == 1 && urls[0].pathExtension == "app" ? urls[0] : nil }
    private var files: [URL] { urls.filter { FileStamp(url: $0)?.isDirectory == false } }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack(spacing: 14) {
                CoreMark(mood: .searching, size: 54)
                VStack(alignment: .leading, spacing: 3) {
                    Text(urls.count == 1 ? urls[0].lastPathComponent : urls.count.counted("Objekt", "Objekte"))
                        .font(.display(18)).foregroundStyle(Tone.ink).lineLimit(1).truncationMode(.middle)
                    Text(sizes.count < urls.count ? "Wird gemessen …" : "Belegt \(sizes.values.reduce(0, +).asSize)")
                        .font(.system(size: 13)).foregroundStyle(Tone.inkSoft)
                }
            }
            ScrollView {
                VStack(spacing: 0) {
                    ForEach(urls, id: \.self) { url in
                        if url != urls.first { RowDivider() }
                        HStack(spacing: 12) {
                            Image(nsImage: FileIcon.of(url.path)).resizable().frame(width: 28, height: 28).accessibilityHidden(true)
                            VStack(alignment: .leading, spacing: 2) {
                                Text(url.lastPathComponent).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink).lineLimit(1).truncationMode(.middle)
                                Text(url.deletingLastPathComponent().shortPath(home: model.places.home)).font(.system(size: 11)).foregroundStyle(Tone.inkSoft).lineLimit(1).truncationMode(.middle)
                            }
                            Spacer()
                            Text(sizes[url]?.asSize ?? "…").font(.system(size: 13)).monospacedDigit().foregroundStyle(Tone.ink)
                            Button { preview = url } label: { Image(systemName: "eye") }.help("Vorschau").accessibilityLabel("Vorschau von \(url.lastPathComponent)")
                            Button { model.reveal(url) } label: { Image(systemName: "folder") }.help("Im Finder zeigen").accessibilityLabel("\(url.lastPathComponent) im Finder zeigen")
                        }
                        .buttonStyle(.borderless).foregroundStyle(Tone.inkSoft).padding(.horizontal, 16).padding(.vertical, 9)
                    }
                }
            }
            .frame(maxHeight: 190).fixedSize(horizontal: false, vertical: true).card()
            VStack(spacing: 0) {
                if let app {
                    action("square.grid.2x2", "Programm entfernen …") { model.openApp(at: app) }
                } else if let folder {
                    action("internaldrive", "Was braucht Platz?") {
                        guard model.isSearchable(folder) else { return }
                        model.storageTab = .folders; model.screen = .storage; model.scanStorage(folder)
                    }
                    RowDivider()
                    action("square.on.square", "Gleiche Dateien") {
                        guard model.isSearchable(folder) else { return }
                        model.duplicateFolder = folder; model.duplicateTab = .exact; model.screen = .duplicates; model.scanDuplicates()
                    }
                    RowDivider()
                    action("photo.on.rectangle", "Ähnliche Fotos") {
                        guard model.isSearchable(folder) else { return }
                        model.duplicateFolder = folder; model.duplicateTab = .photos; model.screen = .duplicates; model.scanPhotos()
                    }
                } else if !files.isEmpty {
                    action("trash", files.count == 1 ? "Datei entfernen …" : "\(files.count) Dateien entfernen …") {
                        let found = files.compactMap { url -> FoundFile? in
                            var info = stat()
                            return lstat(url.path, &info) == 0 ? FoundFile(url: url, info: info) : nil
                        }
                        model.review(RemovalPlan(title: "Diese Dateien entfernen?", items: found.map { RemovalItem(file: $0) }, hint: cloudHint(found)))
                    }
                } else {
                    Text("Bitte nur einen Ordner auf einmal.").font(.system(size: 13)).foregroundStyle(Tone.inkSoft).padding(16)
                }
            }
            .card()
            HStack { Spacer(); Button("Schließen") { proceed {} }.buttonStyle(SideButtonStyle()).keyboardShortcut(.cancelAction) }
        }
        .padding(24).frame(width: 560).background(Backdrop()).tint(Tone.accent)
        .quickLookPreview($preview)
        .task {
            for url in urls {
                guard let size = try? await inBackground({ Walker.measure(url).bytes }) else { return }
                sizes[url] = size
            }
        }
    }

    private func action(_ symbol: String, _ title: String, _ run: @escaping () -> Void) -> some View {
        Button { proceed(run) } label: {
            HStack(spacing: 14) {
                Image(systemName: symbol).font(.system(size: 16)).foregroundStyle(Tone.accent).frame(width: 24)
                Text(title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                Spacer()
                Image(systemName: "chevron.right").font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
            }
            .padding(.horizontal, 16).padding(.vertical, 11).contentShape(.rect)
        }
        .buttonStyle(.plain)
    }
}
