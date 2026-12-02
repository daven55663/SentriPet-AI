import SentriPetKit
import SwiftUI

/// The usage: the main AIs' rings, every AI's windows, what happened lately, and the actions.
struct UsageView: View {
    @EnvironmentObject private var model: AppModel
    @State private var confirmUnpair = false

    var body: some View {
        let now = model.now
        let snapshot = model.view.snapshot
        NavigationStack {
            ScrollViewReader { proxy in
                List {
                    if let snapshot {
                        Section {
                            MainRingsRow(main: MainAis.pick(snapshot.providers, chosen: model.chosen, now: now), now: now)
                        } header: {
                            VStack(alignment: .leading, spacing: 14) {
                                StatusLine()
                                HStack(alignment: .firstTextBaseline) {
                                    Text(verbatim: L("main_title"))
                                        .font(.title2.bold())
                                        .foregroundStyle(Color.primary)
                                    Spacer()
                                    Button(L("edit")) { model.picking = true }
                                        .font(.body)
                                }
                            }
                            .textCase(nil)
                            .padding(.bottom, 4)
                        }
                    } else {
                        Section {
                            Text(verbatim: L("no_data_yet")).foregroundStyle(.secondary)
                        } header: {
                            StatusLine().textCase(nil)
                        }
                    }
                    if let problem = model.view.currentProblem {
                        Section {
                            Label {
                                Text(verbatim: Fmt.problem(problem))
                            } icon: {
                                Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.red)
                            }
                        }
                    }
                    if let snapshot {
                        ForEach(Array(snapshot.providers.enumerated()), id: \.element.id) { index, ai in
                            ProviderSection(ai: ai, now: now, title: index == 0 ? L("details_title") : nil)
                                .id(index == 0 ? "details" : ai.id)
                        }
                        RecentSection(snapshot: snapshot, now: now)
                    }
                    if let remote = model.view.remote {
                        AwaySection(remote: remote, now: now).id("away")
                    }
                    Section {
                        Button {
                            Task { await model.refresh() }
                        } label: {
                            Text(verbatim: L(model.busy ? "refreshing" : "refresh"))
                        }
                        .disabled(model.busy)
                        Button(role: .destructive) {
                            confirmUnpair = true
                        } label: {
                            Text(verbatim: L("unpair"))
                        }
                    } footer: {
                        Text(verbatim: L("add_widget_hint"))
                    }
                }
                .listStyle(.insetGrouped)
                .navigationTitle(Text(verbatim: "SentriPet"))
                .refreshable { await model.refresh() }
                .onChange(of: model.scrollToDetails) { _, go in
                    if go { withAnimation { proxy.scrollTo("details", anchor: .top) } }
                }
                .onChange(of: model.scrollToAway) { _, go in
                    if go { withAnimation { proxy.scrollTo("away", anchor: .top) } }
                }
            }
        }
        .sheet(isPresented: $model.picking) {
            if let snapshot {
                PickSheet(providers: snapshot.providers,
                          ids: MainAis.pick(snapshot.providers, chosen: model.chosen, now: now).map(\.id)) { ids in
                    model.choose(ids)
                }
            }
        }
        .alert(Text(verbatim: L("unpair_title", model.view.computer ?? L("your_computer"))), isPresented: $confirmUnpair) {
            Button(L("unpair"), role: .destructive) { model.unpair() }
            Button(L("cancel"), role: .cancel) {}
        } message: {
            Text(verbatim: L("unpair_body"))
        }
    }
}

/// "Paired with Desk PC · Updated 2 min. ago"
private struct StatusLine: View {
    @EnvironmentObject private var model: AppModel

    var body: some View {
        let computer = L("paired_with", model.view.computer ?? L("your_computer"))
        let updated = model.view.snapshot.map { L("updated", Fmt.ago($0.updatedAt, now: model.now)) } ?? L("no_data_yet")
        let via = model.view.snapshot != nil && model.view.from == RelayClient.from ? " · " + L("via_relay") : ""
        Text(verbatim: computer + " · " + updated + via)
            .font(.subheadline)
            .foregroundStyle(.secondary)
    }
}

