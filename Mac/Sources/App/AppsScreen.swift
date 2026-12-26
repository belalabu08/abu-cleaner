import SwiftUI

struct AppsScreen: View {
    @Environment(AppModel.self) private var model
    var body: some View {
        @Bindable var model = model
        VStack(spacing: 0) {
            ScreenHeader(title: "Programme", text: model.appsTab == .installed ? "Samt Resten entfernen" : "Was von selbst startet") {}
            SubBar { TabPicker(selection: $model.appsTab) } trailing: {
                if model.appsTab == .installed, !model.apps.isEmpty { Text(model.apps.count.counted("Programm", "Programme")) }
            }
            switch model.appsTab {
            case .installed: InstalledList()
            case .startup: StartupList()
            }
        }
    }
}

private struct InstalledList: View {
    enum Order: String, CaseIterable { case name = "Name", size = "Größe", used = "Unbenutzt" }
    @Environment(AppModel.self) private var model
    @State private var search = ""
    @State private var order = Order.name

    private var apps: [InstalledApp] {
        let list = search.isEmpty ? model.apps : model.apps.filter { $0.name.localizedCaseInsensitiveContains(search) }
        return switch order {
        case .name: list
        case .size: list.sorted { model.appSizes[$0.url] ?? 0 > model.appSizes[$1.url] ?? 0 }
        case .used: list.sorted { $0.lastUsed ?? .distantPast < $1.lastUsed ?? .distantPast }
        }
    }

    var body: some View {
        HStack(alignment: .top, spacing: 16) {
            list.frame(width: 320).arrives(1)
            Group {
                if let app = model.selectedApp { AppDetail(app: app).id(app.url) }
                else {
                    Message(title: "Programm wählen", text: "Oder ins Fenster ziehen") { EmptyView() }
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background { if model.selectedApp != nil { Glass(radius: 18) } }.clipShape(.rect(cornerRadius: model.selectedApp == nil ? 0 : 18)).arrives(2)
        }
        .padding(.horizontal, 32).padding(.bottom, 28)
        .onAppear { if model.apps.isEmpty { model.loadApps() } }
    }

    private var list: some View {
        VStack(spacing: 0) {
            HStack(spacing: 8) {
                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass").font(.system(size: 12, weight: .medium)).foregroundStyle(Tone.inkSoft).accessibilityHidden(true)
                    TextField("Suchen", text: $search).textFieldStyle(.plain).font(.system(size: 13))
                }
                .padding(.horizontal, 11).padding(.vertical, 7).background(Tone.glass, in: .capsule).overlay { Capsule().strokeBorder(Tone.rim) }
                ChoiceMenu(title: "Reihenfolge", current: order.rawValue) { Picker("Reihenfolge", selection: $order) { ForEach(Order.allCases, id: \.self) { Text($0.rawValue) } } }
            }
            .padding(12)
            Rectangle().fill(Tone.line).frame(height: 1)
            if model.isLoadingApps && model.apps.isEmpty {
                ProgressView().frame(maxWidth: .infinity, maxHeight: .infinity)
            } else if apps.isEmpty {
                Text(search.isEmpty ? "Keine Programme" : "Nichts gefunden")
                    .font(.system(size: 13)).foregroundStyle(Tone.inkSoft).frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollView {
                    LazyVStack(spacing: 2) { ForEach(apps) { row($0) } }.padding(6)
                }
                .softEdges()
            }
        }
        .card()
    }

    private func row(_ app: InstalledApp) -> some View {
        let selected = model.selectedApp == app
        return Button { model.select(app) } label: {
            HStack(spacing: 10) {
                Image(nsImage: FileIcon.of(app.url.path)).resizable().frame(width: 30, height: 30)
                VStack(alignment: .leading, spacing: 1) {
                    Text(app.name).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink).lineLimit(1)
                    Text(app.lastUsed.map { $0.asDay } ?? "Nutzung unbekannt")
                        .font(.system(size: 11)).foregroundStyle(Tone.inkSoft).lineLimit(1)
                }
                Spacer(minLength: 6)
                Text(model.appSizes[app.url]?.asSize ?? "…").font(.system(size: 12)).monospacedDigit().foregroundStyle(Tone.inkSoft)
            }
            .padding(.horizontal, 8).padding(.vertical, 6)
            .background(selected ? Tone.accent.opacity(0.14) : .clear, in: .rect(cornerRadius: 7)).animation(Motion.quick, value: selected)
            .contentShape(.rect)
        }
        .buttonStyle(.plain).accessibilityAddTraits(selected ? .isSelected : [])
    }
}

struct AppDetail: View {
    @Environment(AppModel.self) private var model
    let app: InstalledApp

