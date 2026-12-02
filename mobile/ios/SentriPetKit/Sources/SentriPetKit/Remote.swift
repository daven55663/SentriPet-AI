import Foundation

// "Away from home" (docs/phone-sync.md): the computer hands the phone a remote pass inside the snapshot it serves on the
// same Wi-Fi; with it the phone reads the sealed copy the computer leaves on the relay. Every fetch on the same Wi-Fi
// renews the pass for 14 days; after that the relay forgets it and the phone has to be home once.

/// The relay's address without a trailing slash: https, or plain http only on this device (tests). Else nil.
public enum RelayAddress {
    public static func normalize(_ url: String) -> String? {
        var text = url.trimmingCharacters(in: .whitespacesAndNewlines)
        while text.hasSuffix("/") { text.removeLast() }
        guard let c = URLComponents(string: text), let scheme = c.scheme?.lowercased(), let host = c.host, !host.isEmpty
        else { return nil }
        if c.query != nil || c.fragment != nil || c.user != nil || c.password != nil { return nil }
        switch scheme {
        case "https": return text
        case "http": return ["127.0.0.1", "localhost", "::1", "[::1]"].contains(host) ? text : nil
        default: return nil
        }
    }
}

/// The snapshot's `remote`: the pass (32 bytes), the relay's address and how many days the pass lasts from now.
public struct RemoteInfo {
    public let pass: Data
    public let relay: String
    public let days: Int

    public init(pass: Data, relay: String, days: Int) {
        self.pass = pass
        self.relay = relay
        self.days = days
    }

    /// Nil when something is missing or not acceptable (another length, a relay that is not https).
    public static func parse(_ o: [String: Any]) -> RemoteInfo? {
        guard let p = Json.string(o["pass"]), let pass = PhoneCrypto.fromB64url(p), pass.count == 32,
              let r = Json.string(o["relay"]), let relay = RelayAddress.normalize(r) else { return nil }
        let days = Swift.min(14, Swift.max(1, Json.int(o["days"]) ?? 14))
        return RemoteInfo(pass: pass, relay: relay, days: days)
    }
}

/// The pass the phone holds (nil once it expired or was refused), the relay and when the pass runs out.
public struct RemoteState {
    public static let day: TimeInterval = 86_400

    public let pass: Data?
    public let relay: String
    public let expiresAt: Date

    public init(pass: Data?, relay: String, expiresAt: Date) {
        self.pass = pass
        self.relay = relay
        self.expiresAt = expiresAt
    }

    public var keys: RemoteKeys? { pass.map { RemoteKeys(pass: $0) } }

    public func valid(_ now: Date) -> Bool { pass != nil && now < expiresAt }

    /// Less than two days left: the app says so and reminds once.
    public func endingSoon(_ now: Date) -> Bool { valid(now) && expiresAt.timeIntervalSince(now) < 2 * Self.day }
}

/// Why the last attempt brought no snapshot. The last three come from the relay (away from home).
public enum Problem: String {
    case noAddress, unreachable, unauthorized, notReady, unreadable, remoteExpired, relayEmpty, relayUnreachable

    /// What to tell the user when neither way brought a snapshot: a new key on the computer first; then what the relay
    /// said (unless it was just unreachable and the computer said more); an expired pass when away from the Wi-Fi.
    public static func choose(lan: Problem?, relay: Problem?, remoteExpired: Bool, local: Bool) -> Problem {
        if lan == .unauthorized { return .unauthorized }
        if let relay {
            if relay != .relayUnreachable || lan == nil { return relay }
            return lan!
        }
        if remoteExpired && !local { return .remoteExpired }
        return lan ?? .unreachable
    }
}

/// A notification from the relay: `sp` (base64url) is sealed with the relay key; the phone writes the text itself.
public enum RemoteNotice {
    public static func open(_ sp: String, key: Data) -> (event: AgentEvent, name: String)? {
        guard let envelope = PhoneCrypto.fromB64url(sp), let plain = PhoneCrypto.open(key: key, envelope: envelope),
              let o = (try? JSONSerialization.jsonObject(with: plain)) as? [String: Any],
              let event = AgentEvent.parse(o) else { return nil }
        let name = Json.string(o["name"]).flatMap { $0.isEmpty ? nil : $0 } ?? event.provider
        return (event, name)
    }
}

extension Snapshot {
    /// The snapshot as the app keeps it in its files: without `remote` (the pass stays in the Keychain).
    public static func withoutPass(_ data: Data) -> Data {
        guard var o = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any], o["remote"] != nil else { return data }
        o.removeValue(forKey: "remote")
        return (try? JSONSerialization.data(withJSONObject: o)) ?? data
    }
}
