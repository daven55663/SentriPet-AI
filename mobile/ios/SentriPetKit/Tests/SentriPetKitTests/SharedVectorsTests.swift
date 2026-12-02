import Foundation
import XCTest
@testable import SentriPetKit

/// mobile/shared/test-vectors.json: the desktop (C#), the Node check (WebCrypto), Android (Kotlin) and this app must
/// all get the same results — keys, sealed messages, rejected messages, the pairing link and the example snapshot.
final class SharedVectorsTests: XCTestCase {
    /// mobile/shared/test-vectors.json, found from this file (mobile/ios/SentriPetKit/Tests/SentriPetKitTests/…).
    static let vectors: [String: Any] = {
        var url = URL(fileURLWithPath: #filePath)
        for _ in 0..<5 { url.deleteLastPathComponent() }
        url.appendPathComponent("shared/test-vectors.json")
        let data = try! Data(contentsOf: url)
        return try! JSONSerialization.jsonObject(with: data) as! [String: Any]
    }()

    var v: [String: Any] { Self.vectors }
    var secret: Data { PhoneCrypto.fromB64url(v["secret"] as! String)! }

    func testDerivedValues() {
        XCTAssertEqual(secret.count, 32)
        XCTAssertEqual(PhoneCrypto.key(secret).hex, v["key"] as? String)
        XCTAssertEqual(PhoneCrypto.channel(secret), v["channel"] as? String)
        XCTAssertEqual(PhoneCrypto.token(secret), v["token"] as? String)
    }

    func testSealedMessages() throws {
        let key = PhoneCrypto.key(secret)
        let list = v["sealed"] as! [[String: Any]]
        XCTAssertGreaterThanOrEqual(list.count, 3)
        for (i, x) in list.enumerated() {
            let plain = Data((x["plaintext"] as! String).utf8)
            let envelope = x["envelope"] as! String
            let nonce = Data(hex: x["nonce"] as! String)!
            XCTAssertEqual(PhoneCrypto.b64url(try PhoneCrypto.seal(key: key, plaintext: plain, nonce: nonce)), envelope, "seal #\(i)")
            XCTAssertEqual(PhoneCrypto.open(key: key, envelope: PhoneCrypto.fromB64url(envelope)!), plain, "open #\(i)")
        }
    }

    func testRejectedMessages() {
        let key = PhoneCrypto.key(secret)
        let list = v["rejected"] as! [[String: Any]]
        XCTAssertGreaterThanOrEqual(list.count, 4)
        for x in list {
            XCTAssertNil(PhoneCrypto.open(key: key, envelope: PhoneCrypto.fromB64url(x["envelope"] as! String)!), x["why"] as? String ?? "")
        }
    }

    func testPairingLink() {
        let p = v["pairing"] as! [String: Any]
        let pairing = Pairing.parse(p["link"] as! String)
        XCTAssertNotNil(pairing)
        XCTAssertEqual(pairing?.secret, secret)
        XCTAssertEqual(pairing?.name, p["name"] as? String)
        XCTAssertEqual(pairing?.lan, p["lan"] as? [String])
        XCTAssertNil(Pairing.parse("https://example.com/?s=1"))
        XCTAssertNil(Pairing.parse("sentripet://pair?v=2&s=" + (v["secret"] as! String)))
        XCTAssertNil(Pairing.parse("sentripet://pair?v=1&s=AAAA"))
        XCTAssertEqual(Pairing.parse("sentripet://pair?v=1&s=" + (v["secret"] as! String) + "&x=future")?.lan, [])
    }

    func testExampleSnapshot() throws {
        let json = try JSONSerialization.data(withJSONObject: v["snapshotExample"]!)
        let s = try XCTUnwrap(Snapshot.parse(json))
        XCTAssertEqual(s.updatedAt, date("2026-12-02T08:00:00Z"))
        XCTAssertEqual(s.lan, ["192.168.1.20:47292"])
        let claude = s.providers[0]
        XCTAssertEqual(claude.name, "Claude")
        XCTAssertEqual(claude.color, 0xFFD9_7757)
        XCTAssertEqual(claude.plan, "Max 5x")
        XCTAssertEqual(claude.remaining ?? 0, 58.3, accuracy: 0.001)
        XCTAssertEqual(claude.resetCredits, 2)
        let five = claude.meters[0]
        XCTAssertEqual(five.windowMinutes, 300)
        XCTAssertTrue(five.estimated)
        XCTAssertEqual(five.resetsAt, date("2026-12-02T10:13:00Z"))
        let copilot = s.providers[1]
        XCTAssertFalse(copilot.hasData)
        XCTAssertNil(copilot.remainingAt(s.updatedAt))
        XCTAssertEqual(s.events.count, 10)
        XCTAssertEqual(s.events.first?.kind, "waiting")
        XCTAssertNil(s.events.first?.seconds)
    }

    func testResetTimesCountOnThePhone() throws {
        let json = try JSONSerialization.data(withJSONObject: v["snapshotExample"]!)
        let s = try XCTUnwrap(Snapshot.parse(json))
        let claude = s.providers[0]
        XCTAssertEqual(claude.remainingAt(s.updatedAt) ?? 0, 58.3, accuracy: 0.001)
        // after the 5-hour window's reset the weekly one (62 % left) is the tightest
        let later = date("2026-12-02T10:14:00Z")
        XCTAssertTrue(claude.meters[0].hasReset(later))
        XCTAssertEqual(claude.remainingAt(later) ?? 0, 62, accuracy: 0.001)
        XCTAssertEqual(claude.tightest(later)?.key, "seven_day")
    }

    func testOtherFormatsAreRefused() {
        XCTAssertNil(Snapshot.parse("{\"format\":\"something-else\",\"version\":1}"))
        XCTAssertNil(Snapshot.parse("{\"format\":\"sentripet-phone\",\"version\":2}"))
        XCTAssertNil(Snapshot.parse("not json"))
    }

    func testNumbersOutsideIntAreLeftOut() {
        XCTAssertNil(Json.int(NSNumber(value: 1e20)))
        XCTAssertNil(Json.int(NSNumber(value: -1e20)))
        XCTAssertEqual(Json.int(NSNumber(value: 300.9)), 300)
        XCTAssertEqual(Json.int(NSNumber(value: 7)), 7)
        // a whole snapshot with such a number still opens; only that field is missing
        let json = "{\"format\":\"sentripet-phone\",\"version\":1,\"providers\":[{\"id\":\"x\",\"name\":\"X\","
            + "\"meters\":[{\"key\":\"k\",\"label\":\"K\",\"windowMinutes\":1e20}]}]}"
        let meter = Snapshot.parse(json)?.providers.first?.meters.first
        XCTAssertNotNil(meter)
        XCTAssertNil(meter?.windowMinutes)
    }

    private func date(_ s: String) -> Date { ISO8601DateFormatter().date(from: s)! }
}
