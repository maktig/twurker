import XCTest
@testable import LurkerCore

private func ld(_ json: String) -> String { "<script type=\"application/ld+json\">\(json)</script>" }
private let now = ISO8601DateFormatter().date(from: "2026-12-01T07:50:00Z")!

// Shapes captured from real twitch.tv pages on 2026-12-01.
private let realLive = "<html><head>" + ld(#"""
{"@context":"http://schema.org","@graph":[{"@type":"BreadcrumbList","itemListElement":[]},
{"@type":"ItemList","itemListElement":[{"@type":"VideoObject","name":"LiveStreamer","uploadDate":"2026-11-30T21:42:47Z",
"publication":{"@type":"BroadcastEvent","endDate":"2026-12-01T08:11:38Z","startDate":"2026-11-30T21:42:47Z","isLiveBroadcast":true}}]},
{"@type":"ProfilePage","name":"LiveStreamer - Twitch"}]}
"""#) + "</head><body></body></html>"

private let realOffline = "<html><head>" + ld(#"""
{"@context":"http://schema.org","@graph":[{"@type":"ProfilePage","name":"ExampleStreamer - Twitch","mainEntity":{"@type":"Person","name":"ExampleStreamer"}},
{"@type":"ItemList","itemListElement":[{"@type":"VideoObject","name":"Example Highlight","url":"https://www.twitch.tv/videos/1234567890"}]}]}
"""#) + "</head><body></body></html>"

final class LiveParserTests: XCTestCase {
    func testRealLive() { XCTAssertEqual(LiveParser.parse(html: realLive, channel: "livestreamer", now: now), true) }
    func testRealOffline() { XCTAssertEqual(LiveParser.parse(html: realOffline, channel: "examplestreamer", now: now), false) }

    func testEndedBroadcastIsOffline() {
        let html = "<html>" + ld(#"{"publication":{"isLiveBroadcast":true,"endDate":"2026-12-01T07:00:00Z"}}"#) + "</html>"
        XCTAssertEqual(LiveParser.parse(html: html, channel: "x", now: now), false)
    }

    func testNoEndDateIsLive() {
        let html = "<html>" + ld(#"{"publication":{"isLiveBroadcast":true}}"#) + "</html>"
        XCTAssertEqual(LiveParser.parse(html: html, channel: "x", now: now), true)
    }

    func testOfflineShellWithoutJSONLD() {
        let html = #"<html><head><meta property="og:url" content="https://www.twitch.tv/examplestreamer"></head></html>"#
        XCTAssertEqual(LiveParser.parse(html: html, channel: "examplestreamer", now: now), false)
    }

    func testUnrecognisedIsUnknown() {
        XCTAssertNil(LiveParser.parse(html: "", channel: "examplestreamer", now: now))
        XCTAssertNil(LiveParser.parse(html: "<html><body>captcha</body></html>", channel: "examplestreamer", now: now))
    }

    func testVisibleOfflineTextIgnored() {
        let html = realLive.replacingOccurrences(of: "<body>", with: "<body>OFFLINE livestreamer is offline.")
        XCTAssertEqual(LiveParser.parse(html: html, channel: "livestreamer", now: now), true)
    }

    func testBrokenBlockThenGoodBlock() {
        let html = #"<html><script type="application/ld+json">{nope</script>"# + realLive
        XCTAssertEqual(LiveParser.parse(html: html, channel: "livestreamer", now: now), true)
    }
}

final class ChannelStateTests: XCTestCase {
    func testOpensOnceWhenLive() {
        var s = ChannelState()
        XCTAssertEqual(s.update(live: false, windowOpen: false), StreamAction.none)
        XCTAssertEqual(s.update(live: true, windowOpen: false), .open)
        XCTAssertEqual(s.update(live: true, windowOpen: true), StreamAction.none)
        XCTAssertTrue(s.watching)
    }

    func testClosesAfterTwoOfflineChecks() {
        var s = ChannelState()
        _ = s.update(live: true, windowOpen: false)
        XCTAssertEqual(s.update(live: false, windowOpen: true), StreamAction.none)
        XCTAssertTrue(s.confirmingOffline)
        XCTAssertEqual(s.update(live: false, windowOpen: true), .close)
        XCTAssertFalse(s.watching)
        XCTAssertEqual(s.update(live: false, windowOpen: false), StreamAction.none)
    }

    func testOfflineBlipDoesNotClose() {
        var s = ChannelState()
        _ = s.update(live: true, windowOpen: false)
        _ = s.update(live: false, windowOpen: true)
        XCTAssertEqual(s.update(live: true, windowOpen: true), StreamAction.none)
        XCTAssertEqual(s.offlineStrikes, 0)
    }

    func testUnknownNeverChangesState() {
        var s = ChannelState()
        _ = s.update(live: true, windowOpen: false)
        let before = s
        XCTAssertEqual(s.update(live: nil, windowOpen: true), StreamAction.none)
        XCTAssertEqual(s, before)
    }

    func testUserClosedStaysClosedUntilNextStream() {
        var s = ChannelState()
        _ = s.update(live: true, windowOpen: false)
        XCTAssertEqual(s.update(live: true, windowOpen: false), StreamAction.none)  // user closed it
        XCTAssertTrue(s.userClosed)
        XCTAssertEqual(s.update(live: true, windowOpen: false), StreamAction.none)
        _ = s.update(live: false, windowOpen: false)
        XCTAssertEqual(s.update(live: false, windowOpen: false), .close)
        XCTAssertEqual(s.update(live: true, windowOpen: false), .open)  // next stream
    }
}

struct SeededRNG: RandomNumberGenerator {
    var state: UInt64
    mutating func next() -> UInt64 {
        state = state &* 6364136223846793005 &+ 1442695040888963407
        return state
    }
}

final class ScheduleTests: XCTestCase {
    func testOfflineDelayIsFrequencyWithJitter() {
        var rng = SeededRNG(state: 1)
        var seen = Set<Int>()
        for _ in 0..<200 {
            let d = Schedule.nextDelay(frequency: .min30, states: [ChannelState()], anyUnknown: false, using: &rng)
            XCTAssert(d >= 27 * 60 && d <= 33 * 60, "\(d)")
            seen.insert(Int(d))
        }
        XCTAssertGreaterThan(seen.count, 100)
    }

    func testJitterCappedAtFiveMinutes() {
        XCTAssertEqual(Schedule.jitterSpread(for: PollFrequency.hour1.seconds), 300)
        XCTAssertEqual(Schedule.jitterSpread(for: PollFrequency.min5.seconds), 30)
    }

    func testLiveUsesShortInterval() {
        var rng = SeededRNG(state: 2)
        var s = ChannelState()
        _ = s.update(live: true, windowOpen: false)
        let d = Schedule.nextDelay(frequency: .hour1, states: [ChannelState(), s], anyUnknown: false, using: &rng)
        let spread = Schedule.jitterSpread(for: Schedule.liveInterval)
        XCTAssert(d >= Schedule.liveInterval - spread && d <= Schedule.liveInterval + spread)
    }

    func testConfirmingOfflineUsesConfirmInterval() {
        var rng = SeededRNG(state: 3)
        var s = ChannelState()
        _ = s.update(live: true, windowOpen: false)
        _ = s.update(live: false, windowOpen: true)
        XCTAssertEqual(Schedule.nextDelay(frequency: .min30, states: [s], anyUnknown: false, using: &rng), Schedule.confirmInterval)
    }

    func testUnknownRetriesSooner() {
        var rng = SeededRNG(state: 4)
        let d = Schedule.nextDelay(frequency: .hour1, states: [ChannelState()], anyUnknown: true, using: &rng)
        XCTAssertLessThanOrEqual(d, Schedule.errorRetry)
    }
}

final class ChannelNameTests: XCTestCase {
    func testNormalize() {
        XCTAssertEqual(ChannelName.normalize("ExampleStreamer"), "examplestreamer")
        XCTAssertEqual(ChannelName.normalize("  otherstreamer "), "otherstreamer")
        XCTAssertEqual(ChannelName.normalize("https://www.twitch.tv/OtherStreamer/videos?x=1"), "otherstreamer")
        XCTAssertEqual(ChannelName.normalize("twitch.tv/examplestreamer"), "examplestreamer")
        XCTAssertEqual(ChannelName.normalize("@examplestreamer"), "examplestreamer")
        XCTAssertNil(ChannelName.normalize("no spaces allowed"))
        XCTAssertNil(ChannelName.normalize("ab"))
        XCTAssertNil(ChannelName.normalize(""))
    }

    func testSorted() {
        XCTAssertEqual(ChannelName.sorted(["zed", "abc_1", "mid", "abc", "mid"]), ["abc", "abc_1", "mid", "zed"])
        XCTAssertEqual(ChannelName.sorted([]), [])
    }
}

final class PreviewTests: XCTestCase {
    func testPlaceholderMeansOffline() {
        let url = URL(string: "https://static-cdn.jtvnw.net/ttv-static/404_preview-137x77.jpg")!
        XCTAssertTrue(PageLiveChecker.previewSaysOffline(finalURL: url))
    }

    func testRealPreviewMeansLive() {
        let url = URL(string: "https://static-cdn.jtvnw.net/previews-ttv/live_user_examplestreamer-137x77.jpg")!
        XCTAssertFalse(PageLiveChecker.previewSaysOffline(finalURL: url))
    }

    func testPreviewURL() {
        XCTAssertEqual(
            PageLiveChecker.previewURL(channel: "ExampleStreamer", width: 320)?.absoluteString,
            "https://static-cdn.jtvnw.net/previews-ttv/live_user_examplestreamer-320x180.jpg"
        )
    }
}
