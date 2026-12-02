import Foundation

/// The usage snapshot (docs/phone-sync.md, format "sentripet-phone" version 1).
public struct Snapshot {
    public static let format = "sentripet-phone"

    public let version: Int
    public let appVersion: String?
    public let language: String?
    public let updatedAt: Date
    public let lan: [String]
    public let providers: [Provider]
    public let events: [AgentEvent]
    /// Only in the snapshot from the same Wi-Fi while "away from home" is on: the remote pass and the relay.
    public let remote: RemoteInfo?

    public init(version: Int = 1, appVersion: String?, language: String?, updatedAt: Date, lan: [String],
                providers: [Provider], events: [AgentEvent], remote: RemoteInfo? = nil) {
        self.version = version
        self.appVersion = appVersion
        self.language = language
        self.updatedAt = updatedAt
        self.lan = lan
        self.providers = providers
        self.events = events
        self.remote = remote
    }

    /// Nil when it is not a snapshot this app understands (another format, a newer major version, not JSON).
    public static func parse(_ data: Data) -> Snapshot? {
        guard let o = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              Json.string(o["format"]) == format, Json.int(o["version"]) == 1 else { return nil }
        return Snapshot(
            version: 1,
            appVersion: Json.string(o["appVersion"]),
            language: Json.string(o["language"]),
            updatedAt: Json.time(o["updatedAt"]) ?? Date(timeIntervalSince1970: 0),
            lan: Json.strings(o["lan"]),
            providers: Json.objects(o["providers"]).map(Provider.parse),
            events: Json.objects(o["events"]).compactMap(AgentEvent.parse),
            remote: (o["remote"] as? [String: Any]).flatMap(RemoteInfo.parse))
    }

    public static func parse(_ text: String) -> Snapshot? { parse(Data(text.utf8)) }
}

public struct Provider: Identifiable {
    public let id: String
    public let name: String
    /// 0xAARRGGBB
    public let color: UInt32
    public let plan: String?
    public let hasData: Bool
    public let active: Bool
    public let stale: Bool
    public let unlimited: Bool
    public let remaining: Double?
    public let mood: String
    public let observedAt: Date?
    public let meters: [Meter]
    public let resetCredits: Int?
    public let nextCreditExpiry: Date?

    public init(id: String, name: String, color: UInt32, plan: String? = nil, hasData: Bool = true, active: Bool = false,
                stale: Bool = false, unlimited: Bool = false, remaining: Double?, mood: String = "unknown",
                observedAt: Date? = nil, meters: [Meter] = [], resetCredits: Int? = nil, nextCreditExpiry: Date? = nil) {
        self.id = id
        self.name = name
        self.color = color
        self.plan = plan
        self.hasData = hasData
        self.active = active
        self.stale = stale
        self.unlimited = unlimited
        self.remaining = remaining
        self.mood = mood
        self.observedAt = observedAt
        self.meters = meters
        self.resetCredits = resetCredits
        self.nextCreditExpiry = nextCreditExpiry
    }

    /// Remaining % right now: a window whose reset time has passed counts as full again.
    public func remainingAt(_ now: Date) -> Double? {
        if !hasData || unlimited { return nil }
        let left = meters.compactMap { $0.remainingAt(now) }
        return left.min() ?? remaining
    }

    /// The limited window that runs out first right now (the one the rings show).
    public func tightest(_ now: Date) -> Meter? {
        meters.filter { $0.remainingAt(now) != nil }.min { $0.remainingAt(now)! < $1.remainingAt(now)! }
    }

    /// Has a quota without limit and numbers to show (a full ring with ∞).
    public var endless: Bool { unlimited && hasData }

    static func parse(_ o: [String: Any]) -> Provider {
        let credits = o["resetCredits"] as? [String: Any]
        return Provider(
            id: Json.string(o["id"]) ?? "",
            name: Json.string(o["name"]) ?? Json.string(o["id"]) ?? "?",
            color: parseColor(Json.string(o["color"])),
            plan: Json.string(o["plan"]),
            hasData: Json.bool(o["hasData"]),
            active: Json.bool(o["active"]),
            stale: Json.bool(o["stale"]),
            unlimited: Json.bool(o["unlimited"]),
            remaining: Json.number(o["remaining"]),
            mood: Json.string(o["mood"]) ?? "unknown",
            observedAt: Json.time(o["observedAt"]),
            meters: Json.objects(o["meters"]).map(Meter.parse),
            resetCredits: credits.flatMap { Json.int($0["available"]) },
            nextCreditExpiry: credits.flatMap { Json.time($0["nextExpiry"]) })
    }

