import Foundation

/// Video quality a stream tab asks Twitch's player for.
public enum StreamQuality: String, CaseIterable, Codable, Sendable, Identifiable {
    case auto, p1080 = "1080p", p720 = "720p", p480 = "480p"

    public var id: String { rawValue }
    public var title: String { self == .auto ? "Auto" : rawValue }
    /// Value for the `video-quality` key Twitch's player reads from localStorage when it starts.
    /// Twitch accepts a bare resolution ("720p") and picks the matching rendition (720p30 or 720p60).
    public var storageValue: String { rawValue }
}

/// Per-streamer sound choice.
public enum ChannelMute: String, CaseIterable, Codable, Sendable, Identifiable {
    case useDefault, muted, unmuted

    public var id: String { rawValue }
    public var title: String {
        switch self {
        case .useDefault: return "Use default"
        case .muted: return "Always start muted"
        case .unmuted: return "Always start with sound"
        }
    }
}

/// Settings for one streamer. Anything left at its default follows the app-wide setting.
public struct ChannelPrefs: Codable, Equatable, Sendable {
    /// Open a tab automatically when this streamer goes live.
    public var autoOpen: Bool
    public var mute: ChannelMute
    /// nil = use the app-wide quality.
    public var quality: StreamQuality?

    public init(autoOpen: Bool = true, mute: ChannelMute = .useDefault, quality: StreamQuality? = nil) {
        self.autoOpen = autoOpen
        self.mute = mute
        self.quality = quality
    }

    public var isDefault: Bool { self == ChannelPrefs() }

    public func startsMuted(muteNewStreams: Bool) -> Bool {
        switch mute {
        case .useDefault: return muteNewStreams
        case .muted: return true
        case .unmuted: return false
        }
    }

    public func quality(default global: StreamQuality) -> StreamQuality { quality ?? global }

    // Tolerate missing keys, so settings saved by an older build still load.
    private enum CodingKeys: String, CodingKey { case autoOpen, mute, quality }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        autoOpen = try c.decodeIfPresent(Bool.self, forKey: .autoOpen) ?? true
        mute = (try? c.decodeIfPresent(ChannelMute.self, forKey: .mute)) ?? .useDefault
        quality = try? c.decodeIfPresent(StreamQuality.self, forKey: .quality)
    }
}

/// How long each streamer's tab has been open, by day.
public struct WatchLog: Codable, Equatable, Sendable {
    /// channel -> "yyyy-MM-dd" -> seconds
    public private(set) var days: [String: [String: Double]] = [:]

    public init() {}

    public static func dayKey(_ date: Date, calendar: Calendar) -> String {
        let c = calendar.dateComponents([.year, .month, .day], from: date)
        return String(format: "%04d-%02d-%02d", c.year ?? 0, c.month ?? 0, c.day ?? 0)
    }

    public mutating func add(_ seconds: Double, channel: String, at date: Date, calendar: Calendar) {
        guard seconds > 0 else { return }
        days[channel, default: [:]][Self.dayKey(date, calendar: calendar), default: 0] += seconds
    }

    /// Seconds watched in the calendar week containing `now` (the week starts on the calendar's first weekday).
    public func weekTotal(channel: String, now: Date, calendar: Calendar) -> Double {
        guard let week = calendar.dateInterval(of: .weekOfYear, for: now), let log = days[channel] else { return 0 }
        var total = 0.0
        var day = week.start
        while day < week.end {
            total += log[Self.dayKey(day, calendar: calendar)] ?? 0
            guard let next = calendar.date(byAdding: .day, value: 1, to: day) else { break }
            day = next
        }
        return total
    }

    /// Drops days older than `keepDays` before `now`, and streamers with nothing left.
    public mutating func prune(now: Date, keepDays: Int = 35, calendar: Calendar) {
        guard let cutoff = calendar.date(byAdding: .day, value: -keepDays, to: now) else { return }
        let oldest = Self.dayKey(cutoff, calendar: calendar)
        for (channel, log) in days {
            let kept = log.filter { $0.key >= oldest }  // keys sort as dates
            days[channel] = kept.isEmpty ? nil : kept
        }
    }

    /// "3h 12m", "45m", "under 1m".
    public static func format(_ seconds: Double) -> String {
        let minutes = Int(seconds / 60)
        if minutes < 1 { return "under 1m" }
        let h = minutes / 60, m = minutes % 60
        if h == 0 { return "\(m)m" }
        return m == 0 ? "\(h)h" : "\(h)h \(m)m"
    }
}
