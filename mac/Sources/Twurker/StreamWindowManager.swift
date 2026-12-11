import AppKit
import LurkerCore
import WebKit

/// Shared web configuration: one persistent cookie store, so signing in once (in
/// Settings) applies to every stream window. Autoplay with sound is allowed.
@MainActor
enum WebConfig {
    static let shared: WKWebViewConfiguration = {
        let cfg = WKWebViewConfiguration()
        cfg.websiteDataStore = .default()
        cfg.mediaTypesRequiringUserActionForPlayback = []
        cfg.preferences.isElementFullscreenEnabled = true
        cfg.userContentController.addUserScript(WKUserScript(
            source: startWatchingScript,
            injectionTime: .atDocumentEnd,
            forMainFrameOnly: true
        ))
        return cfg
    }()

    /// Dismisses Twitch's mature-content gate. Clicks "Start Watching" and nothing
    /// else: the text fallback needs an exact match and skips anything inside chat.
    private static let startWatchingScript = """
    (function () {
      var host = location.hostname;
      if (host !== "twitch.tv" && !host.endsWith(".twitch.tv")) return;
      function inChat(el) {
        return el.closest('.chat-shell, .chat-room, .stream-chat, [data-a-target="right-column-chat-bar"], [data-test-selector="chat-room-component-layout"]') !== null;
      }
      function findButton() {
        var b = document.querySelector('[data-a-target="content-classification-gate-overlay-start-watching-button"]')
          || document.querySelector('[data-a-target="player-overlay-mature-accept"]');
        if (b) return b;
        var all = document.querySelectorAll("button");
        for (var i = 0; i < all.length; i++) {
          if ((all[i].textContent || "").trim().toLowerCase() === "start watching" && !inChat(all[i])) return all[i];
        }
        return null;
      }
      function attempt() {
        var b = findButton();
        if (b) b.click();
      }
      attempt();
      setInterval(attempt, 2000);
    })();
    """

    /// - Parameter quality: when set, Twitch's player starts at this quality. Each stream tab
    ///   gets its own copy of the configuration (same cookie store) so tabs can differ.
    static func makeWebView(quality: StreamQuality? = nil) -> WKWebView {
        var cfg = shared
        if let quality {
            cfg = shared.copy() as! WKWebViewConfiguration
            let scripts = WKUserContentController()
            scripts.addUserScript(WKUserScript(source: startWatchingScript, injectionTime: .atDocumentEnd, forMainFrameOnly: true))
            scripts.addUserScript(WKUserScript(source: qualityPresetScript(quality), injectionTime: .atDocumentStart, forMainFrameOnly: true))
            cfg.userContentController = scripts
        }
        let web = WKWebView(frame: NSRect(x: 0, y: 0, width: 1100, height: 680), configuration: cfg)
        web.customUserAgent = PageLiveChecker.userAgent
        web.allowsBackForwardNavigationGestures = true
        return web
    }

    /// Runs before Twitch's player starts: the player reads its starting quality from this key.
    private static func qualityPresetScript(_ quality: StreamQuality) -> String {
        """
        (function () {
          var host = location.hostname;
          if (host !== "twitch.tv" && !host.endsWith(".twitch.tv")) return;
          try { localStorage.setItem("video-quality", JSON.stringify({ default: "\(quality.storageValue)" })); } catch (e) {}
        })();
        """
    }

    /// Switches a playing stream's quality through the player's own Settings ▸ Quality menu,
    /// then closes the menu. For a resolution, picks the highest one at or below it
    /// (or the lowest offered, if all are higher). Retries while the player loads.
    static func switchQualityScript(_ quality: StreamQuality) -> String {
        """
        (function (target) {
          function q(s) { return document.querySelector(s); }
          function wait(ms) { return new Promise(function (r) { setTimeout(r, ms); }); }
          function height(label) { var m = /^(\\d+)p/.exec(label); return m ? parseInt(m[1], 10) : null; }
          async function once() {
            var button = q('[data-a-target="player-settings-button"]');
            if (!button) return false;
            button.click();
            await wait(400);
            if (!q('[data-a-target="player-settings-submenu-quality-option"]')) {
              var item = q('[data-a-target="player-settings-menu-item-quality"]');
              if (!item) { button.click(); return false; }
              item.click();
              await wait(400);
            }
            var options = Array.prototype.slice.call(document.querySelectorAll('[data-a-target="player-settings-submenu-quality-option"]'));
            var pick = null;
            if (target === "auto") {
              pick = options.find(function (o) { return o.textContent.trim().toLowerCase() === "auto"; }) || null;
            } else {
              var want = parseInt(target, 10), bestH = -1, lowH = 1e9, low = null;
              options.forEach(function (o) {
                var h = height(o.textContent.trim());
                if (h === null) return;
                if (h <= want && h > bestH) { pick = o; bestH = h; }
                if (h < lowH) { low = o; lowH = h; }
              });
              pick = pick || low;
            }
            if (pick) { var input = pick.querySelector("input"); if (input && !input.checked) input.click(); }
            await wait(200);
            if (q('[data-a-target="player-settings-menu"]')) button.click();
            return pick !== null;
          }
          (async function () {
            for (var i = 0; i < 15; i++) {
              if (await once()) return;
              await wait(2000);
            }
          })();
        })("\(quality.storageValue)");
        """
    }
}