/// The main AIs side by side: rings that fill up when they appear and move when the numbers change.
private struct MainRingsRow: View {
    let main: [Provider]
    let now: Date
    @State private var shown = false

    var body: some View {
        if main.isEmpty {
            Text(verbatim: L("no_data_yet"))
                .foregroundStyle(.secondary)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 20)
        } else {
            HStack(alignment: .top, spacing: 0) {
                ForEach(main) { ai in
                    let r = ai.ring(now)
                    let m = ai.tightest(now)
                    VStack(spacing: 8) {
                        Ring(fraction: shown ? r.fraction : 0, color: r.color, lineWidth: 8) {
                            PercentText(left: ai.remainingAt(now), approx: m.map { $0.estimated && !$0.hasReset(now) } ?? false,
                                        unlimited: ai.endless, size: 19)
                                .padding(.horizontal, 10)
                        }
                        .frame(width: 70, height: 70)
                        .animation(.easeOut(duration: 0.9), value: shown)
                        .animation(.easeOut(duration: 0.6), value: r.fraction)
                        VStack(spacing: 1) {
                            Text(verbatim: ai.name)
                                .font(.footnote.weight(.semibold))
                                .lineLimit(1)
                            Text(verbatim: Fmt.mainLine(ai, now: now))
                                .font(.caption)
                                .foregroundStyle(.secondary)
                                .lineLimit(1)
                        }
                    }
                    .frame(maxWidth: .infinity)
                }
            }
            .padding(.vertical, 12)
            .onAppear { shown = true }
        }
    }
}

/// One AI: its pet, plan and every window with a small ring, the reset time and what is left.
private struct ProviderSection: View {
    let ai: Provider
    let now: Date
    let title: String?

    var body: some View {
        let meters = ai.meters.filter { $0.remainingAt(now) != nil }
        Section {
            HStack(spacing: 12) {
                Avatar(ai: ai, size: 32)
                VStack(alignment: .leading, spacing: 1) {
                    Text(verbatim: ai.name).font(.headline)
                    if !subtitle.isEmpty {
                        Text(verbatim: subtitle).font(.footnote).foregroundStyle(.secondary)
                    }
                }
            }
            .padding(.vertical, 2)
            if !ai.hasData || meters.isEmpty {
                Text(verbatim: L(ai.endless ? "no_limit" : "no_data")).foregroundStyle(.secondary)
            } else {
                ForEach(meters) { m in
                    MeterRow(meter: m, now: now)
                }
            }
            if let credits = ai.resetCredits, credits > 0 {
                Text(verbatim: L("credits", String(credits))).foregroundStyle(.secondary)
            }
        } header: {
            if let title {
                Text(verbatim: title)
                    .font(.title2.bold())
                    .foregroundStyle(Color.primary)
                    .textCase(nil)
                    .padding(.top, 8)
                    .padding(.bottom, 4)
            }
        }
    }

    private var subtitle: String {
        var parts: [String] = []
        if let plan = ai.plan { parts.append(plan) }
        if ai.stale, let at = ai.observedAt { parts.append(L("data_from", Fmt.ago(at, now: now))) }
        return parts.joined(separator: " · ")
    }
}

private struct MeterRow: View {
    let meter: Meter
    let now: Date

    var body: some View {
        let left = meter.remainingAt(now)
        HStack(spacing: 14) {
            Ring(fraction: left.map { $0 / 100 }, color: .level(left), lineWidth: 5)
                .frame(width: 34, height: 34)
            VStack(alignment: .leading, spacing: 2) {
                Text(verbatim: Fmt.window(meter))
                if let reset = Fmt.reset(meter, now: now) {
                    Text(verbatim: reset).font(.footnote).foregroundStyle(.secondary)
                }
            }
            Spacer(minLength: 8)
            VStack(alignment: .trailing, spacing: 1) {
                PercentText(left: left, approx: meter.estimated && !meter.hasReset(now), size: 22)
                if let value = meter.value {
                    Text(verbatim: value).font(.caption).foregroundStyle(.secondary)
                }
            }
        }
        .padding(.vertical, 2)
    }
}

