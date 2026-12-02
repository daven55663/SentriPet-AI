import Foundation
import Security
import SentriPetKit

/// What the app and the widgets share: a folder and preferences in the App Group, and the Keychain.
enum AppGroup {
    static let id = "group.io.github.daven55663.sentripet"

    /// The App Group's folder, or the app's own when the group is missing (a build without entitlements).
    static var folder: URL {
        let fm = FileManager.default
        if let url = fm.containerURL(forSecurityApplicationGroupIdentifier: id) { return url }
        let url = fm.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        try? fm.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }

    static var defaults: UserDefaults { UserDefaults(suiteName: id) ?? .standard }
}

/// The pairing secret and the remote pass in the Keychain: readable by the app and its extensions after the first
/// unlock, never in a backup or on another device. Shared through the App Group's keychain access group; without it,
/// the app's own.
enum SecretStore {
    private static let service = "io.github.daven55663.sentripet"
    static let pairing = "pairing-secret"
    static let remote = "remote-pass"

    private static func query(_ account: String, shared: Bool) -> [String: Any] {
        var q: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: service,
            kSecAttrAccount as String: account,
        ]
        if shared { q[kSecAttrAccessGroup as String] = AppGroup.id }
        return q
    }

    static func load(_ account: String = pairing) -> Data? {
        for shared in [true, false] {
            var q = query(account, shared: shared)
            q[kSecReturnData as String] = true
            q[kSecMatchLimit as String] = kSecMatchLimitOne
            var out: CFTypeRef?
            if SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let data = out as? Data { return data }
        }
        return nil
    }

    static func save(_ secret: Data, account: String = pairing) -> Bool {
        clear(account)
        for shared in [true, false] {
            var q = query(account, shared: shared)
            q[kSecValueData as String] = secret
            q[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
            if SecItemAdd(q as CFDictionary, nil) == errSecSuccess { return true }
        }
        return false
    }

    static func clear(_ account: String = pairing) {
        for shared in [true, false] { SecItemDelete(query(account, shared: shared) as CFDictionary) }
    }
}

/// The pairing with one computer. The Keychain keeps its secret even when the app is deleted, so a flag in the
/// preferences (deleted with the app) says whether the phone is paired.
struct PairingStore {
    private var d: UserDefaults { AppGroup.defaults }

    var isPaired: Bool { d.bool(forKey: "pairing.paired") }

    var name: String? { d.string(forKey: "pairing.name") }

    func load() -> Pairing? {
        guard isPaired, let secret = SecretStore.load() else { return nil }
        return Pairing(secret: secret, name: name, lan: d.stringArray(forKey: "pairing.lan") ?? [])
    }

    /// False when the Keychain did not take the secret (the phone then stays unpaired).
    func save(_ p: Pairing) -> Bool {
        guard SecretStore.save(p.secret) else { return false }
        d.set(p.name, forKey: "pairing.name")
        d.set(p.lan, forKey: "pairing.lan")
        d.set(true, forKey: "pairing.paired")
        return true
    }

    /// The computer told its current addresses (they come first; the old ones stay as a fallback).
    func updateLan(_ current: [String]) {
        let old = d.stringArray(forKey: "pairing.lan") ?? []
        var merged: [String] = []
        for a in current + old where !merged.contains(a) { merged.append(a) }
        merged = Array(merged.prefix(6))
        if merged != old { d.set(merged, forKey: "pairing.lan") }
    }

    func clear() {
        SecretStore.clear()
        for k in ["pairing.paired", "pairing.name", "pairing.lan"] { d.removeObject(forKey: k) }
    }
}

/// The remote pass (sealed in the Keychain like the pairing secret), the relay and when the pass runs out; also the
/// phone's id for the relay's push list, whether the user wants notifications, and what was last registered.
struct RemoteStore {
    private var d: UserDefaults { AppGroup.defaults }

    func load() -> RemoteState? {
        guard let relay = d.string(forKey: "remote.relay") else { return nil }
        let expires = d.object(forKey: "remote.expiresAt") as? Date ?? .distantPast
        return RemoteState(pass: SecretStore.load(SecretStore.remote), relay: relay, expiresAt: expires)
    }

    /// The phone got the snapshot on the same Wi-Fi with a pass in it: keep it for its days from now.
    func renew(_ info: RemoteInfo, at now: Date) {
        if SecretStore.load(SecretStore.remote) != info.pass { _ = SecretStore.save(info.pass, account: SecretStore.remote) }
        d.set(info.relay, forKey: "remote.relay")
        d.set(now.addingTimeInterval(TimeInterval(info.days) * RemoteState.day), forKey: "remote.expiresAt")
    }

    /// The pass ran out or the relay refused it: forget it, but remember that there was one (the app says it ended).
    func expire(at now: Date) {
        SecretStore.clear(SecretStore.remote)
        let until = Swift.min(d.object(forKey: "remote.expiresAt") as? Date ?? now, now)
        d.set(until, forKey: "remote.expiresAt")
        d.removeObject(forKey: "remote.registered")
    }

    /// "Away from home" is off on the computer: forget everything about it except the phone's own choices.
    func clear() {
        SecretStore.clear(SecretStore.remote)
        for k in ["remote.relay", "remote.expiresAt", "remote.registered", "remote.remindedFor", "remote.pushRefused", "remote.pushRefusedAt"] {
            d.removeObject(forKey: k)
        }
    }

