import Foundation
import Network
import SentriPetKit
import WidgetKit

enum FetchResult {
    case ok(Snapshot, Data, String)
    case failed(Problem)
    /// The app stopped asking (it went to the background, or the request was started again): says nothing about the computer.
    case cancelled
}

/// Asks the computer on the LAN for the sealed snapshot (`GET /sentripet/v1/snapshot` with the token) and opens it.
enum SyncClient {
    private static let maxBody = 1 << 20

    private static let session: URLSession = {
        let c = URLSessionConfiguration.ephemeral
        c.timeoutIntervalForRequest = 4
        c.timeoutIntervalForResource = 8
        c.waitsForConnectivity = false
        c.requestCachePolicy = .reloadIgnoringLocalCacheData
        return URLSession(configuration: c)
    }()

    /// [budget]: seconds for all the addresses together (a widget only has a little time). [quick]: the relay is there
    /// to fall back on, so an address that does not answer is given up on sooner.
    static func fetch(_ pairing: Pairing, budget: TimeInterval = 60, quick: Bool = false) async -> FetchResult {
        if pairing.lan.isEmpty { return .failed(.noAddress) }
        let deadline = Date().addingTimeInterval(budget)
        let key = PhoneCrypto.key(pairing.secret)
        let token = PhoneCrypto.token(pairing.secret)
        var last = Problem.unreachable
        var tried = Set<String>()
        for address in pairing.lan {
            let left = deadline.timeIntervalSinceNow
            if left < 1 { break }
            guard tried.insert(address).inserted, let url = URL(string: "http://\(address)/sentripet/v1/snapshot") else { continue }
            var request = URLRequest(url: url, timeoutInterval: min(quick ? 2 : 4, left))
            request.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
            do {
                let (data, response) = try await session.data(for: request)
                switch (response as? HTTPURLResponse)?.statusCode ?? 0 {
                case 200:
                    if data.count <= maxBody, let plain = PhoneCrypto.open(key: key, envelope: data),
                       let snapshot = Snapshot.parse(plain) {
                        return .ok(snapshot, plain, address)
                    }
                    last = .unreadable
                case 401:
                    last = .unauthorized
                case 503:
                    if last == .unreachable { last = .notReady }
                default:
                    break
                }
            } catch {
                if Task.isCancelled || (error as? URLError)?.code == .cancelled { return .cancelled }
                // not reachable at this address; try the next one
            }
        }
        return .failed(last)
    }
}

/// The phone's requests to the relay (docs/phone-sync.md, "Relay requests").
enum RelayClient {
    /// What `FetchResult.ok` says for a snapshot that came through the relay.
    static let from = "relay"
    static let kinds = ["done", "waiting", "permission"]
    private static let maxBody = 128 * 1024

    private static let session: URLSession = {
        let c = URLSessionConfiguration.ephemeral
        c.timeoutIntervalForRequest = 8
        c.timeoutIntervalForResource = 12
        c.waitsForConnectivity = false
        c.requestCachePolicy = .reloadIgnoringLocalCacheData
        return URLSession(configuration: c)
    }()

    private static func request(_ remote: RemoteState, _ path: String, method: String, timeout: TimeInterval = 8) -> URLRequest? {
        guard let keys = remote.keys, let url = URL(string: remote.relay + "/v1/c/" + keys.channel + path) else { return nil }
        var r = URLRequest(url: url, timeoutInterval: timeout)
        r.httpMethod = method
        r.setValue("Bearer " + keys.read, forHTTPHeaderField: "Authorization")
        return r
    }

    /// The relay's copy of the snapshot, opened with the relay key.
    static func fetch(_ remote: RemoteState, timeout: TimeInterval = 8) async -> FetchResult {
        guard let keys = remote.keys, let request = request(remote, "/snapshot", method: "GET", timeout: timeout) else {
            return .failed(.remoteExpired)
        }
        do {
            let (data, response) = try await session.data(for: request)
            switch (response as? HTTPURLResponse)?.statusCode ?? 0 {
            case 200:
                if data.count <= maxBody, let plain = PhoneCrypto.open(key: keys.key, envelope: data),
                   let snapshot = Snapshot.parse(plain) {
                    return .ok(snapshot, plain, from)
                }
                return .failed(.unreadable)
            case 404: return .failed(.relayEmpty)
            case 401, 410: return .failed(.remoteExpired)
            default: return .failed(.relayUnreachable)
            }
        } catch {
            if Task.isCancelled || (error as? URLError)?.code == .cancelled { return .cancelled }
            return .failed(.relayUnreachable)
        }
    }

    /// Asks the relay to pass notifications on to this phone's push token: the HTTP status (204, 501…), or -1.
    static func register(_ remote: RemoteState, device: String, platform: String, token: String) async -> Int {
        guard var r = request(remote, "/devices/" + device, method: "PUT") else { return -1 }
        r.setValue("application/json", forHTTPHeaderField: "Content-Type")
        r.httpBody = try? JSONSerialization.data(withJSONObject: ["platform": platform, "token": token, "kinds": kinds] as [String: Any])
        return await status(r)
    }

    static func unregister(_ remote: RemoteState, device: String) async -> Int {
        guard let r = request(remote, "/devices/" + device, method: "DELETE") else { return -1 }
        return await status(r)
    }