    var body: some View {
        @Bindable var model = model
        let rest = model.visibleLeftovers
        let chosen = rest.filter { model.leftoverSelection.contains($0.url) }
        VStack(spacing: 0) {
            HStack(spacing: 14) {
                Image(nsImage: FileIcon.of(app.url.path)).resizable().frame(width: 52, height: 52)
                VStack(alignment: .leading, spacing: 3) {
                    Text(app.name).font(.display(17)).foregroundStyle(Tone.ink)
                    Text([app.version.isEmpty ? nil : "Version \(app.version)", model.appSizes[app.url]?.asSize]
                        .compactMap { $0 }.joined(separator: " · "))
                        .help(app.bundleID).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).lineLimit(1).truncationMode(.middle)
                }
                Spacer()
                AboutButton(title: app.name, url: app.url) { .app(app.name) }
                Button { model.reveal(app.url) } label: { Image(systemName: "folder") }
                    .buttonStyle(.borderless).help("Im Finder zeigen").accessibilityLabel("\(app.name) im Finder zeigen")
            }
            .padding(20)
            TimelineView(.periodic(from: .now, by: 1)) { _ in
                if model.isRunning(app) {
                    Notice(symbol: "play.circle", tint: Tone.alert, text: "Läuft gerade") {
                        Button("Beenden") { model.quit(app) }.buttonStyle(SideButtonStyle()).disabled(model.places.isDemo)
                    }
                    .padding(.horizontal, 20).padding(.bottom, 14)
                }
            }
            Rectangle().fill(Tone.line).frame(height: 1)
            switch model.leftovers.state {
            case .running, .idle:
                ProgressView("Dateien suchen").frame(maxWidth: .infinity, maxHeight: .infinity)
            case .failed(let reason):
                Message(symbol: "exclamationmark.triangle", title: "Suche nicht möglich", text: reason) {
                    Button("Erneut suchen") { model.select(app) }.buttonStyle(SideButtonStyle())
                }
            case .done:
                ScrollView {
                    VStack(alignment: .leading, spacing: 0) {
                        if rest.isEmpty {
                            Text("Keine weiteren Dateien")
                                .font(.system(size: 13)).foregroundStyle(Tone.inkSoft).padding(20)
                        } else {
                            group("Einstellungen und Zwischenspeicher", nil,
                                  rest.filter(\.isSafeDefault))
                            group("Genau prüfen", "Kann Eigenes enthalten",
                                  rest.filter { !$0.isSafeDefault })
                        }
                        if model.settings.simpleMode, (model.leftovers.value ?? []).count > rest.count {
                            Text("Dateien mit möglichen eigenen Inhalten bleiben.")
                                .font(.system(size: 12)).foregroundStyle(Tone.inkSoft).padding(16)
                        }
                        if !model.hasFullAccess {
                            Notice(symbol: "lock", text: "Geschützte Daten fehlen") {
                                Button("Zugriff erlauben") { model.showsSettings = true }.buttonStyle(SideButtonStyle())
                            }
                            .padding(16)
                        }
                    }
                }
                .softEdges()
                HStack {
                    Text(chosen.isEmpty ? "Nur das Programm" : "Programm + \(chosen.count.counted("Objekt", "Objekte"))")
                        .font(.system(size: 13)).foregroundStyle(Tone.inkSoft)
                    Spacer()
                    Button("Entfernen …") {
                        let main = RemovalItem(url: app.url, title: app.name, bytes: model.appSizes[app.url] ?? 0, scope: .app, stamp: app.stamp, about: .app(app.name))
                        model.review(RemovalPlan(
                            title: "„\(app.name)“ entfernen?",
                            items: [main] + chosen.map {
                                RemovalItem(url: $0.url, title: "\(app.name): \($0.area)", bytes: $0.bytes, scope: .leftover, stamp: $0.stamp,
                                            note: $0.mayHoldUserData ? "Kann eigene Inhalte enthalten." : nil, risk: $0.risk, about: $0.about(app: app.name))
                            }))
                    }
                    .buttonStyle(MainButtonStyle())
                }
                .padding(.horizontal, 20).padding(.vertical, 14)
                .overlay(alignment: .top) { Rectangle().fill(Tone.line).frame(height: 1) }
            }
        }
        .onChange(of: model.leftovers.state, initial: true) { _, state in
            // Vorausgewählt ist nur, was sicher zugeordnet ist und nichts Persönliches enthält.
            if state == .done { model.leftoverSelection = Set(model.visibleLeftovers.filter(\.isSafeDefault).map(\.url)) }
        }
    }

    @ViewBuilder
    private func group(_ title: String, _ text: String?, _ items: [Leftover]) -> some View {
        @Bindable var model = model
        if !items.isEmpty {
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
                if let text { Text(text).font(.system(size: 11)).foregroundStyle(Tone.inkSoft) }
            }
            .padding(.horizontal, 16).padding(.top, 16).padding(.bottom, 4)
            ForEach(items) { item in
                SelectRow(url: item.url, title: item.area, bytes: item.bytes,
                          isOn: .member(item.url, of: $model.leftoverSelection), about: { item.about(app: app.name) }) { RiskBadge(risk: item.risk, compact: true) }
            }
        }
    }
}