/// Mutes a page's audio without touching the page itself, so Twitch's own volume
/// setting is left alone. Uses WebKit's page-mute call (the one Safari's tab mute uses);
/// if that's ever missing, falls back to muting the page's media elements.
@MainActor
enum PageAudio {
    private static let muteSelector = NSSelectorFromString("_setPageMuted:")

    static func setMuted(_ muted: Bool, in web: WKWebView) {
        if web.responds(to: muteSelector),
           let method = class_getInstanceMethod(WKWebView.self, muteSelector) {
            typealias SetMuted = @convention(c) (AnyObject, Selector, UInt) -> Void
            let call = unsafeBitCast(method_getImplementation(method), to: SetMuted.self)
            call(web, muteSelector, muted ? 1 : 0)  // 1 = audio muted
            return
        }
        let js = "document.querySelectorAll('video, audio').forEach(function (m) { m.muted = \(muted); });"
        web.evaluateJavaScript(js, completionHandler: nil)
    }
}


/// How a stream tab starts.
struct TabOptions {
    var minimized = false
    var muted = false
    var quality: StreamQuality = .auto
    /// Switch to Auto once you activate the tab (only matters when `quality` isn't Auto).
    var autoWhenViewed = false
}

/// One live stream: a window that lives as a tab in a shared stream window.
@MainActor
private final class StreamTab {
    let channel: String
    let window: NSWindow
    let web: WKWebView
    var muted: Bool
    /// Still at its starting quality, waiting to switch to Auto when viewed.
    var awaitingAuto: Bool
    let tabButton = NSButton()

    init(channel: String, window: NSWindow, web: WKWebView, muted: Bool, awaitingAuto: Bool) {
        self.channel = channel
        self.window = window
        self.web = web
        self.muted = muted
        self.awaitingAuto = awaitingAuto
    }
}

/// Every live stream opens as a tab in one Twurker window. Tabs can be dragged out into
/// their own windows (or back in), and each tab has its own mute toggle. We only ever
/// close tabs we opened.
@MainActor
final class StreamWindowManager: NSObject, NSWindowDelegate, NSMenuItemValidation, WKNavigationDelegate {
    static let tabbingIdentifier = "com.maktig.Twurker.streams"
    private static let frameName = "twurker-stream-window"
    /// How long a tab stays showing after opening "minimized", so playback can start.
    private static let warmUp: TimeInterval = 3

    private var tabs: [String: StreamTab] = [:]
    private var closingProgrammatically = Set<String>()
    private var pendingMinimize = Set<String>()
    private var lastActive: [ObjectIdentifier: Int] = [:]
    private var activeCounter = 0
    private var awakeActivity: NSObjectProtocol?
    private var appActiveObserver: NSObjectProtocol?
    var onUserClosed: ((String) -> Void)?
    /// Called when a tab is opened, closed, muted or unmuted.
    var onChange: (() -> Void)?

    override init() {
        super.init()
        appActiveObserver = NotificationCenter.default.addObserver(
            forName: NSApplication.didBecomeActiveNotification, object: nil, queue: .main
        ) { [weak self] _ in
            Task { @MainActor in self?.checkAllForAuto() }
        }
    }

    func isOpen(_ channel: String) -> Bool { tabs[channel] != nil }
    func isMuted(_ channel: String) -> Bool { tabs[channel]?.muted ?? false }
    var openChannels: [String] { Array(tabs.keys) }
    var hasTabs: Bool { !tabs.isEmpty }
    /// True when every open tab is muted.
    var allMuted: Bool { !tabs.isEmpty && tabs.values.allSatisfy(\.muted) }

