import SwiftUI

/// Kleines „i“ neben einem Eintrag. Erst ein Klick erklärt, was dahintersteckt.
struct AboutButton: View {
    @Environment(AppModel.self) private var model
    let title: String
    var url: URL?
    let about: () -> Explanation
    @State private var isOpen = false
    var body: some View {
        Button { isOpen.toggle() } label: { Image(systemName: "info.circle").foregroundStyle(isOpen ? Tone.accent : Tone.inkSoft) }
            .buttonStyle(.borderless).help(L("What is this?", "Was ist das?")).accessibilityLabel(L("About \(title)", "Was ist \(title)?"))
            .popover(isPresented: $isOpen, arrowEdge: .bottom) { AboutCard(title: title, url: url, about: about()).environment(model).environment(\.locale, Language.current.locale) }
    }
}

struct AboutCard: View {
    @Environment(AppModel.self) private var model
    let title: String
    let url: URL?
    let about: Explanation
    @State private var peek: ContentPeek?
    @State private var isPeeking = false

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 3) {
                Text(title).font(.system(size: 14, weight: .semibold)).foregroundStyle(Tone.ink).lineLimit(2).truncationMode(.middle)
                if let url {
                    Text(url.shortPath(home: model.places.home)).font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
                        .lineLimit(2).truncationMode(.middle).textSelection(.enabled).help(url.path)
                }
            }
            part(L("What is this?", "Was ist das?"), about.what.text)
            if isPeeking || peek?.parts.isEmpty == false { contents }
            part(L("What happens if I delete it?", "Was passiert beim Löschen?"), about.effect.text)
            if let warning = about.warning {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Image(systemName: "exclamationmark.triangle").foregroundStyle(about.isFinal ? Tone.alert : Tone.caution).accessibilityHidden(true)
                    Text(warning).foregroundStyle(Tone.ink).fixedSize(horizontal: false, vertical: true)
                }
            }
            if !about.isFinal {
                Rectangle().fill(Tone.line).frame(height: 1)
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Image(systemName: "arrow.uturn.backward").accessibilityHidden(true)
                    Text(L("Goes to the Trash first. Until you empty it, you can restore this, as long as nothing new has taken its old place.", "Kommt zuerst in den Papierkorb. Bis der geleert ist, kannst du es zurückholen, solange am alten Ort nichts Neues liegt."))
                        .fixedSize(horizontal: false, vertical: true)
                }
                .font(.system(size: 11)).foregroundStyle(Tone.inkSoft)
            }
        }
        .font(.system(size: 12)).padding(18).frame(width: 330, alignment: .leading)
        .task {
            guard let url else { return }
            isPeeking = ContentPeek.isUseful(url)
            peek = (try? await inBackground { try ContentPeek.read(url) }) ?? nil
            isPeeking = false
        }
    }

    private func part(_ title: String, _ text: String) -> some View {
        VStack(alignment: .leading, spacing: 3) {
            Text(title).font(.system(size: 11, weight: .semibold)).foregroundStyle(Tone.accent)
            Text(text).foregroundStyle(Tone.ink).fixedSize(horizontal: false, vertical: true)
        }
    }

    /// Was gerade wirklich darin liegt.
    private var contents: some View {
        VStack(alignment: .leading, spacing: 5) {
            if let peek {
                ForEach(peek.parts) { part in
                    HStack(spacing: 10) {
                        Text(part.name).lineLimit(1).truncationMode(.middle)
                        Spacer(minLength: 8)
                        Text(part.bytes.asSize).monospacedDigit().fixedSize()
                    }
                }
                Text([peek.others > 0 ? "\(peek.others.counted(L("more item", "weiterer Eintrag"), L("more items", "weitere Einträge")))" : nil, L("\(peek.files.counted(L("file", "Datei"), L("files", "Dateien"))) in total", "\(peek.files.counted(L("file", "Datei"), L("files", "Dateien"))) insgesamt")].compactMap { $0 }.joined(separator: ", "))
                    .foregroundStyle(Tone.inkSoft)
            } else { Text(L("Reading contents…", "Inhalt wird gelesen …")).foregroundStyle(Tone.inkSoft) }
        }
        .font(.system(size: 11)).foregroundStyle(Tone.ink)
        .padding(10).frame(maxWidth: .infinity, alignment: .leading).background(Tone.accent.opacity(0.08), in: .rect(cornerRadius: 9))
    }
}

extension AppModel {
    func about(_ item: GuidedItem) -> Explanation {
        switch item.step {
        case .move(let removal): removal.about ?? .file(removal.url, isInCloud: false)
        case .delete(let trash): aboutTrash(trash)
        }
    }
    func aboutTrash(_ item: TrashItem) -> Explanation {
        let origin = historyEntries.first { $0.canRestore && $0.trashPath == item.url.path }
        return .trash(item.url, from: origin.map { URL(filePath: $0.originalPath).deletingLastPathComponent().shortPath(home: places.home) })
    }
}
