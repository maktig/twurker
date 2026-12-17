import Foundation

public enum PollFrequency: Int, CaseIterable, Sendable, Identifiable {
    case min5 = 5, min10 = 10, min15 = 15, min30 = 30, hour1 = 60

    public var id: Int { rawValue }
    public var seconds: TimeInterval { TimeInterval(rawValue) * 60 }
    public var title: String {
        switch self {
        case .hour1: return "1 hour"
        default: return "\(rawValue) minutes"
        }
    }
}

public enum Schedule {
    /// How often to re-check while a stream is live (to notice when it ends).
    public static let liveInterval: TimeInterval = 60
    /// Delay before the second "offline" check that confirms a stream ended,
    /// so an ended stream's tab closes a minute or two after it goes offline.
    public static let confirmInterval: TimeInterval = 45
    /// Retry delay after a failed check, when nothing is live.
    public static let errorRetry: TimeInterval = 300

    /// ±10% random jitter, capped at ±5 minutes.
    public static func jitterSpread(for base: TimeInterval) -> TimeInterval {
        min(base * 0.1, 300)
    }

    public static func jittered<R: RandomNumberGenerator>(_ base: TimeInterval, using rng: inout R) -> TimeInterval {
        let spread = jitterSpread(for: base)
        return max(30, base + Double.random(in: -spread...spread, using: &rng))
    }

    /// Seconds until the next check, given every channel's state after this round.
    public static func nextDelay<R: RandomNumberGenerator>(
        frequency: PollFrequency,
        states: [ChannelState],
        anyUnknown: Bool,
        using rng: inout R
    ) -> TimeInterval {
        if states.contains(where: { $0.confirmingOffline }) { return confirmInterval }
        if states.contains(where: { $0.watching }) {
            return jittered(liveInterval, using: &rng)
        }
        let normal = jittered(frequency.seconds, using: &rng)
        return anyUnknown ? min(errorRetry, normal) : normal
    }
}

/// Normalises what the user types into a channel login ("https://twitch.tv/ExampleStreamer/" -> "examplestreamer").
public enum ChannelName {
    public static func normalize(_ raw: String) -> String? {
        var s = raw.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        for prefix in ["https://", "http://", "www.", "twitch.tv/", "@"] where s.hasPrefix(prefix) {
            s.removeFirst(prefix.count)
        }
        if let r = s.range(of: "twitch.tv/") { s = String(s[r.upperBound...]) }
        s = String(s.split(separator: "/").first ?? "")
        s = String(s.split(separator: "?").first ?? "")
        let ok = s.count >= 3 && s.count <= 25 && s.allSatisfy { $0.isLetter || $0.isNumber || $0 == "_" }
            && s.unicodeScalars.allSatisfy { $0.isASCII }
        return ok ? s : nil
    }

    /// The streamer list in the order it's shown: A to Z, no duplicates.
    public static func sorted(_ names: [String]) -> [String] {
        Array(Set(names)).sorted()
    }
}
