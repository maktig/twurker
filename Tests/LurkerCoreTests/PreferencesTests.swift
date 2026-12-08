import XCTest
@testable import LurkerCore

final class ChannelPrefsTests: XCTestCase {
    func testDefaultsFollowAppSettings() {
        let p = ChannelPrefs()
        XCTAssertTrue(p.isDefault)
        XCTAssertTrue(p.autoOpen)
        XCTAssertFalse(p.startsMuted(muteNewStreams: false))
        XCTAssertTrue(p.startsMuted(muteNewStreams: true))
        XCTAssertEqual(p.quality(default: .p480), .p480)
    }

    func testOverridesWin() {
        XCTAssertTrue(ChannelPrefs(mute: .muted).startsMuted(muteNewStreams: false))
        XCTAssertFalse(ChannelPrefs(mute: .unmuted).startsMuted(muteNewStreams: true))
        XCTAssertEqual(ChannelPrefs(quality: .p1080).quality(default: .auto), .p1080)
        XCTAssertFalse(ChannelPrefs(autoOpen: false).isDefault)
    }

    func testRoundTripsThroughJSON() throws {
        let prefs = ["valdudes": ChannelPrefs(autoOpen: false, mute: .muted, quality: .p720)]
        let data = try JSONEncoder().encode(prefs)
        XCTAssertEqual(try JSONDecoder().decode([String: ChannelPrefs].self, from: data), prefs)
    }

    func testMissingOrUnknownKeysFallBackToDefaults() throws {
        let json = #"{"a":{},"b":{"mute":"loud","quality":"4k","autoOpen":false}}"#
        let decoded = try JSONDecoder().decode([String: ChannelPrefs].self, from: Data(json.utf8))
        XCTAssertEqual(decoded["a"], ChannelPrefs())
        XCTAssertEqual(decoded["b"], ChannelPrefs(autoOpen: false))
    }
}

final class StreamQualityTests: XCTestCase {
    func testTitlesAndStorageValues() {
        XCTAssertEqual(StreamQuality.allCases.map(\.title), ["Auto", "1080p", "720p", "480p"])
        XCTAssertEqual(StreamQuality.auto.storageValue, "auto")
        XCTAssertEqual(StreamQuality.p720.storageValue, "720p")
    }
}

final class WatchLogTests: XCTestCase {
    private var cal: Calendar = {
        var c = Calendar(identifier: .gregorian)
        c.timeZone = TimeZone(identifier: "America/Chicago")!
        c.firstWeekday = 1  // Sunday
        return c
    }()

    private func date(_ s: String) -> Date {
        let f = ISO8601DateFormatter()
        f.timeZone = cal.timeZone
        f.formatOptions = [.withFullDate, .withTime, .withColonSeparatorInTime, .withDashSeparatorInDate]
        return f.date(from: s)!
    }

    func testDayKeyUsesLocalDay() {
        // 11:30 PM in Chicago on Dec 7 is already Dec 8 in UTC.
        XCTAssertEqual(WatchLog.dayKey(date("2026-12-07T23:30:00"), calendar: cal), "2026-12-07")
    }

    func testWeekTotalCountsOnlyThisWeek() {
        var log = WatchLog()
        log.add(600, channel: "valdudes", at: date("2026-12-05T20:00:00"), calendar: cal)  // Sat, last week
        log.add(1200, channel: "valdudes", at: date("2026-12-06T20:00:00"), calendar: cal)  // Sun, this week
        log.add(1800, channel: "valdudes", at: date("2026-12-08T20:00:00"), calendar: cal)  // Tue
        log.add(60, channel: "willneff", at: date("2026-12-08T20:00:00"), calendar: cal)
        let now = date("2026-12-08T21:00:00")
        XCTAssertEqual(log.weekTotal(channel: "valdudes", now: now, calendar: cal), 3000)
        XCTAssertEqual(log.weekTotal(channel: "willneff", now: now, calendar: cal), 60)
        XCTAssertEqual(log.weekTotal(channel: "nobody", now: now, calendar: cal), 0)
    }

    func testAddIgnoresNonPositive() {
        var log = WatchLog()
        log.add(0, channel: "a", at: date("2026-12-08T10:00:00"), calendar: cal)
        log.add(-5, channel: "a", at: date("2026-12-08T10:00:00"), calendar: cal)
        XCTAssertEqual(log, WatchLog())
    }

    func testPruneDropsOldDaysAndEmptyChannels() {
        var log = WatchLog()
        log.add(100, channel: "old", at: date("2026-10-01T10:00:00"), calendar: cal)
        log.add(100, channel: "mixed", at: date("2026-10-01T10:00:00"), calendar: cal)
        log.add(200, channel: "mixed", at: date("2026-12-07T10:00:00"), calendar: cal)
        log.prune(now: date("2026-12-08T10:00:00"), calendar: cal)
        XCTAssertNil(log.days["old"])
        XCTAssertEqual(log.days["mixed"], ["2026-12-07": 200])
    }

    func testFormat() {
        XCTAssertEqual(WatchLog.format(30), "under 1m")
        XCTAssertEqual(WatchLog.format(45 * 60), "45m")
        XCTAssertEqual(WatchLog.format(2 * 3600), "2h")
        XCTAssertEqual(WatchLog.format(3 * 3600 + 12 * 60 + 59), "3h 12m")
    }
}