    /// Number of separate stream windows (each may hold several tabs).
    var windowCount: Int { groups().count }

    /// Opens (or brings forward) a stream tab. With `minimized`, the new tab shows briefly so
    /// playback can start, then the window goes back to the Dock (or, if the window is on
    /// screen, back to the tab you were on).
    func open(_ channel: String, options: TabOptions = TabOptions()) {
        if let tab = tabs[channel] {
            if !options.minimized {
                pendingMinimize.remove(channel)
                bringForward(tab.window)
            }
            return
        }
        guard let url = URL(string: "https://www.twitch.tv/\(channel)") else { return }
        let tab = makeTab(channel, options: options)
        let window = tab.window

        let existing = groups()
        let candidates = existing.map {
            TabPlacement.Candidate(minimized: $0.shown.isMiniaturized, lastActive: $0.recent, tabs: $0.tabs)
        }
        tabs[channel] = tab
        markActive(window)
        if tab.muted { PageAudio.setMuted(true, in: tab.web) }
        tab.web.load(URLRequest(url: url))
        updateAwake()
        onChange?()

        if options.minimized { pendingMinimize.insert(channel) } else { pendingMinimize.remove(channel) }

        if let index = TabPlacement.host(among: candidates) {
            let host = existing[index].shown
            let hostWasMinimized = host.isMiniaturized
            if hostWasMinimized { host.deminiaturize(nil) }
            let previous = host.tabGroup?.selectedWindow ?? host
            host.addTabbedWindow(window, ordered: .above)
            window.tabGroup?.selectedWindow = window
            window.orderFrontRegardless()  // show it without stealing keyboard focus
            if options.minimized {
                DispatchQueue.main.asyncAfter(deadline: .now() + Self.warmUp) { [weak self, weak window, weak previous] in
                    guard let self, let window, self.tabs[channel]?.window === window,
                          self.pendingMinimize.remove(channel) != nil else { return }
                    // Go back to the tab that was showing, then back to the Dock if that's where it was.
                    if let previous, previous.tabGroup === window.tabGroup, window.tabGroup?.selectedWindow === window {
                        window.tabGroup?.selectedWindow = previous
                    }
                    if hostWasMinimized { (window.tabGroup?.selectedWindow ?? window).miniaturize(nil) }
                }
            }
        } else {
            if !window.setFrameUsingName(Self.frameName) { window.center() }
            // Every window is full: sit down and to the right of the most recent one, not on top of it.
            if let latest = existing.filter({ !$0.shown.isMiniaturized }).max(by: { $0.recent < $1.recent })?.shown {
                placingOverflow = true  // not a move to remember for the next window
                window.setFrame(latest.frame, display: false)
                window.setFrameTopLeftPoint(latest.cascadeTopLeft(from: NSPoint(x: latest.frame.minX, y: latest.frame.maxY)))
                placingOverflow = false
            }
            // macOS would tab a new window into an open one by itself; this one must stay separate.
            if !existing.isEmpty { window.tabbingMode = .disallowed }
            window.orderFrontRegardless()
            window.tabbingMode = .preferred  // so later streams, drags and Merge can tab into it
            if let group = window.tabGroup, !group.isTabBarVisible { window.toggleTabBar(nil) }
            if options.minimized {
                DispatchQueue.main.asyncAfter(deadline: .now() + Self.warmUp) { [weak self, weak window] in
                    guard let self, let window, self.tabs[channel]?.window === window,
                          self.pendingMinimize.remove(channel) != nil else { return }
                    window.miniaturize(nil)
                }
            }
        }
        if tab.awaitingAuto {
            DispatchQueue.main.asyncAfter(deadline: .now() + Self.warmUp + 1) { [weak self] in
                self?.checkForAuto(channel)
            }
        }
    }

    func close(_ channel: String) {
        guard let tab = tabs.removeValue(forKey: channel) else { return }
        closingProgrammatically.insert(channel)
        teardown(tab)
        tab.window.close()
        closingProgrammatically.remove(channel)
        updateAwake()
        onChange?()
    }

    func closeAll() {
        for c in Array(tabs.keys) { close(c) }
    }

    // MARK: mute

