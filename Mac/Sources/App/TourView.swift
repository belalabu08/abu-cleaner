import SwiftUI

/// Die Schritte der Einführung: Begrüßung, Rundgang, Zugriff, Wünsche. Gespeichert wird nur die Nummer, damit es nach einem Neustart weitergeht.
enum IntroSteps {
    static let access = TourStop.all.count + 1, last = access + 1
    static func stop(_ step: Int) -> TourStop? { TourStop.all.indices.contains(step - 1) ? TourStop.all[step - 1] : nil }
}

/// Ein Halt des Rundgangs. Titel und Symbol kommen vom Bereich selbst, damit beides nie auseinanderläuft.
struct TourStop: Identifiable {
    struct Fact: Identifiable { let symbol: String, text: String; var id: String { text } }
    let screen: Screen
    let text: String
    let facts: [Fact]
    var id: String { screen.rawValue }

    static var all: [TourStop] { [
        TourStop(screen: .guide, text: L("Clears out what your Mac doesn’t need", "Räumt weg, was dein Mac nicht braucht"), facts: [
            Fact(symbol: "sparkles", text: L("Quick or deep", "Schnell oder gründlich")), Fact(symbol: "eye", text: L("Review first, then confirm", "Erst ansehen, dann bestätigen")), Fact(symbol: "arrow.uturn.backward", text: L("Restore from History", "Zurückholen über den Verlauf"))]),
        TourStop(screen: .storage, text: L("What takes up how much space", "Was wie viel Platz braucht"), facts: [
            Fact(symbol: "moon.stars", text: L("Free on top, used below", "Oben frei, unten belegt")), Fact(symbol: "square.3.layers.3d", text: L("Every layer is a folder", "Jede Schicht ist ein Ordner")), Fact(symbol: "cursorarrow.click", text: L("Click one to open it", "Ein Klick öffnet ihn"))]),
        TourStop(screen: .duplicates, text: L("One copy always stays", "Eine Fassung bleibt immer"), facts: [
            Fact(symbol: "doc.on.doc", text: L("Finds identical files", "Findet gleiche Dateien")), Fact(symbol: "photo.on.rectangle", text: L("Compares similar photos", "Vergleicht ähnliche Fotos")), Fact(symbol: "hand.tap", text: L("You choose what goes", "Du wählst, was wegkommt"))]),
        TourStop(screen: .cloud, text: L("Tidy up photos and files", "Fotos und Dateien ausmisten"), facts: [
            Fact(symbol: "square.on.square", text: L("Finds photo and video copies", "Findet Foto- und Video-Kopien")), Fact(symbol: "arrow.up.arrow.down", text: L("Filter by kind, sort by size", "Nach Art filtern, nach Größe sortieren")), Fact(symbol: "icloud.slash", text: L("Deleting works on all devices", "Löschen gilt auf allen Geräten"))]),
        TourStop(screen: .apps, text: L("Remove apps, leftovers included", "Samt Resten entfernen"), facts: [
            Fact(symbol: "trash", text: L("Finds the leftovers too", "Findet auch die Reste")), Fact(symbol: "clock", text: L("Shows what you haven’t used in ages", "Zeigt lange Unbenutztes")), Fact(symbol: "power", text: L("Pauses background services", "Hält Autostart-Dienste an"))]),
        TourStop(screen: .care, text: L("Quick fixes when something’s stuck", "Kleine Hilfen, wenn etwas hakt"), facts: [
            Fact(symbol: "trash", text: L("Empties the Trash", "Leert den Papierkorb")), Fact(symbol: "wrench.adjustable", text: L("Fixes small problems", "Löst kleine Probleme")), Fact(symbol: "list.number", text: L("Step-by-step guides", "Anleitungen in Schritten"))]),
    ] }
}