/// Away from home: until when the remote pass works (or that it ended) and the switch for notifications.
private struct AwaySection: View {
    @EnvironmentObject private var model: AppModel
    let remote: RemoteState
    let now: Date

    var body: some View {
        let valid = remote.valid(now)
        Section {
            VStack(alignment: .leading, spacing: 3) {
                Text(verbatim: valid ? L("away_until", Fmt.date(remote.expiresAt)) : L("away_expired"))
                    .foregroundStyle(!valid ? Color.red : remote.endingSoon(now) ? Color.orange : Color.primary)
                Text(verbatim: L(valid ? "away_renew" : "away_expired_hint"))
                    .font(.footnote)
                    .foregroundStyle(.secondary)
            }
            .padding(.vertical, 2)
            Toggle(isOn: Binding(get: { model.notify }, set: { on in Task { await model.setNotify(on) } })) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(verbatim: L("notify_title"))
                    Text(verbatim: L(hint))
                        .font(.footnote)
                        .foregroundStyle(.secondary)
                }
            }
            .tint(.green)
            .padding(.vertical, 2)
        } header: {
            Text(verbatim: L("away_title"))
                .font(.title2.bold())
                .foregroundStyle(Color.primary)
                .textCase(nil)
                .padding(.top, 8)
                .padding(.bottom, 4)
        }
    }

    private var hint: String {
        let store = RemoteStore()
        if model.notify && !model.notifyAllowed { return "notify_denied" }
        if store.pushUnavailable { return "notify_hint_reminder" }
        if store.pushRefused == remote.relay { return "notify_hint_refused" }
        return "notify_hint"
    }
}

/// Done / waiting in the last hour.
private struct RecentSection: View {
    let snapshot: Snapshot
    let now: Date

    var body: some View {
        let recent = snapshot.events.filter { now.timeIntervalSince($0.at) < 3600 }
        if !recent.isEmpty {
            Section {
                ForEach(Array(recent.enumerated()), id: \.offset) { _, e in
                    HStack {
                        let name = snapshot.providers.first(where: { $0.id == e.provider })?.name ?? e.provider
                        Text(verbatim: Fmt.event(e, name: name))
                        Spacer(minLength: 12)
                        Text(verbatim: Fmt.ago(e.at, now: now)).foregroundStyle(.secondary)
                    }
                }
            } header: {
                Text(verbatim: L("recent"))
                    .font(.title2.bold())
                    .foregroundStyle(Color.primary)
                    .textCase(nil)
                    .padding(.top, 8)
                    .padding(.bottom, 4)
            }
        }
    }
}

/// Choose the AIs shown at the top and in the widgets (up to four).
private struct PickSheet: View {
    let providers: [Provider]
    @State var ids: [String]
    let onChange: ([String]) -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            List {
                Section {
                    ForEach(providers) { ai in
                        let on = ids.contains(ai.id)
                        Button {
                            // one stays chosen: none would show the first four again while nothing is ticked here
                            if on && ids.count == 1 { return }
                            ids = on ? ids.filter { $0 != ai.id } : providers.map(\.id).filter { ids.contains($0) || $0 == ai.id }
                            onChange(ids)
                        } label: {
                            HStack(spacing: 14) {
                                Avatar(ai: ai, size: 30)
                                Text(verbatim: ai.name).foregroundStyle(Color.primary)
                                Spacer()
                                if on {
                                    Image(systemName: "checkmark")
                                        .font(.body.weight(.semibold))
                                        .foregroundStyle(.tint)
                                }
                            }
                        }
                        .disabled(!on && ids.count >= MainAis.max)
                    }
                } footer: {
                    Text(verbatim: L("pick_hint", String(MainAis.max)))
                }
            }
            .listStyle(.insetGrouped)
            .navigationTitle(Text(verbatim: L("pick_title")))
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button(L("done")) { dismiss() }
                }
            }
        }
        .presentationDetents([.medium, .large])
    }
}