    func setMuted(_ channel: String, _ muted: Bool) {
        guard let tab = tabs[channel] else { return }
        tab.muted = muted
        PageAudio.setMuted(muted, in: tab.web)
        refreshAudioIndicators(tab)
        onChange?()
    }

    func toggleMute(_ channel: String) {
        setMuted(channel, !isMuted(channel))
    }

    func setAllMuted(_ muted: Bool) {
        for c in tabs.keys { setMuted(c, muted) }
    }

    @objc private func muteButtonClicked(_ sender: NSButton) {
        if let channel = sender.identifier?.rawValue { toggleMute(channel) }
    }

    /// Menu action (Window ▸ Mute Tab, ⇧⌘M): reaches us through the stream window's responder chain.
    @objc func toggleStreamMute(_ sender: Any?) {
        if let tab = tabForKeyWindow() { toggleMute(tab.channel) }
    }

    /// Menu action (Mute All Tabs, ⌥⇧⌘M): mutes every tab, or unmutes them all if they're all muted.
    @objc func toggleMuteAll(_ sender: Any?) {
        setAllMuted(!allMuted)
    }

    /// Menu action: gathers every stream window into one window with tabs.
    @objc func mergeStreamWindows(_ sender: Any?) {
        guard let window = tabForKeyWindow()?.window ?? tabs.values.first?.window else { return }
        window.mergeAllWindows(nil)
    }

