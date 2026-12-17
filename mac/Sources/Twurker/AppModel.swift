import AppKit
import Combine
import LurkerCore

/// Settings + polling loop. Everything runs on the main actor; only the HTTP
/// checks themselves run concurrently.
@MainActor
final class AppModel: ObservableObject {
    static let shared = AppModel()

    private enum Key {
        static let channels = "channels"
        static let frequency = "pollMinutes"
        static let startAtLogin = "startAtLogin"
        static let activateOnLaunch = "activateOnLaunch"
        static let startMinimized = "startMinimized"
        static let muteNewStreams = "muteNewStreams"
        static let quality = "streamQuality"
        static let autoWhenViewed = "autoQualityWhenViewed"
        static let notifyLive = "notifyLive"
        static let channelPrefs = "channelPrefs"
        static let watchLog = "watchLog"
        static let launchedBefore = "launchedBefore"
    }

    private let defaults = UserDefaults.standard

    @Published var channels: [String] {
        didSet {
            defaults.set(channels, forKey: Key.channels)
            channelsChanged(from: oldValue)
        }
    }

    @Published var frequency: PollFrequency {
        didSet {
            defaults.set(frequency.rawValue, forKey: Key.frequency)
            if isActive && oldValue != frequency { restartPolling() }
        }
    }

    @Published var startAtLogin: Bool {
        didSet {
            defaults.set(startAtLogin, forKey: Key.startAtLogin)
            LoginItem.set(enabled: startAtLogin)
        }
    }

    @Published var activateOnLaunch: Bool {
        didSet { defaults.set(activateOnLaunch, forKey: Key.activateOnLaunch) }
    }

    @Published var startMinimized: Bool {
        didSet { defaults.set(startMinimized, forKey: Key.startMinimized) }
    }

    @Published var muteNewStreams: Bool {
        didSet { defaults.set(muteNewStreams, forKey: Key.muteNewStreams) }
    }

    @Published var quality: StreamQuality {
        didSet { defaults.set(quality.rawValue, forKey: Key.quality) }
    }

    /// Tabs start at `quality`, then switch to Auto once you activate them.
    @Published var autoWhenViewed: Bool {
        didSet { defaults.set(autoWhenViewed, forKey: Key.autoWhenViewed) }
    }

    @Published var notifyLive: Bool {
        didSet {
            defaults.set(notifyLive, forKey: Key.notifyLive)
            if notifyLive { notifier.requestPermission() }
        }
    }

    /// Per-streamer settings; streamers left at the defaults aren't stored.
    @Published private(set) var channelPrefs: [String: ChannelPrefs] {
        didSet {
            if let data = try? JSONEncoder().encode(channelPrefs) { defaults.set(data, forKey: Key.channelPrefs) }
        }
    }

    @Published private(set) var isActive = false
    @Published private(set) var states: [String: ChannelState] = [:]
    @Published private(set) var lastChecked: Date?
    @Published private(set) var nextCheck: Date?
    @Published private(set) var checking = false

    let windows = StreamWindowManager()
    private let notifier = LiveNotifier()
    private var watchLog = WatchLog()
    private var watchTask: Task<Void, Never>?
    private let checker: LiveChecking = PageLiveChecker()
    private var pollTask: Task<Void, Never>?
    private var rng = SystemRandomNumberGenerator()
    private var noNapActivity: NSObjectProtocol?

