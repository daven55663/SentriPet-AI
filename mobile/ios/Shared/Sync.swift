import Foundation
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

    /// [budget]: seconds for all the addresses together (a widget only has a little time).
    static func fetch(_ pairing: Pairing, budget: TimeInterval = 60) async -> FetchResult {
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
            var request = URLRequest(url: url, timeoutInterval: min(4, left))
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

enum Sync {
    /// Fetches now and keeps the result; the app also redraws the widgets (a widget fetching for itself does not).
    /// Nil when the phone is not paired.
    @discardableResult
    static func refresh(reloadWidgets: Bool = true, budget: TimeInterval = 60) async -> FetchResult? {
        let store = PairingStore()
        guard let pairing = store.load() else { return nil }
        let result = await SyncClient.fetch(pairing, budget: budget)
        let state = SyncState()
        let now = Date()
        switch result {
        case let .ok(snapshot, json, from):
            state.saved(json, from: from, at: now)
            if !snapshot.lan.isEmpty { store.updateLan(snapshot.lan) }
        case let .failed(problem):
            state.failed(problem, at: now)
        case .cancelled:
            return result
        }
        if reloadWidgets { WidgetCenter.shared.reloadAllTimelines() }
        return result
    }
}
