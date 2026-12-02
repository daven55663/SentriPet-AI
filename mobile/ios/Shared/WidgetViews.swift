import SentriPetKit
import SwiftUI
import WidgetKit

/// What a widget shows at one moment: the main AIs from the newest snapshot.
struct RingsEntry: TimelineEntry {
    let date: Date
    let paired: Bool
    let main: [Provider]
    let updatedAt: Date?

    static func load(now: Date) -> RingsEntry {
        let v = SyncState().view()
        let main = v.snapshot.map { MainAis.pick($0.providers, chosen: MainChoice.chosen(), now: now) } ?? []
        return RingsEntry(date: now, paired: v.paired, main: main, updatedAt: v.snapshot?.updatedAt)
    }

    /// Example numbers for the widget gallery.
    static func sample(now: Date) -> RingsEntry {
        RingsEntry(date: now, paired: true, main: MainAis.pick(Snapshot.sample(now: now).providers, chosen: nil, now: now),
                   updatedAt: now)
    }
}

/// A ring with the percentage inside and the name (and the window's name) below.
struct RingCell: View {
    let ai: Provider
    let now: Date
    let ring: CGFloat
    var window = false

    var body: some View {
        let r = ai.ring(now)
        VStack(spacing: ring * 0.07) {
            Ring(fraction: r.fraction, color: r.color, lineWidth: ring * 0.12) {
                PercentText(left: ai.remainingAt(now), unlimited: ai.endless, size: ring * 0.27)
                    .padding(.horizontal, ring * 0.1)
            }
            .frame(width: ring, height: ring)
            VStack(spacing: 0) {
                Text(verbatim: ai.name)
                    .font(.system(size: 11, weight: .semibold))
                    .lineLimit(1)
                if window {
                    Text(verbatim: Fmt.mainLine(ai, now: now))
                        .font(.system(size: 10))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            }
        }
    }
}

/// Small: the main AIs in a 2 × 2 grid (one or two side by side, bigger).
struct SmallRings: View {
    let entry: RingsEntry

    var body: some View {
        if entry.main.isEmpty {
            EmptyWidget(entry: entry)
        } else {
            GeometryReader { g in
                let main = entry.main
                let cols = main.count == 1 ? 1 : 2
                let rows = main.count > 2 ? 2 : 1
                let cellW = g.size.width / CGFloat(cols)
                let cellH = g.size.height / CGFloat(rows)
                let ring = Swift.min(cellW - 10, cellH - 20, 96)
                VStack(spacing: 0) {
                    ForEach(0..<rows, id: \.self) { r in
                        HStack(spacing: 0) {
                            ForEach(0..<cols, id: \.self) { c in
                                let i = r * cols + c
                                Group {
                                    if i < main.count {
                                        RingCell(ai: main[i], now: entry.date, ring: ring)
                                    } else {
                                        Color.clear
                                    }
                                }
                                .frame(width: cellW, height: cellH)
                            }
                        }
                    }
                }
            }
        }
    }
}

/// Medium: the main AIs in a row with the window that runs out first, and the time of the numbers.
struct MediumRings: View {
    let entry: RingsEntry

    var body: some View {
        if entry.main.isEmpty {
            EmptyWidget(entry: entry)
        } else {
            VStack(spacing: 6) {
                HStack(spacing: 0) {
                    ForEach(entry.main) { ai in
                        RingCell(ai: ai, now: entry.date, ring: 58, window: true)
                            .frame(maxWidth: .infinity)
                    }
                }
                .frame(maxHeight: .infinity)
                UpdatedFooter(entry: entry)
            }
        }
    }
}

/// One window of one AI in the large widget.
struct MeterItem: Identifiable {
    let ai: Provider
    let meter: Meter
    var id: String { ai.id + "/" + meter.key }
}

/// Large: the rings, then every window of the main AIs with a live countdown to its reset.
struct LargeRings: View {
    let entry: RingsEntry

    private var items: [MeterItem] {
        let all = entry.main.flatMap { ai in
            ai.meters.filter { $0.remainingAt(entry.date) != nil }.map { MeterItem(ai: ai, meter: $0) }
        }
        return Array(all.prefix(6))
    }