    /// Unpaired: forget everything.
    func forgetAll() {
        clear()
        for k in ["remote.notify", "remote.device"] { d.removeObject(forKey: k) }
    }

    /// The phone's random id on the relay (16 bytes, hex), made once.
    var deviceId: String {
        if let id = d.string(forKey: "remote.device") { return id }
        var g = SystemRandomNumberGenerator()
        let id = Data((0..<16).map { _ in UInt8.random(in: 0...255, using: &g) }).hex
        d.set(id, forKey: "remote.device")
        return id
    }

    var notify: Bool {
        get { d.bool(forKey: "remote.notify") }
        nonmutating set { d.set(newValue, forKey: "remote.notify") }
    }

    /// "relay|channel|push token" of the last successful registration, so the phone registers only when it changes.
    var registered: String? {
        get { d.string(forKey: "remote.registered") }
        nonmutating set { d.set(newValue, forKey: "remote.registered") }
    }

    /// The relay that answered 501 (it has no credentials to send to this platform), and when; asked again a day later.
    var pushRefused: String? {
        get { d.string(forKey: "remote.pushRefused") }
        nonmutating set {
            d.set(newValue, forKey: "remote.pushRefused")
            d.set(Date(), forKey: "remote.pushRefusedAt")
        }
    }

    var pushRefusedAt: Date { d.object(forKey: "remote.pushRefusedAt") as? Date ?? .distantPast }

    /// The expiry the two-day reminder was scheduled for.
    var remindedFor: Date? {
        get { d.object(forKey: "remote.remindedFor") as? Date }
        nonmutating set { d.set(newValue, forKey: "remote.remindedFor") }
    }

    /// This iPhone's APNs device token (hex), and whether registering for remote notifications failed (no
    /// aps-environment entitlement: a build without a paid Apple Developer account).
    var pushToken: String? {
        get { d.string(forKey: "push.token") }
        nonmutating set { d.set(newValue, forKey: "push.token") }
    }

    var pushUnavailable: Bool {
        get { d.bool(forKey: "push.unavailable") }
        nonmutating set { d.set(newValue, forKey: "push.unavailable") }
    }
}

/// What the app and the widgets show: the newest snapshot, when it came and from where, and the last problem.
struct SyncView {
    var paired: Bool
    var computer: String?
    var snapshot: Snapshot?
    var fetchedAt: Date?
    var from: String?
    var problem: Problem?
    var problemAt: Date?
    /// Away from home: the pass (or that it ended) and the relay; nil while it is off on the computer.
    var remote: RemoteState? = nil

    /// The last problem, when it happened after the last snapshot came.
    var currentProblem: Problem? {
        guard let problem else { return nil }
        if let fetchedAt, let problemAt, problemAt <= fetchedAt { return nil }
        return problem
    }
}

/// The newest snapshot (plain JSON in the App Group's folder) and the state of the last attempt.
struct SyncState {
    private var d: UserDefaults { AppGroup.defaults }
    private var file: URL { AppGroup.folder.appendingPathComponent("snapshot.json") }

    func view() -> SyncView {
        let pairing = PairingStore()
        // the flag and the secret: a backup restored on a new phone brings the preferences and the snapshot back, but
        // not the secret (this device only) — without it the numbers would stay old for good, so pair again
        let paired = pairing.load() != nil
        let snapshot = paired ? (try? Data(contentsOf: file)).flatMap { Snapshot.parse($0) } : nil
        return SyncView(
            paired: paired,
            computer: pairing.name,
            snapshot: snapshot,
            fetchedAt: snapshot == nil ? nil : d.object(forKey: "sync.fetchedAt") as? Date,
            from: d.string(forKey: "sync.from"),
            problem: d.string(forKey: "sync.problem").flatMap { Problem(rawValue: $0) },
            problemAt: d.object(forKey: "sync.problemAt") as? Date,
            remote: paired ? RemoteStore().load() : nil)
    }

    func saved(_ json: Data, from: String, at now: Date) {
        try? json.write(to: file, options: [.atomic, .completeFileProtectionUntilFirstUserAuthentication])
        d.set(now, forKey: "sync.fetchedAt")
        d.set(from, forKey: "sync.from")
        d.removeObject(forKey: "sync.problem")
        d.removeObject(forKey: "sync.problemAt")
    }

    func failed(_ problem: Problem, at now: Date) {
        d.set(problem.rawValue, forKey: "sync.problem")
        d.set(now, forKey: "sync.problemAt")
    }

    func clear() {
        try? FileManager.default.removeItem(at: file)
        for k in ["sync.fetchedAt", "sync.from", "sync.problem", "sync.problemAt"] { d.removeObject(forKey: k) }
    }
}

/// The AIs the user chose for the rings (nil = never chose; then the first four with a number).
enum MainChoice {
    static func chosen() -> [String]? { AppGroup.defaults.stringArray(forKey: "main.chosen") }

    static func choose(_ ids: [String]) { AppGroup.defaults.set(Array(ids.prefix(MainAis.max)), forKey: "main.chosen") }

    static func forget() { AppGroup.defaults.removeObject(forKey: "main.chosen") }
}
