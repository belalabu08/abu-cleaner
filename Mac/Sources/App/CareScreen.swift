import AppKit
import SwiftUI

struct Guide: Identifiable {
    let id: String
    let title: String
    let reason: String
    let steps: [String]
    var command: String?
    var link: (title: String, address: String)?

    static let all: [Guide] = [
        Guide(id: "disk", title: "Laufwerk prüfen",
              reason: "Sichere vorher offene Dokumente.",
              steps: ["Links dein Laufwerk wählen.", "Auf „Erste Hilfe“ klicken."],
              link: ("Öffnen", "file:///System/Applications/Utilities/Disk%20Utility.app")),
        Guide(id: "dns", title: "Internetadressen ganz zurücksetzen",
              reason: "Braucht dein Passwort, deshalb im Terminal.",
              steps: ["Befehl kopieren und im Terminal einfügen.", "Passwort eingeben. Es bleibt unsichtbar."],
              command: "sudo dscacheutil -flushcache; sudo killall -HUP mDNSResponder"),
        Guide(id: "backup", title: "Alte iPhone-Backups entfernen",
              reason: "Backups können unersetzlich sein.",
              steps: ["iPhone verbinden und im Finder wählen.", "„Allgemein“ > „Backups verwalten“.", "Nur löschen, was du sicher nicht brauchst."]),
        Guide(id: "storage", title: "Vorschläge von macOS",
              reason: "macOS kann Fotos und Dokumente nach iCloud auslagern.",
              steps: ["Empfehlungen ansehen und einzeln entscheiden."],
              link: ("Öffnen", "x-apple.systempreferences:com.apple.settings.Storage")),
    ]
}

struct CareScreen: View {
    enum Outcome: Equatable { case running, done, failed(String) }
    @Environment(AppModel.self) private var model
    @State private var outcomes: [String: Outcome] = [:]
    @State private var pending: MaintenanceTask?
    @State private var copied: String?

    var body: some View {
        VStack(spacing: 0) {
            ScreenHeader(title: "Wartung", text: "Kleine Hilfen, wenn etwas hakt") {}
            ScrollView {
                VStack(alignment: .leading, spacing: 26) {
                    section(1, "Platz schaffen") {
                        trashRow
                        RowDivider()
                        place("hourglass", "Temporäre Dateien", "Seit einer Woche unberührt", "Ansehen") {
                            model.screen = .cleanup
                            if model.cleanup.state == .idle { model.scanCleanup() }
                        }
                    }
                    section(2, "Probleme lösen") {
                        ForEach(MaintenanceTask.all) { task in
                            if task.id != MaintenanceTask.all.first?.id { RowDivider() }
                            row(task)
                        }
                    }
                    section(3, "Anleitungen") {
                        ForEach(guides) { guide in
                            if guide.id != guides.first?.id { RowDivider() }
                            guideRow(guide)
                        }
                    }
                }
                .padding(.horizontal, 32).padding(.top, 8).padding(.bottom, 32)
            }
            .softEdges()
        }
        .onAppear { model.loadTrash() }
        .confirmationDialog(pending.map { "\($0.title)?" } ?? "", isPresented: Binding(get: { pending != nil }, set: { if !$0 { pending = nil } }),
                            titleVisibility: .visible, presenting: pending) { task in
            Button(task.button) { run(task) }
            Button("Abbrechen", role: .cancel) {}
        } message: { Text($0.effect) }
    }

    /// Terminalbefehle gehören nicht in den einfachen Modus.
    private var guides: [Guide] { Guide.all.filter { !model.settings.simpleMode || $0.command == nil } }

    @ViewBuilder private var trashRow: some View {
        if let trash = model.trash {
            place("trash", "Papierkorb leeren",
                  trash.isEmpty ? "Leer" : "\(trash.count.counted("Objekt", "Objekte")) · \(trash.reduce(0) { $0 + $1.bytes }.asSize)",
                  "Ansehen", risk: trash.isEmpty ? nil : .high, enabled: !trash.isEmpty) { model.reviewTrash() }
        } else {
            place("trash", "Papierkorb leeren", model.trashIsKnown
                  ? "Zugriff fehlt, bitte im Finder leeren" : "Wird gelesen …",
                  "Im Finder", enabled: model.trashIsKnown) { model.openTrash() }
        }
    }

