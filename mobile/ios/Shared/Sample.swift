import Foundation
import SentriPetKit

extension Snapshot {
    /// Example numbers for the widget gallery (Claude, Codex, Copilot and Gemini, one of them running low).
    static func sample(now: Date) -> Snapshot {
        func meter(_ key: String, _ label: String, _ window: Int, _ left: Double, hours: Double, estimated: Bool = false,
                   value: String? = nil) -> Meter {
            Meter(key: key, label: label, windowMinutes: window, remaining: left, estimated: estimated,
                  resetsAt: now.addingTimeInterval(hours * 3600), value: value)
        }
        return Snapshot(appVersion: nil, language: nil, updatedAt: now, lan: [], providers: [
            Provider(id: "claude", name: "Claude", color: 0xFFD9_7757, plan: "Max 5x", remaining: 66, meters: [
                meter("five_hour", "5h", 300, 66, hours: 2.2, estimated: true),
                meter("seven_day", "Weekly", 10080, 82, hours: 33.5, estimated: true),
            ]),
            Provider(id: "codex", name: "Codex", color: 0xFF7B_83FF, plan: "Plus", remaining: 77, meters: [
                meter("codex:300", "5h", 300, 96, hours: 4.9),
                meter("codex:10080", "Weekly", 10080, 77, hours: 3.5),
            ]),
            Provider(id: "copilot", name: "Copilot", color: 0xFFB0_7CFF, plan: "Pro", remaining: 100, meters: [
                meter("premium_interactions", "Premium requests", 43200, 100, hours: 185, value: "200 / 200"),
            ]),
            Provider(id: "gemini", name: "Gemini", color: 0xFF4C_8DF6, remaining: 22, meters: [
                meter("daily", "Daily", 1440, 22, hours: 9),
            ]),
        ], events: [])
    }
}
