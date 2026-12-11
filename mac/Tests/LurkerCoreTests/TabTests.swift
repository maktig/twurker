import XCTest
@testable import LurkerCore

final class TabPlacementTests: XCTestCase {
    private func c(_ minimized: Bool, _ lastActive: Int) -> TabPlacement.Candidate {
        .init(minimized: minimized, lastActive: lastActive)
    }

    func testNoWindowsMeansNewWindow() {
        XCTAssertNil(TabPlacement.host(among: []))
    }

    func testSingleWindowIsHost() {
        XCTAssertEqual(TabPlacement.host(among: [c(false, 1)]), 0)
    }

    func testMostRecentlyUsedWins() {
        XCTAssertEqual(TabPlacement.host(among: [c(false, 1), c(false, 5), c(false, 3)]), 1)
    }

    func testOnScreenBeatsMinimizedEvenIfOlder() {
        XCTAssertEqual(TabPlacement.host(among: [c(true, 9), c(false, 2)]), 1)
    }

    func testAllMinimizedPicksMostRecent() {
        XCTAssertEqual(TabPlacement.host(among: [c(true, 4), c(true, 7)]), 1)
    }

    func testFullWindowIsSkipped() {
        let full = TabPlacement.maxTabsPerWindow
        XCTAssertEqual(TabPlacement.host(among: [.init(minimized: false, lastActive: 1, tabs: 4),
                                                 .init(minimized: false, lastActive: 9, tabs: full)]), 0)
    }

    func testAllFullMeansNewWindow() {
        let full = TabPlacement.maxTabsPerWindow
        XCTAssertNil(TabPlacement.host(among: [.init(minimized: false, lastActive: 1, tabs: full),
                                               .init(minimized: true, lastActive: 2, tabs: 7)]))
    }
}

final class TabAudioTests: XCTestCase {
    func testSymbols() {
        XCTAssertEqual(TabAudio.symbolName(muted: false), "speaker.wave.2.fill")
        XCTAssertEqual(TabAudio.symbolName(muted: true), "speaker.slash.fill")
    }

    func testMenuTitleOffersTheOppositeAction() {
        XCTAssertEqual(TabAudio.menuTitle(muted: false), "Mute Tab")
        XCTAssertEqual(TabAudio.menuTitle(muted: true), "Unmute Tab")
    }

    func testTooltipNamesChannel() {
        XCTAssertEqual(TabAudio.tooltip(channel: "valdudes", muted: false), "Click to mute valdudes.")
        XCTAssertEqual(TabAudio.tooltip(channel: "valdudes", muted: true), "valdudes is muted. Click to unmute.")
    }
}
