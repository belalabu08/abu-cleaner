import SwiftUI
import WidgetKit

/// Freier Speicher auf dem Schreibtisch. Liest nur die Angaben zum Laufwerk, keine Dateien.
struct SpaceEntry: TimelineEntry {
    let date: Date
    var available: Int64 = 0
    var total: Int64 = 0

    static func now() -> SpaceEntry {
        // Dieselbe Sprache wie in der App. Kommt das Widget nicht an die Einstellungen, bleibt es englisch.
        Language.current = Language.saved(in: UserDefaults(suiteName: "app.abucleaner.mac"))
        let keys: Set<URLResourceKey> = [.volumeTotalCapacityKey, .volumeAvailableCapacityForImportantUsageKey, .volumeAvailableCapacityKey]
        guard let values = try? URL(filePath: "/System/Volumes/Data").resourceValues(forKeys: keys), let total = values.volumeTotalCapacity else {
            return SpaceEntry(date: .now)
        }
        let important = values.volumeAvailableCapacityForImportantUsage ?? 0
        return SpaceEntry(date: .now, available: important > 0 ? important : Int64(values.volumeAvailableCapacity ?? 0), total: Int64(total))
    }
}

struct SpaceProvider: TimelineProvider {
    func placeholder(in context: Context) -> SpaceEntry { SpaceEntry(date: .now, available: 120_000_000_000, total: 500_000_000_000) }
    func getSnapshot(in context: Context, completion: @escaping (SpaceEntry) -> Void) { completion(.now()) }
    func getTimeline(in context: Context, completion: @escaping (Timeline<SpaceEntry>) -> Void) {
        completion(Timeline(entries: [.now()], policy: .after(.now.addingTimeInterval(3600))))
    }
}

struct SpaceWidgetView: View {
    let entry: SpaceEntry

    var body: some View {
        let used = entry.total > 0 ? Double(entry.total - entry.available) / Double(entry.total) : 0
        VStack(alignment: .leading, spacing: 6) {
            // Lichtspeicher in klein: unten belegt, oben frei, auf der Oberfläche der Lichtkern.
            GeometryReader { area in
                let level = area.size.height * (1 - used)
                ZStack(alignment: .top) {
                    Color.white.opacity(0.08)
                    Canvas { context, area in
                        context.withCGContext { LightCore.glow($0, CGPoint(x: area.width / 2, y: area.height / 2), area.width / 2,
                            [LightCore.rgb(0xFFFFFF), LightCore.rgb(0xFFE3A6), LightCore.rgb(0xFF9F5A, 0.3), LightCore.rgb(0xFF9F5A, 0)]) }
                    }
                    .frame(width: 46, height: 46).offset(y: level - 23)
                    Surface(level: level)
                        .fill(LinearGradient(colors: [Color(cgColor: LightCore.rgb(0x7F8CFF)), Color(cgColor: LightCore.rgb(0x36D6CC))], startPoint: .top, endPoint: .bottom))
                        .widgetAccentable()
                }
                .clipShape(.rect(cornerRadius: 13)).overlay(RoundedRectangle(cornerRadius: 13).strokeBorder(.white.opacity(0.35)))
            }
            .frame(height: 74)
            Spacer(minLength: 0)
            Text(entry.total > 0 ? entry.available.formatted(.byteCount(style: .file).locale(Language.current.locale)) : L("Unknown", "Unbekannt"))
                .font(.system(size: 19, weight: .semibold)).minimumScaleFactor(0.7).lineLimit(1).foregroundStyle(.white)
            Text(L("available", "verfügbar")).font(.system(size: 12)).foregroundStyle(.white.opacity(0.7))
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        .containerBackground(LinearGradient(colors: LightCore.night.map { Color(cgColor: $0) }, startPoint: .topLeading, endPoint: .bottomTrailing), for: .widget)
        .widgetURL(URL(string: "abucleaner://uebersicht"))
        .accessibilityElement(children: .combine)
    }
}

private struct Surface: Shape {
    let level: CGFloat
    func path(in rect: CGRect) -> Path {
        Path { path in
            path.move(to: CGPoint(x: rect.minX, y: rect.maxY))
            for x in stride(from: rect.minX, through: rect.maxX, by: 2) { path.addLine(to: CGPoint(x: x, y: level + 1.6 * sin(x / 13))) }
            path.addLine(to: CGPoint(x: rect.maxX, y: level)); path.addLine(to: CGPoint(x: rect.maxX, y: rect.maxY)); path.closeSubpath()
        }
    }
}

struct SpaceWidget: Widget {
    init() { Language.current = Language.saved(in: UserDefaults(suiteName: "app.abucleaner.mac")) }
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "freierSpeicher", provider: SpaceProvider()) { SpaceWidgetView(entry: $0) }
            .configurationDisplayName(L("Free space", "Freier Speicher"))
            .description(L("Shows how much space is available on your Mac.", "Zeigt, wie viel Platz auf deinem Mac verfügbar ist."))
            .supportedFamilies([.systemSmall])
    }
}

@main struct AbuCleanerWidgets: WidgetBundle { var body: some Widget { SpaceWidget() } }
