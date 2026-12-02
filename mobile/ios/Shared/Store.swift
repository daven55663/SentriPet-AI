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

/// The pairing secret in the Keychain: readable by the app and its widgets after the first unlock, never in a backup
/// or on another device. Shared through the App Group's keychain access group; without it, the app's own.
enum SecretStore {
    private static let service = "io.github.daven55663.sentripet"
    private static let account = "pairing-secret"

    private static func query(shared: Bool) -> [String: Any] {
        var q: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: service,
            kSecAttrAccount as String: account,
        ]
        if shared { q[kSecAttrAccessGroup as String] = AppGroup.id }
        return q
    }

    static func load() -> Data? {
        for shared in [true, false] {
            var q = query(shared: shared)
            q[kSecReturnData as String] = true
            q[kSecMatchLimit as String] = kSecMatchLimitOne
            var out: CFTypeRef?
            if SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let data = out as? Data { return data }
        }
        return nil
    }

    static func save(_ secret: Data) -> Bool {
        clear()
        for shared in [true, false] {
            var q = query(shared: shared)
            q[kSecValueData as String] = secret
            q[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
            if SecItemAdd(q as CFDictionary, nil) == errSecSuccess { return true }
        }
        return false
    }

    static func clear() {
        for shared in [true, false] { SecItemDelete(query(shared: shared) as CFDictionary) }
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

/// Why the last attempt brought no snapshot.
enum Problem: String {
    case noAddress, unreachable, unauthorized, notReady, unreadable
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
            problemAt: d.object(forKey: "sync.problemAt") as? Date)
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
