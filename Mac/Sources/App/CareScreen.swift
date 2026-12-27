import AppKit
import SwiftUI

struct Guide: Identifiable {
    let id: String
    let title: String
    let reason: String
    let steps: [String]
    var command: String?
    var link: (title: String, address: String)?

    static var all: [Guide] { [
        Guide(id: "disk", title: L("Check your drive", "Laufwerk prüfen"),
              reason: L("Save any open documents first.", "Sichere vorher offene Dokumente."),
              steps: [L("Select your drive on the left.", "Links dein Laufwerk wählen."), L("Click “First Aid”.", "Auf „Erste Hilfe“ klicken.")],
              link: (L("Open", "Öffnen"), "file:///System/Applications/Utilities/Disk%20Utility.app")),
        Guide(id: "dns", title: L("Fully reset internet addresses", "Internetadressen ganz zurücksetzen"),
              reason: L("Needs your password, so it runs in Terminal.", "Braucht dein Passwort, deshalb im Terminal."),
              steps: [L("Copy the command and paste it into Terminal.", "Befehl kopieren und im Terminal einfügen."), L("Type your password. It stays invisible.", "Passwort eingeben. Es bleibt unsichtbar.")],
              command: "sudo dscacheutil -flushcache; sudo killall -HUP mDNSResponder"),
        Guide(id: "backup", title: L("Remove old iPhone backups", "Alte iPhone-Backups entfernen"),
              reason: L("Backups can be irreplaceable.", "Backups können unersetzlich sein."),
              steps: [L("Connect your iPhone and select it in Finder.", "iPhone verbinden und im Finder wählen."), L("“General” > “Manage Backups”.", "„Allgemein“ > „Backups verwalten“."), L("Only delete what you’re sure you don’t need.", "Nur löschen, was du sicher nicht brauchst.")]),
        Guide(id: "storage", title: L("Suggestions from macOS", "Vorschläge von macOS"),
              reason: L("macOS can move photos and documents to iCloud.", "macOS kann Fotos und Dokumente nach iCloud auslagern."),
              steps: [L("Look through the recommendations and decide one by one.", "Empfehlungen ansehen und einzeln entscheiden.")],
              link: (L("Open", "Öffnen"), "x-apple.systempreferences:com.apple.settings.Storage")),
    ] }
}

struct CareScreen: View {
    enum Outcome: Equatable { case running, done, failed(String) }
    @Environment(AppModel.self) private var model
    @State private var outcomes: [String: Outcome] = [:]
    @State private var pending: MaintenanceTask?
    @State private var copied: String?

    var body: some View {
        VStack(spacing: 0) {
            ScreenHeader(title: L("Maintenance", "Wartung"), text: L("Quick fixes when something’s stuck", "Kleine Hilfen, wenn etwas hakt")) {}
            ScrollView {
                VStack(alignment: .leading, spacing: 26) {
                    section(1, L("Free up space", "Platz schaffen")) {
                        trashRow
                        RowDivider()
                        place("hourglass", L("Temporary files", "Temporäre Dateien"), L("Untouched for a week", "Seit einer Woche unberührt"), L("Review", "Ansehen")) {
                            model.screen = .cleanup
                            if model.cleanup.state == .idle { model.scanCleanup() }
                        }
                    }
                    section(2, L("Fix problems", "Probleme lösen")) {
                        ForEach(MaintenanceTask.all) { task in
                            if task.id != MaintenanceTask.all.first?.id { RowDivider() }
                            row(task)
                        }
                    }
                    section(3, L("Step-by-step guides", "Anleitungen")) {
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
        .confirmationDialog(pending.map { "\($0.title.text)?" } ?? "", isPresented: Binding(get: { pending != nil }, set: { if !$0 { pending = nil } }),
                            titleVisibility: .visible, presenting: pending) { task in
            Button(task.button.text) { run(task) }
            Button(L("Cancel", "Abbrechen"), role: .cancel) {}
        } message: { Text($0.effect) }
    }

    /// Terminalbefehle gehören nicht in den einfachen Modus.
    private var guides: [Guide] { Guide.all.filter { !model.settings.simpleMode || $0.command == nil } }

    @ViewBuilder private var trashRow: some View {
        if let trash = model.trash {
            place("trash", L("Empty Trash", "Papierkorb leeren"),
                  trash.isEmpty ? L("Empty", "Leer") : "\(trash.count.counted(L("item", "Objekt"), L("items", "Objekte"))) · \(trash.reduce(0) { $0 + $1.bytes }.asSize)",
                  L("Review", "Ansehen"), risk: trash.isEmpty ? nil : .high, enabled: !trash.isEmpty) { model.reviewTrash() }
        } else {
            place("trash", L("Empty Trash", "Papierkorb leeren"), model.trashIsKnown
                  ? L("No access, please empty it in Finder", "Zugriff fehlt, bitte im Finder leeren") : L("Reading…", "Wird gelesen …"),
                  L("In Finder", "Im Finder"), enabled: model.trashIsKnown) { model.openTrash() }
        }
    }

    private func place(_ symbol: String, _ title: String, _ text: String, _ button: String, risk: Risk? = nil, enabled: Bool = true,
                       _ action: @escaping () -> Void) -> some View {
        HStack(spacing: 14) {
            Image(systemName: symbol).font(.system(size: 16)).foregroundStyle(Tone.accent).frame(width: 24).accessibilityHidden(true)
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
            Image(systemName: task.symbol).font(.system(size: 16)).foregroundStyle(Tone.accent).frame(width: 24).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(task.title).font(.system(size: 13, weight: .medium)).foregroundStyle(Tone.ink)
                Text(task.purpose).font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
                if case .failed(let reason) = outcomes[task.id] {
                    Text(L("That didn’t work: \(reason)", "Hat nicht geklappt: \(reason)")).font(.system(size: 12)).foregroundStyle(Tone.alert)
                }
            }
            Spacer()
            if outcomes[task.id] == .done {
                Label(model.places.isDemo ? L("Simulated only", "Nur simuliert") : L("Done", "Erledigt"), systemImage: "checkmark")
                    .font(.system(size: 12, weight: .medium)).foregroundStyle(Tone.accent)
            }
            if outcomes[task.id] == .running { ProgressView().controlSize(.small) }
            Button(task.button.text) { pending = task }.buttonStyle(SideButtonStyle()).disabled(outcomes[task.id] == .running)
                .accessibilityLabel("\(task.title.text): \(task.button.text)")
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
                        Button(copied == guide.id ? L("Copied", "Kopiert") : L("Copy", "Kopieren")) {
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