/// Autostart in einfachen Worten.
private struct StartupList: View {
    @Environment(AppModel.self) private var model
    @State private var pending: StartupItem?

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 24) {
                HStack(spacing: 14) {
                    Image(systemName: "power").font(.system(size: 16)).foregroundStyle(Tone.accent).frame(width: 24)
                    VStack(alignment: .leading, spacing: 3) {
                        Text("Öffnet sich beim Anmelden").font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
                        Text("Verwaltet macOS selbst").font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
                    }
                    Spacer()
                    Button("Öffnen") { model.openSettings("x-apple.systempreferences:com.apple.LoginItems-Settings.extension") }
                        .buttonStyle(SideButtonStyle())
                }
                .padding(16).card()
                if let items = model.startup {
                    if items.isEmpty {
                        Text("Keine Hintergrunddienste").font(.system(size: 13)).foregroundStyle(Tone.inkSoft)
                    }
                    section("Übrig geblieben", "Das Programm dazu fehlt", items.filter(\.programMissing))
                    section("Läuft im Hintergrund", "Anhalten wirkt ab der nächsten Anmeldung",
                            items.filter { !$0.programMissing && $0.scope != .system })
                    section("Für den ganzen Mac", "Nur zur Ansicht",
                            items.filter { !$0.programMissing && $0.scope == .system })
                } else { ProgressView().controlSize(.small).frame(maxWidth: .infinity) }
            }
            .padding(.horizontal, 32).padding(.bottom, 32)
        }
        .softEdges()
        .onAppear { model.loadStartup() }
        .confirmationDialog(pending.map { "Dienst von „\($0.owner)“ anhalten?" } ?? "",
                            isPresented: Binding(get: { pending != nil }, set: { if !$0 { pending = nil } }), titleVisibility: .visible, presenting: pending) { item in
            Button("Anhalten") { model.setPaused(item, true) }
            Button("Abbrechen", role: .cancel) {}
        } message: { item in
            Text("Gilt ab der nächsten Anmeldung. Funktionen von „\(item.owner)“ können fehlen. Du kannst es jederzeit wieder erlauben.")
        }
    }

    @ViewBuilder private func section(_ title: String, _ text: String, _ items: [StartupItem]) -> some View {
        if !items.isEmpty {
            VStack(alignment: .leading, spacing: 10) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(title).font(.system(size: 15, weight: .semibold)).foregroundStyle(Tone.ink)
                    Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                }
                VStack(spacing: 0) {
                    ForEach(items) { item in
                        if item != items.first { RowDivider() }
                        row(item)
                    }
                }
                .card()
            }
        }
    }

    private func row(_ item: StartupItem) -> some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 8) {
                    Text(item.owner).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink).lineLimit(1)
                    if item.isPaused { Tag(text: "Angehalten", tint: Tone.caution) }
                    if item.programMissing { Tag(text: "Programm fehlt", tint: Tone.alert) }
                }
                Text(item.programMissing ? "Läuft ins Leere" : "\(item.timing) \(item.purpose)")
                    .font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                if !model.settings.simpleMode {
                    Text(item.label).font(.system(size: 11)).foregroundStyle(Tone.inkSoft).lineLimit(1).truncationMode(.middle).help(item.program ?? item.url.path)
                }
            }
            Spacer(minLength: 12)
            if item.canRemove { AboutButton(title: item.owner, url: item.url) { .orphan(owner: item.owner, program: item.program) } }
            if item.canRemove { Button("Entfernen …") { model.reviewOrphan(item) }.buttonStyle(SideButtonStyle()) }
            else if item.isPaused { Button("Erlauben") { model.setPaused(item, false) }.buttonStyle(SideButtonStyle()) }
            else if item.canPause { Button("Anhalten") { pending = item }.buttonStyle(SideButtonStyle()) }
            Button { model.reveal(item.url) } label: { Image(systemName: "folder") }
                .buttonStyle(.borderless).foregroundStyle(Tone.inkSoft).help("Im Finder zeigen").accessibilityLabel("\(item.owner) im Finder zeigen")
        }
        .padding(.horizontal, 16).padding(.vertical, 10)
    }
}