/// Wo man in der Einführung steht.
struct IntroProgress: View {
    let step: Int
    var body: some View {
        HStack(spacing: 6) {
            ForEach(0...IntroSteps.last, id: \.self) { index in
                Capsule().fill(index <= step ? AnyShapeStyle(Brand.orbit) : AnyShapeStyle(Tone.line)).frame(width: index == step ? 28 : 10, height: 6)
            }
        }
        .accessibilityElement().accessibilityLabel(L("Step \(step + 1) of \(IntroSteps.last + 1)", "Schritt \(step + 1) von \(IntroSteps.last + 1)"))
    }
}

/// Rundgang durch die echte App: Das Licht in der Seitenleiste wandert von Bereich zu Bereich, rechts steht, was er kann.
/// Wer in der Leiste klickt, springt zu diesem Halt.
struct TourView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.light) private var light
    let stop: TourStop

    var body: some View {
        let step = model.settings.introStep
        HStack(spacing: 0) {
            Sidebar()
            VStack(spacing: 0) {
                ScreenHeader(title: stop.screen.title, text: stop.text) {
                    Button(L("Skip", "Überspringen")) { model.settings.introStep = IntroSteps.access }.buttonStyle(SideButtonStyle())
                }
                ZStack {
                    Group {
                        switch stop.screen {
                        case .storage: SpaceDemo()
                        case .duplicates: TwinDemo()
                        case .cloud: SortDemo()
                        case .apps: AppDemo()
                        case .care: CareDemo()
                        default: CleanDemo()
                        }
                    }
                    .place("halt", stop.id).id(stop.id).transition(Motion.arrive)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .overlay(alignment: .bottomTrailing) { Text(L("Example", "Beispiel")).font(.system(size: 11)).foregroundStyle(Tone.inkSoft).padding(.trailing, 20).padding(.bottom, 12).opacity(stop.screen == .care ? 0 : 1) }
                .nightStage().padding(.horizontal, 32)
                HStack(spacing: 14) {
                    ForEach(Array(stop.facts.enumerated()), id: \.element.id) { index, fact in
                        HStack(spacing: 12) {
                            Image(systemName: fact.symbol).font(.system(size: 14, weight: .medium)).foregroundStyle(.white).frame(width: 36, height: 36).background(Brand.action, in: .circle).accessibilityHidden(true)
                            Text(fact.text).font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink).lineLimit(2).fixedSize(horizontal: false, vertical: true)
                            Spacer(minLength: 0)
                        }
                        .padding(14).frame(maxWidth: .infinity, minHeight: 64).card().arrives(index + 1)
                    }
                }
                .id(stop.id).padding(.horizontal, 32).padding(.top, 16)
                HStack(spacing: 10) {
                    IntroProgress(step: step)
                    Spacer()
                    Button(L("Back", "Zurück")) { model.settings.introStep = step - 1 }.buttonStyle(SideButtonStyle())
                    Button(L("Next", "Weiter")) { model.settings.introStep = step + 1 }.buttonStyle(MainButtonStyle()).keyboardShortcut(.defaultAction)
                }
                .padding(.horizontal, 32).padding(.vertical, 24)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .animation(Motion.quick, value: stop.id)
        .onChange(of: stop.id, initial: true) { light?.enter("halt", stop.id); model.screen = stop.screen }
        .onChange(of: model.screen) { _, screen in
            if let index = TourStop.all.firstIndex(where: { $0.screen == screen.home }) { model.settings.introStep = index + 1 } else { model.screen = stop.screen }
        }
    }
}

// MARK: Vorführungen. Alles läuft einmal und bleibt dann stehen.

/// Suchen, ansehen, bereinigen, mit denselben drei Schritten wie im echten Ablauf.
private struct CleanDemo: View {
    @State private var stage = Motion.isReduced ? 4 : 1
    private let rows = [("shippingbox", L("Caches", "Zwischenspeicher"), L("1.2 GB", "1,2 GB")), ("doc.text", L("Logs", "Protokolle"), "140 MB"), ("hourglass", L("Temporary files", "Temporäre Dateien"), "380 MB")]
    var body: some View {
        HStack(spacing: 56) {
            Stage(mood: stage == 1 || stage == 3 ? .searching : stage == 4 ? .content : .awake, size: 150, onDisc: false, words: .beside)
            VStack(alignment: .leading, spacing: 18) {
                StepTrail(stage: stage)
                VStack(spacing: 0) {
                    ForEach(Array(rows.enumerated()), id: \.offset) { index, row in
                        if index > 0 { RowDivider() }
                        HStack(spacing: 13) {
                            Image(systemName: stage == 4 ? "checkmark" : row.0).font(.system(size: 13, weight: .medium)).foregroundStyle(stage == 4 ? Tone.good : Tone.accent).frame(width: 20).contentTransition(.symbolEffect(.replace))
                            Text(row.1).foregroundStyle(Tone.ink)
                            Spacer()
                            Text(row.2).monospacedDigit().foregroundStyle(Tone.ink).strikethrough(stage == 4, color: Tone.inkSoft)
                        }
                        .font(.system(size: 13, weight: .medium)).padding(.horizontal, 16).padding(.vertical, 12)
                        .opacity(stage == 1 ? 0 : 1).offset(y: stage == 1 ? 12 : 0)
                        .animation(Motion.quick.delay(Double(index) * 0.12), value: stage)
                    }
                }
                .card()
            }
            .frame(maxWidth: 380)
        }
        .padding(.horizontal, 48)
        .task {
            for (next, wait) in [(2, 1.3), (3, 1.9), (4, 1.3)] where stage < next {
                try? await Task.sleep(for: .seconds(wait))
                guard !Task.isCancelled else { return }
                withAnimation(Motion.quick) { stage = next }
            }
        }
        .accessibilityElement().accessibilityLabel(L("Example: scan, review, clean", "Beispiel: suchen, ansehen, bereinigen"))
    }
}

/// Der echte Lichtspeicher mit erfundenen Zahlen.
private struct SpaceDemo: View {
    private static let volume = VolumeInfo(total: 500_000_000_000, available: 190_000_000_000)
    private let whole = [Stratum(id: "offen", title: L("Home folder", "Benutzerordner"), bytes: 180_000_000_000, color: Tone.glow, style: .beam), Stratum(id: "rest", title: L("Other", "Übriges"), bytes: 130_000_000_000, color: Tone.bar, style: .sea)]
    private let folders = [Stratum(id: "filme", title: L("Movies", "Filme"), bytes: 74, color: Tone.category(.media)), Stratum(id: "bilder", title: L("Pictures", "Bilder"), bytes: 46, color: Tone.category(.pictures)),
                           Stratum(id: "dokumente", title: L("Documents", "Dokumente"), bytes: 34, color: Tone.category(.documents)), Stratum(id: "downloads", title: "Downloads", bytes: 26, color: Tone.category(.downloads))]
    @State private var hovered: String?
    var body: some View {
        HStack(spacing: 38) {
            HStack(spacing: 12) {
                TideMarks(volume: Self.volume).environment(\.layoutDirection, .rightToLeft).frame(width: 58)
                VesselView(strata: whole, capacity: Self.volume.total).frame(width: 84)
            }
            VesselView(strata: folders, showsNames: true, highlighted: hovered, onHover: { hovered = $0 })
        }
        .frame(maxWidth: 560, maxHeight: 300).padding(.vertical, 30).padding(.horizontal, 40)
    }
}

/// Drei gleiche Bilder: Eines bleibt, die Kopien treten zurück.
private struct TwinDemo: View {
    @State private var isSorted = Motion.isReduced
    var body: some View {
        HStack(spacing: isSorted ? 34 : -96) {
            tile(kept: true).zIndex(3)
            tile(kept: false).rotationEffect(.degrees(isSorted ? 0 : 5)).zIndex(2)
            tile(kept: false).rotationEffect(.degrees(isSorted ? 0 : 10)).zIndex(1)
        }
        .padding(30)
        .task {
            try? await Task.sleep(for: .seconds(0.7))
            withAnimation(Motion.isReduced ? nil : .spring(duration: 0.8, bounce: 0.2)) { isSorted = true }
        }
        .accessibilityElement().accessibilityLabel(L("Example: one picture stays, two copies can go", "Beispiel: Ein Bild bleibt, zwei Kopien können weg"))
    }
    private func tile(kept: Bool) -> some View {
        VStack(spacing: 14) {
            Picture().frame(width: 168, height: 124).clipShape(.rect(cornerRadius: 14))
                .overlay { RoundedRectangle(cornerRadius: 14).strokeBorder(.white.opacity(kept || !isSorted ? 0.5 : 0.35), style: StrokeStyle(lineWidth: 1.5, dash: kept || !isSorted ? [] : [5, 4])) }
                .opacity(kept || !isSorted ? 1 : 0.45)
            Label(kept ? L("Stays", "Bleibt") : L("Copy", "Kopie"), systemImage: kept ? "checkmark.circle.fill" : "circle.dashed").font(.system(size: 13, weight: .semibold))
                .foregroundStyle(kept ? Tone.good : Tone.inkSoft).opacity(isSorted ? 1 : 0)
        }
    }
    /// Selbst gezeichnetes Motiv: Sonne über Hügeln.
    private struct Picture: View {
        var body: some View {
            Canvas { context, area in
                context.fill(Path(CGRect(origin: .zero, size: area)), with: .linearGradient(Gradient(colors: [Color(cgColor: LightCore.rgb(0x4B55C8)), Color(cgColor: LightCore.rgb(0xF3A27C))]), startPoint: .zero, endPoint: CGPoint(x: 0, y: area.height)))
                context.fill(Path(ellipseIn: CGRect(x: area.width * 0.6, y: area.height * 0.3, width: 30, height: 30)), with: .color(Color(cgColor: LightCore.rgb(0xFFF1D6))))
                for (index, color) in [UInt32(0x6A4BB0), 0x3A2F86, 0x1C1E52].enumerated() {
                    let base = area.height * (0.62 + 0.13 * Double(index)), hill = Path { path in
                        path.move(to: CGPoint(x: 0, y: area.height))
                        for x in stride(from: 0.0, through: area.width, by: 4) { path.addLine(to: CGPoint(x: x, y: base - 13 * sin(x / 27 + Double(index) * 2.1))) }
                        path.addLine(to: CGPoint(x: area.width, y: area.height)); path.closeSubpath()
                    }
                    context.fill(hill, with: .color(Color(cgColor: LightCore.rgb(color))))
                }
            }
        }
    }
}

/// Videos rücken nach Größe an ihren Platz.
private struct SortDemo: View {
    @State private var isSorted = Motion.isReduced
    private static let clips: [(scene: UInt64, bytes: Int64)] = [(20, 640_000_000), (25, 2_800_000_000), (31, 180_000_000), (44, 1_100_000_000)]
    var body: some View {
        let order = isSorted ? Self.clips.sorted { $0.bytes > $1.bytes } : Self.clips
        HStack(alignment: .bottom, spacing: 18) {
            ForEach(order, id: \.scene) { clip in
                VStack(spacing: 12) {
                    if let image = SamplePhotoLibrary.draw(clip.scene, width: 280, height: 210) {
                        Image(decorative: image, scale: 2).resizable().aspectRatio(4 / 3, contentMode: .fit).clipShape(.rect(cornerRadius: 12))
                            .overlay { RoundedRectangle(cornerRadius: 12).strokeBorder(.white.opacity(0.45)) }
                            .overlay { Image(systemName: "play.fill").font(.system(size: 15)).foregroundStyle(.white).shadow(color: .black.opacity(0.5), radius: 4) }
                    }
                    Text(clip.bytes.asSize).font(.system(size: 13, weight: .semibold)).monospacedDigit().foregroundStyle(Tone.ink)
                }
                .frame(width: 132)
            }
        }
        .padding(30)
        .task {
            try? await Task.sleep(for: .seconds(0.8))
            withAnimation(Motion.isReduced ? nil : .spring(duration: 0.8, bounce: 0.2)) { isSorted = true }
        }
        .accessibilityElement().accessibilityLabel(L("Example: videos sorted by size", "Beispiel: Videos nach Größe sortiert"))
    }
}

/// Ein Programm und was es sonst noch auf dem Mac ablegt.
private struct AppDemo: View {
    @State private var isOut = Motion.isReduced
    private let rests = [("gearshape", L("Settings", "Einstellungen")), ("shippingbox", L("Caches", "Zwischenspeicher")), ("doc.text", L("Logs", "Protokolle"))]
    var body: some View {
        HStack(spacing: 0) {
            VStack(spacing: 14) {
                Image(systemName: "paintbrush.pointed.fill").font(.system(size: 42)).foregroundStyle(.white)
                    .frame(width: 104, height: 104).background(LinearGradient(colors: [Color(cgColor: LightCore.rgb(0xFF9F5A)), Color(cgColor: LightCore.rgb(0xD9487E))], startPoint: .topLeading, endPoint: .bottomTrailing), in: .rect(cornerRadius: 25))
                    .shadow(color: Color(cgColor: LightCore.rgb(0xE8577E, 0.6)), radius: 22)
                Text(L("Paint app", "Malprogramm")).font(.system(size: 13, weight: .semibold)).foregroundStyle(Tone.ink)
            }
            Threads().trim(from: 0, to: isOut ? 1 : 0).stroke(Brand.orbit, style: StrokeStyle(lineWidth: 2, lineCap: .round)).frame(width: 130, height: 132).padding(.bottom, 30).padding(.horizontal, 10)
                .animation(Motion.isReduced ? nil : .easeOut(duration: 0.6), value: isOut)
            VStack(spacing: 12) {
                ForEach(Array(rests.enumerated()), id: \.offset) { index, rest in
                    HStack(spacing: 12) {
                        Image(systemName: rest.0).foregroundStyle(Tone.accent).frame(width: 20)
                        Text(rest.1).foregroundStyle(Tone.ink)
                        Spacer(minLength: 0)
                    }
                    .font(.system(size: 13, weight: .medium)).padding(.horizontal, 16).frame(width: 210, height: 44).card()
                    .opacity(isOut ? 1 : 0).offset(x: isOut ? 0 : -22).animation(Motion.quick.delay(0.35 + Double(index) * 0.1), value: isOut)
                }
            }
            .padding(.bottom, 30)
        }
        .padding(.top, 30)
        .task { try? await Task.sleep(for: .seconds(0.45)); isOut = true }
        .accessibilityElement().accessibilityLabel(L("Example: an app with its settings, caches and logs", "Beispiel: ein Programm mit Einstellungen, Zwischenspeicher und Protokollen"))
    }
    private struct Threads: Shape {
        func path(in rect: CGRect) -> Path {
            Path { path in
                for end in [rect.minY + 10, rect.midY, rect.maxY - 10] {
                    path.move(to: CGPoint(x: rect.minX, y: rect.midY))
                    path.addCurve(to: CGPoint(x: rect.maxX, y: end), control1: CGPoint(x: rect.midX, y: rect.midY), control2: CGPoint(x: rect.midX, y: end))
                }
            }
        }
    }
}

/// Die echten Handgriffe aus „Wartung“.
private struct CareDemo: View {
    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 14), count: 2), spacing: 14) {
            ForEach(Array(MaintenanceTask.all.prefix(4).enumerated()), id: \.element.id) { index, task in
                VStack(alignment: .leading, spacing: 12) {
                    Image(systemName: task.symbol).font(.system(size: 18)).foregroundStyle(Tone.accent).frame(height: 22)
                    VStack(alignment: .leading, spacing: 3) {
                        Text(task.purpose).font(.system(size: 14, weight: .semibold)).foregroundStyle(Tone.ink)
                        Text(task.title).font(.system(size: 12)).foregroundStyle(Tone.inkSoft)
                    }
                    .lineLimit(1)
                }
                .padding(18).frame(maxWidth: .infinity, alignment: .leading).card().arrives(index)
            }
        }
        .frame(maxWidth: 560).padding(.horizontal, 40)
        .accessibilityElement(children: .combine)
    }
}
