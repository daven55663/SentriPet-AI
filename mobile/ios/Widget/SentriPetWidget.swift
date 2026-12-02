import SentriPetKit
import SwiftUI
import WidgetKit

@main
struct SentriPetWidgets: WidgetBundle {
    var body: some Widget {
        RingsWidget()
    }
}

/// The main AIs as rings: 2 × 2 when small, a row when medium, with every window's countdown when large; on the lock
/// screen the one that runs out first (circular), three rings (rectangular) or one line.
struct RingsWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "SentriPetRings", provider: RingsTimeline()) { entry in
            RingsWidgetView(entry: entry)
                .containerBackground(for: .widget) { Color("WidgetBackground") }
        }
        .configurationDisplayName(L("widget_name"))
        .description(L("widget_description"))
        .supportedFamilies([
            .systemSmall, .systemMedium, .systemLarge, .accessoryCircular, .accessoryRectangular, .accessoryInline,
        ])
    }
}

struct RingsWidgetView: View {
    @Environment(\.widgetFamily) private var family
    let entry: RingsEntry

    var body: some View {
        switch family {
        case .systemMedium:
            MediumRings(entry: entry)
        case .systemLarge, .systemExtraLarge:
            LargeRings(entry: entry)
        case .accessoryCircular:
            CircularRing(entry: entry)
        case .accessoryRectangular:
            RectangularRings(entry: entry)
        case .accessoryInline:
            InlineText(entry: entry)
        default:
            SmallRings(entry: entry)
        }
    }
}

/// Reads the numbers the app saved; when they are older than ten minutes, fetches from the computer first. The next
/// reload is in 15 minutes (iOS decides when exactly), with extra entries at the resets in between.
struct RingsTimeline: TimelineProvider {
    func placeholder(in context: Context) -> RingsEntry {
        .sample(now: Date())
    }

    func getSnapshot(in context: Context, completion: @escaping (RingsEntry) -> Void) {
        let now = Date()
        let entry = RingsEntry.load(now: now)
        completion(context.isPreview && entry.main.isEmpty ? .sample(now: now) : entry)
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<RingsEntry>) -> Void) {
        Task {
            let state = SyncState().view()
            if state.paired, Date().timeIntervalSince(state.fetchedAt ?? .distantPast) > 10 * 60 {
                await Sync.refresh(reloadWidgets: false, budget: 10)
            }
            let now = Date()
            let first = RingsEntry.load(now: now)
            let next = now.addingTimeInterval(15 * 60)
            let resets = Set(first.main.flatMap { $0.meters.compactMap(\.resetsAt) }.filter { $0 > now && $0 < next }).sorted()
            let entries = [first] + resets.map { RingsEntry.load(now: $0.addingTimeInterval(1)) }
            completion(Timeline(entries: entries, policy: .after(next)))
        }
    }
}
