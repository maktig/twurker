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

    static func makeWebView() -> WKWebView {
        let web = WKWebView(frame: NSRect(x: 0, y: 0, width: 1100, height: 680), configuration: shared)
        web.customUserAgent = PageLiveChecker.userAgent
        web.allowsBackForwardNavigationGestures = true
        return web
    }
}

/// One window per live streamer. We only ever close windows we opened.
@MainActor
final class StreamWindowManager: NSObject, NSWindowDelegate {
    private var windows: [String: NSWindow] = [:]
    private var closingProgrammatically = Set<String>()
    private var pendingMinimize = Set<String>()
    private var awakeActivity: NSObjectProtocol?
    var onUserClosed: ((String) -> Void)?

    func isOpen(_ channel: String) -> Bool { windows[channel] != nil }

    /// `minimized` shows the window briefly so playback can start, then sends it to the Dock.
    func open(_ channel: String, minimized: Bool = false) {
        if let existing = windows[channel] {
            if !minimized {
                pendingMinimize.remove(channel)
                if existing.isMiniaturized { existing.deminiaturize(nil) }
            }
            existing.orderFrontRegardless()
            return
        }
        guard let url = URL(string: "https://www.twitch.tv/\(channel)") else { return }
        let web = WebConfig.makeWebView()
        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1100, height: 680),
            styleMask: [.titled, .closable, .miniaturizable, .resizable],
            backing: .buffered,
            defer: false
        )
        window.title = "\(channel) · Twurker"
        window.contentView = web
        window.isReleasedWhenClosed = false
        window.delegate = self
        if !window.setFrameUsingName("stream-\(channel)") {
            window.center()
            window.setFrameOrigin(NSPoint(
                x: window.frame.origin.x + CGFloat(windows.count * 40),
                y: window.frame.origin.y - CGFloat(windows.count * 40)
            ))
        }
        window.setFrameAutosaveName("stream-\(channel)")
        windows[channel] = window
        web.load(URLRequest(url: url))
        window.orderFrontRegardless()  // show it without stealing keyboard focus
        updateAwake()
        if minimized {
            pendingMinimize.insert(channel)
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self, weak window] in
                guard let self, let window, self.windows[channel] === window,
                      self.pendingMinimize.remove(channel) != nil else { return }
                window.miniaturize(nil)
            }
        } else {
            pendingMinimize.remove(channel)
        }
    }

    func close(_ channel: String) {
        guard let window = windows.removeValue(forKey: channel) else { return }
        closingProgrammatically.insert(channel)
        teardown(window)
        window.close()
        closingProgrammatically.remove(channel)
        updateAwake()
    }

    func closeAll() {
        for c in Array(windows.keys) { close(c) }
    }

    func windowWillClose(_ notification: Notification) {
        guard let window = notification.object as? NSWindow,
              let channel = windows.first(where: { $0.value === window })?.key else { return }
        windows.removeValue(forKey: channel)
        teardown(window)
        updateAwake()
        if !closingProgrammatically.contains(channel) { onUserClosed?(channel) }
    }

    private func teardown(_ window: NSWindow) {
        guard let web = window.contentView as? WKWebView else { return }
        web.pauseAllMediaPlayback(completionHandler: nil)
        web.stopLoading()
        web.loadHTMLString("", baseURL: nil)
        window.contentView = nil
    }

    /// Keep the Mac from idle-sleeping while any stream is open.
    private func updateAwake() {
        if !windows.isEmpty && awakeActivity == nil {
            awakeActivity = ProcessInfo.processInfo.beginActivity(
                options: [.userInitiated, .idleSystemSleepDisabled],
                reason: "Lurking a live Twitch stream"
            )
        } else if windows.isEmpty, let a = awakeActivity {
            ProcessInfo.processInfo.endActivity(a)
            awakeActivity = nil
        }
    }
}