    var body: some View {
        if entry.main.isEmpty {
            EmptyWidget(entry: entry)
        } else {
            VStack(spacing: 10) {
                HStack(spacing: 0) {
                    ForEach(entry.main) { ai in
                        RingCell(ai: ai, now: entry.date, ring: 62, window: true)
                            .frame(maxWidth: .infinity)
                    }
                }
                Divider()
                VStack(spacing: 8) {
                    ForEach(items) { item in
                        MeterLine(item: item, now: entry.date)
                    }
                }
                Spacer(minLength: 0)
                UpdatedFooter(entry: entry)
            }
        }
    }
}

struct MeterLine: View {
    let item: MeterItem
    let now: Date

    var body: some View {
        let left = item.meter.remainingAt(now)
        HStack(spacing: 8) {
            Ring(fraction: left.map { $0 / 100 }, color: .level(left), lineWidth: 3)
                .frame(width: 16, height: 16)
            Text(verbatim: item.ai.name + " · " + Fmt.window(item.meter))
                .font(.system(size: 12, weight: .medium))
                .lineLimit(1)
            Spacer(minLength: 4)
            if let at = item.meter.resetsAt, at > now {
                HStack(spacing: 2) {
                    Image(systemName: "arrow.clockwise")
                        .font(.system(size: 8, weight: .semibold))
                    Text(at, style: .relative)
                        .monospacedDigit()
                }
                .font(.system(size: 11))
                .foregroundStyle(.secondary)
                .lineLimit(1)
            }
            PercentText(left: left, approx: item.meter.estimated && !item.meter.hasReset(now), size: 14)
                .frame(minWidth: 40, alignment: .trailing)
        }
    }
}

/// "Updated 14:30", or in red "Numbers from 2 h ago" once they are older than half an hour.
struct UpdatedFooter: View {
    let entry: RingsEntry

    var body: some View {
        if let at = entry.updatedAt {
            let old = entry.date.timeIntervalSince(at) > 30 * 60
            Text(verbatim: old ? L("data_from", Fmt.ago(at, now: entry.date)) : L("updated_at", Fmt.clock(at, now: entry.date)))
                .font(.system(size: 10))
                .foregroundStyle(old ? Color.red : Color.secondary)
                .lineLimit(1)
        }
    }
}

/// Not paired yet, or no numbers yet.
struct EmptyWidget: View {
    let entry: RingsEntry

    var body: some View {
        VStack(spacing: 8) {
            PetView(fill: .petGreen)
                .frame(width: 40)
            Text(verbatim: L(entry.paired ? "no_data_yet" : "widget_not_paired"))
                .font(.system(size: 12, weight: .medium))
                .multilineTextAlignment(.center)
                .foregroundStyle(.secondary)
        }
    }
}

// MARK: - Lock screen

/// Circular: the main AI that runs out first.
struct CircularRing: View {
    let entry: RingsEntry

    var body: some View {
        ZStack {
            AccessoryWidgetBackground()
            if let ai = MainAis.tightest(entry.main, now: entry.date) {
                Ring(fraction: ai.ring(entry.date).fraction, color: .white, lineWidth: 5) {
                    VStack(spacing: -1) {
                        PercentText(left: ai.remainingAt(entry.date), unlimited: ai.endless, size: 15)
                        Text(verbatim: ai.name)
                            .font(.system(size: 8, weight: .semibold))
                            .lineLimit(1)
                            .minimumScaleFactor(0.6)
                    }
                    .padding(.horizontal, 5)
                }
                .padding(2)
            } else {
                Text(verbatim: "–")
            }
        }
    }
}

/// Rectangular: up to three main AIs as small rings.
struct RectangularRings: View {
    let entry: RingsEntry

    var body: some View {
        HStack(spacing: 6) {
            ForEach(Array(entry.main.prefix(3))) { ai in
                VStack(spacing: 2) {
                    Ring(fraction: ai.ring(entry.date).fraction, color: .white, lineWidth: 4) {
                        PercentText(left: ai.remainingAt(entry.date), unlimited: ai.endless, size: 11)
                            .padding(.horizontal, 3)
                    }
                    .frame(width: 40, height: 40)
                    Text(verbatim: ai.name)
                        .font(.system(size: 9, weight: .semibold))
                        .lineLimit(1)
                }
                .frame(maxWidth: .infinity)
            }
        }
    }
}

/// One line above the clock: "Claude 66% · Codex 77% · …".
struct InlineText: View {
    let entry: RingsEntry

    var body: some View {
        let parts = entry.main.prefix(3).map { ai in ai.name + " " + (ai.remainingAt(entry.date).map(Fmt.percent) ?? "–") }
        Text(verbatim: parts.isEmpty ? "SentriPet" : parts.joined(separator: " · "))
    }
}