    /// "#RRGGBB" as 0xAARRGGBB (grey when missing).
    public static func parseColor(_ hex: String?) -> UInt32 {
        guard var h = hex?.trimmingCharacters(in: .whitespaces) else { return 0xFF9C_A3AF }
        if h.hasPrefix("#") { h.removeFirst() }
        guard h.count == 6, let v = UInt32(h, radix: 16) else { return 0xFF9C_A3AF }
        return 0xFF00_0000 | v
    }
}

public struct Meter: Identifiable {
    public let key: String
    public let label: String
    public let shortLabel: String?
    public let windowMinutes: Int?
    public let unlimited: Bool
    public let remaining: Double?
    public let estimated: Bool
    public let resetsAt: Date?
    public let resetEstimated: Bool
    public let runsOutAt: Date?
    public let value: String?

    public var id: String { key }

    public init(key: String, label: String, shortLabel: String? = nil, windowMinutes: Int?, unlimited: Bool = false,
                remaining: Double?, estimated: Bool = false, resetsAt: Date?, resetEstimated: Bool = false,
                runsOutAt: Date? = nil, value: String? = nil) {
        self.key = key
        self.label = label
        self.shortLabel = shortLabel
        self.windowMinutes = windowMinutes
        self.unlimited = unlimited
        self.remaining = remaining
        self.estimated = estimated
        self.resetsAt = resetsAt
        self.resetEstimated = resetEstimated
        self.runsOutAt = runsOutAt
        self.value = value
    }

    public func hasReset(_ now: Date) -> Bool {
        guard let at = resetsAt else { return false }
        return at <= now
    }

    public func remainingAt(_ now: Date) -> Double? {
        if unlimited { return nil }
        guard let r = remaining else { return nil }
        return hasReset(now) ? 100 : r
    }

    static func parse(_ o: [String: Any]) -> Meter {
        Meter(
            key: Json.string(o["key"]) ?? "",
            label: Json.string(o["label"]) ?? "",
            shortLabel: Json.string(o["shortLabel"]),
            windowMinutes: Json.int(o["windowMinutes"]),
            unlimited: Json.bool(o["unlimited"]),
            remaining: Json.number(o["remaining"]),
            estimated: Json.bool(o["estimated"]),
            resetsAt: Json.time(o["resetsAt"]),
            resetEstimated: Json.bool(o["resetEstimated"]),
            runsOutAt: Json.time(o["runsOutAt"]),
            value: Json.string(o["value"]))
    }
}

/// Claude Code or Codex finished a turn (done) or waits for the user (waiting, permission).
public struct AgentEvent {
    public let provider: String
    public let kind: String
    public let at: Date
    public let seconds: Double?

    public init(provider: String, kind: String, at: Date, seconds: Double?) {
        self.provider = provider
        self.kind = kind
        self.at = at
        self.seconds = seconds
    }

    static func parse(_ o: [String: Any]) -> AgentEvent? {
        guard let at = Json.time(o["at"]) else { return nil }
        return AgentEvent(provider: Json.string(o["provider"]) ?? "", kind: Json.string(o["kind"]) ?? "", at: at,
                          seconds: Json.number(o["seconds"]))
    }
}

/// Null-safe reading of JSONSerialization's output (NSNull, numbers as NSNumber).
enum Json {
    static func string(_ v: Any?) -> String? { v as? String }

    static func number(_ v: Any?) -> Double? {
        guard let n = v as? NSNumber else { return nil }
        let d = n.doubleValue
        return d.isNaN ? nil : d
    }

    /// Nil for numbers outside Int's range (Int(Double) would stop the app).
    static func int(_ v: Any?) -> Int? { number(v).flatMap { Int(exactly: $0.rounded(.towardZero)) } }

    static func bool(_ v: Any?) -> Bool { (v as? Bool) ?? false }

    static func objects(_ v: Any?) -> [[String: Any]] { (v as? [Any])?.compactMap { $0 as? [String: Any] } ?? [] }

    static func strings(_ v: Any?) -> [String] { (v as? [Any])?.compactMap { $0 as? String } ?? [] }

    private static let plain: ISO8601DateFormatter = {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime]
        return f
    }()

    private static let fractional: ISO8601DateFormatter = {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f
    }()

    static func time(_ v: Any?) -> Date? {
        guard let s = v as? String else { return nil }
        return plain.date(from: s) ?? fractional.date(from: s)
    }
}
