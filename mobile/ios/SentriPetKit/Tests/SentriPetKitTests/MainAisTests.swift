import Foundation
import XCTest
@testable import SentriPetKit

/// Which AIs are the main ones (the same rules as the Android app's LayoutTest).
final class MainAisTests: XCTestCase {
    private let now = Date(timeIntervalSince1970: 1_796_205_600)

    private func ai(_ id: String, _ left: Double?, hasData: Bool = true, unlimited: Bool = false) -> Provider {
        Provider(id: id, name: id.uppercased(), color: 0xFF00_0000, hasData: hasData, unlimited: unlimited, remaining: left)
    }

    private var six: [Provider] {
        [ai("a", 50), ai("b", nil, hasData: false), ai("c", 20), ai("d", 90), ai("e", 5), ai("f", 70)]
    }

    func testByDefaultTheFirstFourWithANumber() {
        XCTAssertEqual(MainAis.pick(six, chosen: nil, now: now).map(\.id), ["a", "c", "d", "e"])
        // no limit is no number
        XCTAssertEqual(MainAis.pick([ai("u", nil, unlimited: true), ai("a", 50)], chosen: nil, now: now).map(\.id), ["a"])
    }

    func testChosenKeepTheDesktopsOrder() {
        XCTAssertEqual(MainAis.pick(six, chosen: ["f", "b", "a"], now: now).map(\.id), ["a", "b", "f"])
        XCTAssertEqual(MainAis.pick(six, chosen: ["a", "b", "c", "d", "e", "f"], now: now).count, 4)
    }

    func testChosenThatAreGoneFallBackToTheDefault() {
        XCTAssertEqual(MainAis.pick(six, chosen: ["x"], now: now).map(\.id), ["a", "c", "d", "e"])
        XCTAssertEqual(MainAis.pick(six, chosen: [], now: now).map(\.id), ["a", "c", "d", "e"])
    }

    func testTightestAndLevels() {
        XCTAssertEqual(MainAis.tightest(MainAis.pick(six, chosen: nil, now: now), now: now)?.id, "e")
        XCTAssertNil(MainAis.tightest([], now: now))
        XCTAssertEqual(Level.of(nil), .none)
        XCTAssertEqual(Level.of(30), .good)
        XCTAssertEqual(Level.of(29.9), .low)
        XCTAssertEqual(Level.of(12), .low)
        XCTAssertEqual(Level.of(11.9), .critical)
    }
}