    private func place(_ symbol: String, _ title: String, _ text: String, _ button: String, risk: Risk? = nil, enabled: Bool = true,
                       _ action: @escaping () -> Void) -> some View {
        HStack(spacing: 14) {
            Image(systemName: symbol).font(.system(size: 16)).foregroundStyle(Tone.accent).frame(width: 24)
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 10) {
                    Text(title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                    if let risk { RiskBadge(risk: risk) }
                }
                Text(text).font(.system(size: 12)).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 12)
            Button(button, action: action).buttonStyle(SideButtonStyle()).disabled(!enabled)
        }
        .padding(.horizontal, 16).padding(.vertical, 12)
    }

    private func section<Content: View>(_ index: Int, _ title: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            SectionTitle(title)
            VStack(spacing: 0, content: content).card()
        }
        .arrives(index)
    }

    private func row(_ task: MaintenanceTask) -> some View {
        HStack(spacing: 14) {
            Image(systemName: task.symbol).font(.system(size: 16)).foregroundStyle(Tone.accent).frame(width: 24)
            VStack(alignment: .leading, spacing: 2) {
                Text(task.title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                Text(task.purpose).font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
                if case .failed(let reason) = outcomes[task.id] {
                    Text("Hat nicht geklappt: \(reason)").font(.system(size: 12)).foregroundStyle(Tone.alert)
                }
            }
            Spacer()
            if outcomes[task.id] == .done {
                Label(model.places.isDemo ? "Nur simuliert" : "Erledigt", systemImage: "checkmark")
                    .font(.system(size: 12, weight: .medium)).foregroundStyle(Tone.accent)
            }
            if outcomes[task.id] == .running { ProgressView().controlSize(.small) }
            Button(task.button) { pending = task }.buttonStyle(SideButtonStyle()).disabled(outcomes[task.id] == .running)
                .accessibilityLabel("\(task.title): \(task.button)")
        }
        .padding(.horizontal, 16).padding(.vertical, 12)
    }

    private func run(_ task: MaintenanceTask) {
        outcomes[task.id] = .running
        let demo = model.places.isDemo
        Task {
            do {
                try await inBackground { if !demo { for command in task.commands { try CommandRunner.run(command) } } }
                outcomes[task.id] = .done
            } catch { outcomes[task.id] = .failed(error.localizedDescription) }
        }
    }

    private func guideRow(_ guide: Guide) -> some View {
        DisclosureGroup {
            VStack(alignment: .leading, spacing: 8) {
                Text(guide.reason).foregroundStyle(Tone.inkSoft).fixedSize(horizontal: false, vertical: true)
                ForEach(Array(guide.steps.enumerated()), id: \.offset) { index, step in
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text("\(index + 1).").monospacedDigit().foregroundStyle(Tone.inkSoft)
                        Text(step).foregroundStyle(Tone.ink).fixedSize(horizontal: false, vertical: true)
                    }
                }
                if let command = guide.command {
                    HStack {
                        Text(command).font(.system(size: 12, design: .monospaced)).textSelection(.enabled).foregroundStyle(Tone.ink)
                        Spacer()
                        Button(copied == guide.id ? "Kopiert" : "Kopieren") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(command, forType: .string)
                            copied = guide.id
                        }.buttonStyle(SideButtonStyle())
                    }
                    .padding(10).background(Tone.canvas, in: .rect(cornerRadius: 8))
                }
                if let link = guide.link {
                    Button(link.title) { model.openSettings(link.address) }.buttonStyle(SideButtonStyle())
                }
            }
            .font(.system(size: 12)).padding(.leading, 4).padding(.top, 8).frame(maxWidth: .infinity, alignment: .leading)
        } label: {
            Text(guide.title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
        }
        .padding(.horizontal, 16).padding(.vertical, 12)
    }
}
