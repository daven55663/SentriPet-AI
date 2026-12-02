import Foundation

/// The (up to) four AIs shown as rings at the top of the app and in the widgets. The user may choose them; otherwise
/// they are the first four with a number, in the desktop's order.
public enum MainAis {
    public static let max = 4

    /// The providers to show, in the snapshot's order. [chosen] is nil when the user never chose.
    public static func pick(_ providers: [Provider], chosen: [String]?, now: Date) -> [Provider] {
        if let chosen {
            let mine = providers.filter { chosen.contains($0.id) }
            if !mine.isEmpty { return Array(mine.prefix(max)) }
        }
        return Array(providers.filter { $0.hasData && $0.remainingAt(now) != nil }.prefix(max))
    }

    /// The one that runs out first (for the small lock-screen gauge).
    public static func tightest(_ main: [Provider], now: Date) -> Provider? {
        main.filter { $0.remainingAt(now) != nil }.min { $0.remainingAt(now)! < $1.remainingAt(now)! } ?? main.first
    }
}

/// How full a ring looks: green, orange below 30 %, red below 12 % (as on the desktop).
public enum Level: Equatable {
    case none, good, low, critical

    public static func of(_ left: Double?) -> Level {
        guard let left else { return .none }
        if left >= 30 { return .good }
        if left >= 12 { return .low }
        return .critical
    }
}
