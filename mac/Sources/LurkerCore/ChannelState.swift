import Foundation

public enum StreamAction: Equatable, Sendable {
    case none
    case open
    case close
}

/// Per-streamer state machine. Pure logic; the app feeds it check results.
public struct ChannelState: Equatable, Sendable {
    /// A live stream is in progress and we opened a window for it.
    public private(set) var watching = false
    /// The user closed our window during this stream; don't reopen until it ends.
    public private(set) var userClosed = false
    public private(set) var offlineStrikes = 0
    public private(set) var lastResult: Bool?

    public init() {}

    /// - Parameters:
    ///   - live: result of the latest check (`nil` = unknown, never changes state).
    ///   - windowOpen: whether our window for this channel is currently open.
    ///   - confirmations: offline checks in a row needed before closing.
    public mutating func update(live: Bool?, windowOpen: Bool, confirmations: Int = 2) -> StreamAction {
        guard let live else { return .none }
        lastResult = live
        if live {
            offlineStrikes = 0
            if !watching {
                watching = true
                userClosed = false
                return .open
            }
            if !userClosed && !windowOpen {
                userClosed = true
            }
            return .none
        }
        // offline
        guard watching else { return .none }
        offlineStrikes += 1
        if offlineStrikes < confirmations { return .none }
        watching = false
        userClosed = false
        offlineStrikes = 0
        return .close
    }

    /// True while we're waiting to confirm that a stream really ended.
    public var confirmingOffline: Bool { watching && offlineStrikes > 0 }
}