    private init() {
        defaults.register(defaults: [
            Key.channels: [String](),
            Key.frequency: PollFrequency.min30.rawValue,
            Key.startAtLogin: true,
            Key.activateOnLaunch: true,
            Key.startMinimized: false,
            Key.muteNewStreams: false,
            Key.quality: StreamQuality.auto.rawValue,
            Key.autoWhenViewed: true,
            Key.notifyLive: true,
        ])
        channels = ChannelName.sorted(defaults.stringArray(forKey: Key.channels) ?? [])
        let minutes = min(defaults.integer(forKey: Key.frequency), PollFrequency.hour1.rawValue)  // older builds offered 2 hours
        frequency = PollFrequency(rawValue: minutes) ?? .min30
        startAtLogin = defaults.bool(forKey: Key.startAtLogin)
        activateOnLaunch = defaults.bool(forKey: Key.activateOnLaunch)
        startMinimized = defaults.bool(forKey: Key.startMinimized)
        muteNewStreams = defaults.bool(forKey: Key.muteNewStreams)
        quality = StreamQuality(rawValue: defaults.string(forKey: Key.quality) ?? "") ?? .auto
        autoWhenViewed = defaults.bool(forKey: Key.autoWhenViewed)
        notifyLive = defaults.bool(forKey: Key.notifyLive)
        channelPrefs = defaults.data(forKey: Key.channelPrefs)
            .flatMap { try? JSONDecoder().decode([String: ChannelPrefs].self, from: $0) } ?? [:]
        watchLog = defaults.data(forKey: Key.watchLog)
            .flatMap { try? JSONDecoder().decode(WatchLog.self, from: $0) } ?? WatchLog()
        windows.onUserClosed = { [weak self] _ in self?.objectWillChange.send() }
        windows.onChange = { [weak self] in self?.objectWillChange.send() }
        notifier.onWatch = { [weak self] channel in
            NSApp.activate(ignoringOtherApps: true)
            self?.openStream(channel)
        }
    }

    // MARK: lifecycle

    func launch() {
        if !defaults.bool(forKey: Key.launchedBefore) {
            defaults.set(true, forKey: Key.launchedBefore)
        }
        // Keep the login item in sync with the checkbox (registering is idempotent).
        if startAtLogin { LoginItem.set(enabled: true) }
        notifier.setUp()
        if notifyLive { notifier.requestPermission() }
        watchLog.prune(now: Date(), calendar: .current)
        startWatchClock()
        if activateOnLaunch { setActive(true) }
    }

    func shutdown() {
        pollTask?.cancel()
        watchTask?.cancel()
        saveWatchLog()
        windows.closeAll()
    }

    // MARK: user actions

    func setActive(_ on: Bool) {
        guard on != isActive else { return }
        isActive = on
        if on {
            noNapActivity = ProcessInfo.processInfo.beginActivity(
                options: [.userInitiatedAllowingIdleSystemSleep],
                reason: "Polling Twitch on schedule"
            )
            restartPolling()
        } else {
            pollTask?.cancel()
            pollTask = nil
            nextCheck = nil
            checking = false
            windows.closeAll()
            states = [:]
            if let a = noNapActivity { ProcessInfo.processInfo.endActivity(a) }
            noNapActivity = nil
        }
    }

    func checkNow() {
        if isActive { restartPolling() } else { setActive(true) }
    }

    /// Returns an error message, or nil on success.
    func addChannel(_ raw: String) -> String? {
        guard let name = ChannelName.normalize(raw) else {
            return "“\(raw)” doesn't look like a Twitch channel name."
        }
        if channels.contains(name) { return "\(name) is already in the list." }
        channels = ChannelName.sorted(channels + [name])
        return nil
    }

    func removeChannel(_ name: String) {
        channels.removeAll { $0 == name }
    }

    /// Opens a streamer's tab using their settings (sound, quality).
    func openStream(_ channel: String, minimized: Bool = false) {
        let p = prefs(for: channel)
        windows.open(channel, options: TabOptions(
            minimized: minimized,
            muted: p.startsMuted(muteNewStreams: muteNewStreams),
            quality: p.quality(default: quality),
            autoWhenViewed: autoWhenViewed
        ))
    }

    // MARK: per-streamer settings

    func prefs(for channel: String) -> ChannelPrefs { channelPrefs[channel] ?? ChannelPrefs() }

    func setPrefs(_ new: ChannelPrefs, for channel: String) {
        let old = prefs(for: channel)
        channelPrefs[channel] = new.isDefault ? nil : new
        // Apply sound and quality changes to a tab that's already open.
        if new.mute != old.mute, new.mute != .useDefault {
            windows.setMuted(channel, new.mute == .muted)
        }
        if new.quality != old.quality {
            windows.setQuality(channel, new.quality(default: quality))
        }
    }

