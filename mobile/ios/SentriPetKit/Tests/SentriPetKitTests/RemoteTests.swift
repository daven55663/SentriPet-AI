import Foundation
import XCTest
@testable import SentriPetKit

/// Away from home on the iPhone: the remote section of mobile/shared/test-vectors.json (the same values as the desktop,
/// the relay, Android and the Node check), the relay's address, the lease and which problem to show.
final class RemoteTests: XCTestCase {
    var v: [String: Any] { SharedVectorsTests.vectors }
    var remote: [String: Any] { v["remote"] as! [String: Any] }
    var pass: Data { PhoneCrypto.fromB64url(remote["pass"] as! String)! }
    var secret: Data { PhoneCrypto.fromB64url(v["secret"] as! String)! }

    func testDerivedValues() {
        XCTAssertEqual(pass.count, 32)
        let keys = RemoteKeys(pass: pass)
        XCTAssertEqual(keys.key.hex, remote["relayKey"] as? String)
        XCTAssertEqual(keys.channel, remote["relayChannel"] as? String)
        XCTAssertEqual(keys.read, remote["readToken"] as? String)
        XCTAssertEqual(keys.write, remote["writeToken"] as? String)
        XCTAssertEqual(keys.readHash, remote["readHash"] as? String)
        // the pairing secret and the pass give different keys
        XCTAssertNotEqual(keys.key, PhoneCrypto.key(secret))
    }

    func testSealedNotification() throws {
        let n = remote["notification"] as! [String: Any]
        let key = RemoteKeys(pass: pass).key
        let plain = Data((n["plaintext"] as! String).utf8)
        let envelope = n["envelope"] as! String
        XCTAssertEqual(PhoneCrypto.b64url(try PhoneCrypto.seal(key: key, plaintext: plain, nonce: Data(hex: n["nonce"] as! String)!)), envelope)
        let notice = RemoteNotice.open(envelope, key: key)
        XCTAssertEqual(notice?.event.provider, "claude")
        XCTAssertEqual(notice?.event.kind, "done")
        XCTAssertEqual(notice?.name, "Claude")
        XCTAssertEqual(notice?.event.seconds, 61)
        // the pairing key cannot open it; nor can garbage
        XCTAssertNil(RemoteNotice.open(envelope, key: PhoneCrypto.key(secret)))
        XCTAssertNil(RemoteNotice.open("not base64!", key: key))
    }

    func testSnapshotRemote() throws {
        let example = v["snapshotExample"] as! [String: Any]
        let data = try JSONSerialization.data(withJSONObject: example)
        let info = Snapshot.parse(data)?.remote
        XCTAssertEqual(info?.pass, pass)
        XCTAssertEqual(info?.relay, "https://relay.example.com")
        XCTAssertEqual(info?.days, 14)
        // the relay's copy has neither the pass nor the addresses
        var copy = example
        copy.removeValue(forKey: "remote")
        copy.removeValue(forKey: "lan")
        XCTAssertNil(Snapshot.parse(try JSONSerialization.data(withJSONObject: copy))?.remote)
        // not accepted: another length, a plain-http relay elsewhere, missing fields; days are kept within 1...14
        func edited(_ f: (inout [String: Any]) -> Void) throws -> RemoteInfo? {
            var o = example
            var r = o["remote"] as! [String: Any]
            f(&r)
            o["remote"] = r
            return Snapshot.parse(try JSONSerialization.data(withJSONObject: o))?.remote
        }
        XCTAssertNil(try edited { $0["pass"] = "AAAA" })
        XCTAssertNil(try edited { $0["relay"] = "http://relay.example.com" })
        XCTAssertNil(try edited { $0.removeValue(forKey: "relay") })
        XCTAssertEqual(try edited { $0["days"] = 400 }?.days, 14)
        // the snapshot the app keeps in its files leaves the pass out
        let kept = try JSONSerialization.jsonObject(with: Snapshot.withoutPass(data)) as! [String: Any]
        XCTAssertNil(kept["remote"])
        XCTAssertEqual(kept["updatedAt"] as? String, example["updatedAt"] as? String)
        XCTAssertNotNil(Snapshot.parse(Snapshot.withoutPass(data)))
    }

    func testRelayAddress() {
        XCTAssertEqual(RelayAddress.normalize("https://relay.example.com/"), "https://relay.example.com")
        XCTAssertEqual(RelayAddress.normalize(" https://example.com/sentripet "), "https://example.com/sentripet")
        XCTAssertEqual(RelayAddress.normalize("http://127.0.0.1:8787"), "http://127.0.0.1:8787")
        XCTAssertEqual(RelayAddress.normalize("http://localhost:8787"), "http://localhost:8787")
        XCTAssertNil(RelayAddress.normalize("http://192.168.1.20:8787"))
        XCTAssertNil(RelayAddress.normalize("ftp://relay.example.com"))
        XCTAssertNil(RelayAddress.normalize("https://relay.example.com/?x=1"))
        XCTAssertNil(RelayAddress.normalize("https://relay.example.com/#x"))
        XCTAssertNil(RelayAddress.normalize("https://user@relay.example.com"))
        XCTAssertNil(RelayAddress.normalize("relay.example.com"))
        XCTAssertNil(RelayAddress.normalize(""))
    }

    func testLease() {
        let now = Date(timeIntervalSince1970: 1_800_000_000)
        let r = RemoteState(pass: pass, relay: "https://relay.example.com", expiresAt: now.addingTimeInterval(3 * RemoteState.day))
        XCTAssertTrue(r.valid(now))
        XCTAssertFalse(r.endingSoon(now))
        XCTAssertTrue(r.endingSoon(now.addingTimeInterval(2 * RemoteState.day)))
        XCTAssertFalse(r.valid(now.addingTimeInterval(3 * RemoteState.day)))
        XCTAssertFalse(RemoteState(pass: nil, relay: "https://relay.example.com", expiresAt: now.addingTimeInterval(RemoteState.day)).valid(now))
    }

    func testWhichProblem() {
        XCTAssertEqual(Problem.choose(lan: .unauthorized, relay: .relayEmpty, remoteExpired: false, local: true), .unauthorized)
        XCTAssertEqual(Problem.choose(lan: nil, relay: .relayEmpty, remoteExpired: false, local: false), .relayEmpty)
        XCTAssertEqual(Problem.choose(lan: nil, relay: .relayUnreachable, remoteExpired: false, local: false), .relayUnreachable)
        XCTAssertEqual(Problem.choose(lan: .unreachable, relay: .remoteExpired, remoteExpired: false, local: true), .remoteExpired)
        XCTAssertEqual(Problem.choose(lan: .notReady, relay: .relayUnreachable, remoteExpired: false, local: true), .notReady)
        XCTAssertEqual(Problem.choose(lan: .unreachable, relay: nil, remoteExpired: true, local: false), .remoteExpired)
        XCTAssertEqual(Problem.choose(lan: .unreachable, relay: nil, remoteExpired: true, local: true), .unreachable)
        XCTAssertEqual(Problem.choose(lan: .noAddress, relay: nil, remoteExpired: false, local: false), .noAddress)
    }
}