    private static func status(_ r: URLRequest) async -> Int {
        guard let result = try? await session.data(for: r) else { return -1 }
        return (result.1 as? HTTPURLResponse)?.statusCode ?? -1
    }
}

/// Notifications away from home through Apple's push service: the relay sends the computer's sealed messages to this
/// iPhone's device token (the app's notification service extension opens them). Needs a build with the push
/// entitlement (a paid Apple Developer account); without it there is no token and nothing is registered.
enum Push {
    /// Development builds get their notifications from the APNs sandbox.
    static var platform: String {
        #if DEBUG
        return "apns-dev"
        #else
        return "apns"
        #endif
    }

    /// Makes the relay's list match the user's choice: registers this phone while notifications are on and the pass is
    /// valid (and there is a device token), takes it off otherwise.
    static func sync(allowed: Bool) async {
        let store = RemoteStore()
        let now = Date()
        guard let remote = store.load(), remote.valid(now) else {
            store.registered = nil
            return
        }
        guard store.notify, allowed, let token = store.pushToken else {
            if store.registered != nil { _ = await RelayClient.unregister(remote, device: store.deviceId) }
            store.registered = nil
            return
        }
        if store.pushRefused == remote.relay, now.timeIntervalSince(store.pushRefusedAt) < RemoteState.day { return }
        let key = remote.relay + "|" + (remote.keys?.channel ?? "") + "|" + token
        if store.registered == key { return }
        switch await RelayClient.register(remote, device: store.deviceId, platform: platform, token: token) {
        case 200, 204:
            store.registered = key
            if store.pushRefused != nil { store.pushRefused = nil }
        case 501:
            store.pushRefused = remote.relay
        default:
            break
        }
    }
}

enum Sync {
    /// Fetches now and keeps the result; the app also redraws the widgets (a widget fetching for itself does not).
    /// Nil when the phone is not paired. On the same Wi-Fi the computer answers directly (and renews the remote pass);
    /// on mobile data, or when it does not answer, the relay's copy is used while the pass is valid.
    @discardableResult
    static func refresh(reloadWidgets: Bool = true, budget: TimeInterval = 60) async -> FetchResult? {
        let store = PairingStore()
        guard let pairing = store.load() else { return nil }
        let remotes = RemoteStore()
        let state = SyncState()
        let start = Date()
        var remote = remotes.load()
        if let r = remote, r.pass != nil, !r.valid(start) {
            remotes.expire(at: start)
            remote = remotes.load()
        }
        let away = remote?.valid(start) == true
        let onlyCellular = await NetworkPath.onlyCellular()
        var lan: Problem? = nil
        // on mobile data the computer's LAN address cannot answer: straight to the relay
        if !(away && onlyCellular) {
            let r = await SyncClient.fetch(pairing, budget: away ? Swift.min(budget / 2, 8) : budget, quick: away)
            switch r {
            case .cancelled:
                return r
            case let .ok(snapshot, json, from):
                let now = Date()
                state.saved(Snapshot.withoutPass(json), from: from, at: now)
                if !snapshot.lan.isEmpty { store.updateLan(snapshot.lan) }
                if let info = snapshot.remote {
                    remotes.renew(info, at: now)
                } else if remote != nil {
                    remotes.clear()
                }
                if reloadWidgets { WidgetCenter.shared.reloadAllTimelines() }
                return r
            case let .failed(p):
                lan = p
            }
        }
        var relay: Problem? = nil
        if away, let remote {
            let left = budget - Date().timeIntervalSince(start)
            let r = await RelayClient.fetch(remote, timeout: Swift.max(2, Swift.min(8, left)))
            switch r {
            case .cancelled:
                return r
            case let .ok(_, json, from):
                state.saved(json, from: from, at: Date())
                if reloadWidgets { WidgetCenter.shared.reloadAllTimelines() }
                return r
            case let .failed(p):
                relay = p
            }
        }
        let now = Date()
        if relay == .remoteExpired { remotes.expire(at: now) }
        let problem = Problem.choose(lan: lan, relay: relay, remoteExpired: remote != nil && !away, local: !onlyCellular)
        state.failed(problem, at: now)
        if reloadWidgets { WidgetCenter.shared.reloadAllTimelines() }
        return .failed(problem)
    }
}

/// Whether the phone is only on mobile data right now (no Wi-Fi or Ethernet), as far as the system says within a moment.
enum NetworkPath {
    static func onlyCellular() async -> Bool {
        await withCheckedContinuation { (c: CheckedContinuation<Bool, Never>) in
            let monitor = NWPathMonitor()
            let queue = DispatchQueue(label: "io.github.daven55663.sentripet.path")
            let once = Once()
            monitor.pathUpdateHandler = { path in
                guard once.first() else { return }
                monitor.cancel()
                let cellular = path.usesInterfaceType(.cellular)
                let local = path.usesInterfaceType(.wifi) || path.usesInterfaceType(.wiredEthernet)
                c.resume(returning: cellular && !local)
            }
            monitor.start(queue: queue)
            queue.asyncAfter(deadline: .now() + 0.5) {
                guard once.first() else { return }
                monitor.cancel()
                c.resume(returning: false)
            }
        }
    }

    /// True the first time only (the path handler and the time-out both run on the monitor's queue).
    private final class Once {
        private var done = false
        func first() -> Bool {
            if done { return false }
            done = true
            return true
        }
    }
}