    func validateMenuItem(_ item: NSMenuItem) -> Bool {
        if item.action == #selector(toggleStreamMute(_:)) {
            guard let tab = tabForKeyWindow() else { return false }
            item.title = TabAudio.menuTitle(muted: tab.muted)
            return true
        }
        if item.action == #selector(toggleMuteAll(_:)) {
            item.title = allMuted ? "Unmute All Tabs" : "Mute All Tabs"
            return hasTabs
        }
        if item.action == #selector(mergeStreamWindows(_:)) { return windowCount > 1 }
        return true
    }

    // MARK: quality

    /// Switches an open tab's quality now (used when its per-streamer setting changes).
    func setQuality(_ channel: String, _ quality: StreamQuality) {
        guard let tab = tabs[channel] else { return }
        tab.awaitingAuto = false
        tab.web.evaluateJavaScript(WebConfig.switchQualityScript(quality), completionHandler: nil)
    }

    /// Switches a tab that started at a lower quality to Auto, once you're looking at it:
    /// Twurker is the active app, the tab's window is key, and it's on screen.
    private func checkForAuto(_ channel: String) {
        guard let tab = tabs[channel], tab.awaitingAuto, !pendingMinimize.contains(channel),
              NSApp.isActive, tab.window.isKeyWindow, tab.window.occlusionState.contains(.visible) else { return }
        tab.awaitingAuto = false
        tab.web.evaluateJavaScript(WebConfig.switchQualityScript(.auto), completionHandler: nil)
    }

    private func checkAllForAuto() {
        for c in tabs.keys { checkForAuto(c) }
    }

    // MARK: window delegate

    func windowDidBecomeKey(_ notification: Notification) {
        guard let window = notification.object as? NSWindow else { return }
        markActive(window)
        // A tab dragged out into its own window keeps its tab bar, and so its mute button.
        if let group = window.tabGroup, !group.isTabBarVisible { window.toggleTabBar(nil) }
        if let tab = tabs.values.first(where: { $0.window === window }), tab.awaitingAuto {
            // A short delay, so flicking through tabs doesn't switch each one.
            let channel = tab.channel
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) { [weak self] in self?.checkForAuto(channel) }
        }
    }

    func windowDidResize(_ notification: Notification) { saveFrame(notification) }
    func windowDidMove(_ notification: Notification) { saveFrame(notification) }

    func windowWillClose(_ notification: Notification) {
        guard let window = notification.object as? NSWindow,
              let tab = tabs.values.first(where: { $0.window === window }) else { return }
        window.saveFrame(usingName: Self.frameName)
        tabs.removeValue(forKey: tab.channel)
        lastActive.removeValue(forKey: ObjectIdentifier(window))
        teardown(tab)
        updateAwake()
        if !closingProgrammatically.contains(tab.channel) { onUserClosed?(tab.channel) }
        onChange?()
    }

    // MARK: navigation delegate

    /// Re-applies a tab's mute after each page load, in case the page reset it.
    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        guard let tab = tabs.values.first(where: { $0.web === webView }), tab.muted else { return }
        PageAudio.setMuted(true, in: webView)
    }

    // MARK: helpers

    private func makeTab(_ channel: String, options: TabOptions) -> StreamTab {
        let web = WebConfig.makeWebView(quality: options.quality)
        web.navigationDelegate = self
        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1100, height: 680),
            styleMask: [.titled, .closable, .miniaturizable, .resizable],
            backing: .buffered,
            defer: false
        )
        window.title = "\(channel) · Twurker"
        window.tab.title = channel
        window.tabbingIdentifier = Self.tabbingIdentifier
        window.tabbingMode = .preferred
        window.contentView = web
        window.isReleasedWhenClosed = false
        window.delegate = self

        let tab = StreamTab(
            channel: channel, window: window, web: web, muted: options.muted,
            awaitingAuto: options.autoWhenViewed && options.quality != .auto
        )
        // The mute button lives on the tab only; the tab bar is always shown, even for one tab.
        let button = tab.tabButton
        button.identifier = NSUserInterfaceItemIdentifier(channel)
        button.target = self
        button.action = #selector(muteButtonClicked(_:))
        button.isBordered = false
        button.imagePosition = .imageOnly
        button.setButtonType(.momentaryChange)
        button.frame = NSRect(x: 0, y: 0, width: 18, height: 16)
        window.tab.accessoryView = button

        refreshAudioIndicators(tab)
        return tab
    }

    private func refreshAudioIndicators(_ tab: StreamTab) {
        let tip = TabAudio.tooltip(channel: tab.channel, muted: tab.muted)
        let image = NSImage(systemSymbolName: TabAudio.symbolName(muted: tab.muted), accessibilityDescription: tip)
        tab.tabButton.image = image
        tab.tabButton.toolTip = tip
        tab.tabButton.contentTintColor = tab.muted ? .secondaryLabelColor : .labelColor
    }

    /// One entry per separate stream window: the tab showing in it, and when it was last used.
    private func groups() -> [(shown: NSWindow, recent: Int, tabs: Int)] {
        var seen = Set<ObjectIdentifier>()
        var out: [(shown: NSWindow, recent: Int, tabs: Int)] = []
        for tab in tabs.values.sorted(by: { $0.channel < $1.channel }) {
            let group = tab.window.tabGroup
            let key = group.map(ObjectIdentifier.init) ?? ObjectIdentifier(tab.window)
            guard seen.insert(key).inserted else { continue }
            let members = group?.windows ?? [tab.window]
            let recent = members.map { lastActive[ObjectIdentifier($0)] ?? 0 }.max() ?? 0
            out.append((group?.selectedWindow ?? tab.window, recent, members.count))
        }
        return out
    }

    private func markActive(_ window: NSWindow) {
        activeCounter += 1
        lastActive[ObjectIdentifier(window)] = activeCounter
    }

    private func bringForward(_ window: NSWindow) {
        let shown = window.tabGroup?.selectedWindow ?? window
        if shown.isMiniaturized { shown.deminiaturize(nil) }
        window.tabGroup?.selectedWindow = window
        window.orderFrontRegardless()
        markActive(window)
    }

    private func tabForKeyWindow() -> StreamTab? {
        guard let key = NSApp.keyWindow else { return nil }
        return tabs.values.first { $0.window === key }
    }

    private var placingOverflow = false

    private func saveFrame(_ notification: Notification) {
        guard !placingOverflow, let window = notification.object as? NSWindow,
              tabs.values.contains(where: { $0.window === window }) else { return }
        window.saveFrame(usingName: Self.frameName)
    }

    private func teardown(_ tab: StreamTab) {
        tab.web.navigationDelegate = nil
        tab.web.pauseAllMediaPlayback(completionHandler: nil)
        tab.web.stopLoading()
        tab.web.loadHTMLString("", baseURL: nil)
        tab.window.contentView = nil
    }

    /// Keep the Mac from idle-sleeping while any stream is open.
    private func updateAwake() {
        if !tabs.isEmpty && awakeActivity == nil {
            awakeActivity = ProcessInfo.processInfo.beginActivity(
                options: [.userInitiated, .idleSystemSleepDisabled],
                reason: "Lurking a live Twitch stream"
            )
        } else if tabs.isEmpty, let a = awakeActivity {
            ProcessInfo.processInfo.endActivity(a)
            awakeActivity = nil
        }
    }
}
