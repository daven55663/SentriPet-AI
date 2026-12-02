import Foundation
import SentriPetKit

/// A text in the phone's language (Localizable.xcstrings).
func L(_ key: String) -> String { NSLocalizedString(key, comment: "") }

/// A text with values (`%1$@`, `%2$@` in the catalog).
func L(_ key: String, _ args: String...) -> String {
    String(format: L(key), arguments: args.map { $0 as NSString })
}

/// Texts for the app and the widgets, in the phone's language (the snapshot's labels are in the computer's).
enum Fmt {
    static func percent(_ v: Double) -> String { "\(Int(v.rounded()))%" }

    /// "2h 13m", "45m", "3d 4h" — how long until a reset.
    static func duration(_ seconds: TimeInterval) -> String {
        let minutes = Swift.max(0, Int(((seconds + 59.999) / 60).rounded(.down)))
        let d = minutes / 1440
        let h = (minutes % 1440) / 60
        let m = minutes % 60
        if d > 0 { return L("duration_dh", String(d), String(h)) }
        if h > 0 { return L("duration_hm", String(h), String(m)) }
        return L("duration_m", String(m))
    }

    /// The time of day within 20 hours, otherwise with the weekday.
    static func clock(_ at: Date, now: Date) -> String {
        if abs(at.timeIntervalSince(now)) < 20 * 3600 { return at.formatted(date: .omitted, time: .shortened) }
        return at.formatted(.dateTime.weekday(.abbreviated).hour().minute())
    }

    /// "3 min. ago", or "just now" (the computer's clock may run a little ahead of the phone's).
    static func ago(_ then: Date, now: Date) -> String {
        if now.timeIntervalSince(then) < 60 { return L("just_now") }
        let f = RelativeDateTimeFormatter()
        f.unitsStyle = .short
        return f.localizedString(for: then, relativeTo: now)
    }

    /// The window's name in the phone's language when it is a common one; otherwise the computer's label.
    static func window(_ m: Meter) -> String {
        switch m.windowMinutes {
        case 300: return L("window_5h")
        case 1440: return L("window_day")
        case 10080: return L("window_week")
        case let w? where (40320...44640).contains(w): return L("window_month")
        default: return m.label
        }
    }

    /// "Resets 14:30 · in 2h 13m", or "Reset — full again" once the time has passed.
    static func reset(_ m: Meter, now: Date) -> String? {
        if m.hasReset(now) { return L("has_reset") }
        guard let at = m.resetsAt else { return nil }
        return L("resets_at", clock(at, now: now), duration(at.timeIntervalSince(now)))
    }

    static func problem(_ p: Problem) -> String {
        switch p {
        case .noAddress: return L("problem_no_address")
        case .unreachable: return L("problem_unreachable")
        case .unauthorized, .unreadable: return L("problem_unauthorized")
        case .notReady: return L("problem_not_ready")
        case .remoteExpired: return L("problem_remote_expired")
        case .relayEmpty: return L("problem_relay_empty")
        case .relayUnreachable: return L("problem_relay_unreachable")
        }
    }

    /// "Wed, Dec 16": the day away from home ends.
    static func date(_ d: Date) -> String { d.formatted(.dateTime.weekday(.abbreviated).month(.abbreviated).day()) }

    static func event(_ e: AgentEvent, name: String) -> String {
        switch e.kind {
        case "waiting": return L("event_waiting", name)
        case "permission": return L("event_permission", name)
        default: return L("event_done", name)
        }
    }

    /// The AI's window that runs out first, by name ("5 hours"), or what else describes it.
    static func mainLine(_ ai: Provider, now: Date) -> String {
        if let m = ai.tightest(now) { return window(m) }
        return ai.endless ? L("no_limit") : L("no_data")
    }
}
