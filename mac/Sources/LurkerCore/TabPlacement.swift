import Foundation

/// Where a newly opened stream goes: as a tab in an existing stream window, or a window of its own.
public enum TabPlacement {
    /// One existing stream window (a group of tabs).
    public struct Candidate: Equatable, Sendable {
        /// The window is in the Dock.
        public let minimized: Bool
        /// Higher means used more recently.
        public let lastActive: Int
        /// How many tabs the window holds.
        public let tabs: Int

        public init(minimized: Bool, lastActive: Int, tabs: Int = 1) {
            self.minimized = minimized
            self.lastActive = lastActive
            self.tabs = tabs
        }
    }

    /// A window with this many tabs is full: the next stream opens in a new window.
    public static let maxTabsPerWindow = 5

    /// Index of the window the new tab should join, or nil when there is none with room (open a
    /// new window). An on-screen window wins over one in the Dock; after that, the most recently used one.
    public static func host(among candidates: [Candidate]) -> Int? {
        candidates.indices.filter { candidates[$0].tabs < maxTabsPerWindow }.max { a, b in
            let x = candidates[a], y = candidates[b]
            if x.minimized != y.minimized { return x.minimized }
            return x.lastActive < y.lastActive
        }
    }
}

/// Labels and icons for a stream tab's mute toggle.
public enum TabAudio {
    public static func symbolName(muted: Bool) -> String {
        muted ? "speaker.slash.fill" : "speaker.wave.2.fill"
    }

    public static func menuTitle(muted: Bool) -> String {
        muted ? "Unmute Tab" : "Mute Tab"
    }

    public static func tooltip(channel: String, muted: Bool) -> String {
        muted ? "\(channel) is muted. Click to unmute." : "Click to mute \(channel)."
    }
}