    // MARK: watch time

    /// Seconds each streamer's tab has been open this week (weeks start on your Mac's first weekday).
    func watchTimeThisWeek(_ channel: String) -> TimeInterval {
        watchLog.weekTotal(channel: channel, now: Date(), calendar: .current)
    }

    /// Adds up open-tab time once a minute. Gaps longer than two minutes (the Mac slept) aren't counted.
    private func startWatchClock() {
        watchTask?.cancel()
        watchTask = Task { [weak self] in
            var last = Date()
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 60 * 1_000_000_000)
                guard let self else { return }
                let now = Date()
                let elapsed = now.timeIntervalSince(last)
                last = now
                guard elapsed <= 120 else { continue }
                let open = self.windows.openChannels
                guard !open.isEmpty else { continue }
                for c in open { self.watchLog.add(elapsed, channel: c, at: now, calendar: .current) }
                self.saveWatchLog()
            }
        }
    }

    private func saveWatchLog() {
        if let data = try? JSONEncoder().encode(watchLog) { defaults.set(data, forKey: Key.watchLog) }
    }

    func status(of channel: String) -> String {
        guard isActive else { return "paused" }
        guard let st = states[channel], let last = st.lastResult else {
            return checking ? "checking…" : "not checked yet"
        }
        if st.confirmingOffline { return "offline, confirming…" }
        if st.watching {
            guard windows.isOpen(channel) else { return prefs(for: channel).autoOpen ? "online (tab closed)" : "online" }
            return windows.isMuted(channel) ? "online (muted)" : "online"
        }
        return last ? "online" : "offline"
    }

    // MARK: polling

    private func channelsChanged(from old: [String]) {
        for removed in Set(old).subtracting(channels) {
            windows.close(removed)
            states.removeValue(forKey: removed)
            channelPrefs.removeValue(forKey: removed)
        }
        if isActive && !Set(channels).subtracting(old).isEmpty { restartPolling() }
    }

    private func restartPolling() {
        pollTask?.cancel()
        pollTask = Task { [weak self] in await self?.loop() }
    }

    private func loop() async {
        while !Task.isCancelled {
            let delay = await tick()
            if Task.isCancelled { return }
            let deadline = Date().addingTimeInterval(delay)
            nextCheck = deadline
            // Sleep in short chunks against the wall clock, so a Mac that slept
            // through the deadline checks right after waking instead of oversleeping.
            while !Task.isCancelled {
                let remaining = deadline.timeIntervalSinceNow
                if remaining <= 0 { break }
                try? await Task.sleep(nanoseconds: UInt64(min(remaining, 15) * 1_000_000_000))
            }
        }
    }

    private func tick() async -> TimeInterval {
        let current = channels
        let checker = self.checker
        checking = true
        let results: [String: Bool?] = await withTaskGroup(of: (String, Bool?).self) { group in
            for c in current {
                group.addTask { (c, await checker.isLive(c)) }
            }
            var out: [String: Bool?] = [:]
            for await (c, r) in group { out.updateValue(r, forKey: c) }
            return out
        }
        checking = false
        if Task.isCancelled { return 0 }

        var anyUnknown = false
        for c in current where channels.contains(c) {
            let result: Bool? = results[c] ?? nil
            if result == nil { anyUnknown = true }
            var st = states[c] ?? ChannelState()
            let action = st.update(live: result, windowOpen: windows.isOpen(c))
            states[c] = st
            switch action {
            case .open:
                let autoOpen = prefs(for: c).autoOpen
                if autoOpen { openStream(c, minimized: startMinimized) }
                if notifyLive { notifier.postLive(c, opened: autoOpen) }
            case .close: windows.close(c)
            case .none: break
            }
            NSLog("Twurker: %@ -> %@ (%@)", c,
                  result.map { $0 ? "live" : "offline" } ?? "unknown", String(describing: action))
        }
        lastChecked = Date()
        return Schedule.nextDelay(
            frequency: frequency,
            states: current.compactMap { states[$0] },
            anyUnknown: anyUnknown,
            using: &rng
        )
    }
}
