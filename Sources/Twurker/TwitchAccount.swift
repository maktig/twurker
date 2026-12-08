import AppKit
import WebKit

/// Twitch sign-in lives in the app's own WebKit cookie store (shared with the
/// stream windows). We never see or store the password.
@MainActor
final class TwitchAccount: NSObject, ObservableObject, WKNavigationDelegate, NSWindowDelegate, WKHTTPCookieStoreObserver {
    static let shared = TwitchAccount()

    @Published private(set) var username: String?
    @Published private(set) var isSignedIn = false
    private var signInWindow: NSWindow?

    private var cookieStore: WKHTTPCookieStore { WebConfig.shared.websiteDataStore.httpCookieStore }

    private override init() {
        super.init()
        cookieStore.add(self)
        refresh()
    }

    func refresh() {
        cookieStore.getAllCookies { [weak self] cookies in
            let tw = cookies.filter { $0.domain.hasSuffix("twitch.tv") }
            let signedIn = tw.contains { $0.name == "auth-token" && !$0.value.isEmpty }
            let login = tw.first { $0.name == "login" }?.value
            Task { @MainActor in
                guard let self else { return }
                self.isSignedIn = signedIn
                self.username = signedIn ? (login?.removingPercentEncoding ?? login) : nil
                if signedIn, let w = self.signInWindow {
                    // Signed in: close the sign-in window shortly after.
                    DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { w.close() }
                }
            }
        }
    }

    func showSignIn() {
        if let w = signInWindow {
            NSApp.activate(ignoringOtherApps: true)
            w.makeKeyAndOrderFront(nil)
            return
        }
        let web = WebConfig.makeWebView()
        web.navigationDelegate = self
        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 520, height: 720),
            styleMask: [.titled, .closable, .resizable],
            backing: .buffered,
            defer: false
        )
        window.title = "Sign in to Twitch"
        window.tabbingMode = .disallowed  // never tab in with stream windows
        window.contentView = web
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.center()
        signInWindow = window
        web.load(URLRequest(url: URL(string: "https://www.twitch.tv/login")!))
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    func signOut() {
        let store = WebConfig.shared.websiteDataStore
        let types = WKWebsiteDataStore.allWebsiteDataTypes()
        store.fetchDataRecords(ofTypes: types) { [weak self] records in
            let twitch = records.filter { $0.displayName.lowercased().contains("twitch") }
            store.removeData(ofTypes: types, for: twitch) {
                Task { @MainActor in self?.refresh() }
            }
        }
    }

    // MARK: delegates

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) { refresh() }

    nonisolated func cookiesDidChange(in cookieStore: WKHTTPCookieStore) {
        Task { @MainActor in self.refresh() }
    }

    func windowWillClose(_ notification: Notification) {
        guard let w = notification.object as? NSWindow, w === signInWindow else { return }
        (w.contentView as? WKWebView)?.stopLoading()
        w.contentView = nil
        signInWindow = nil
        refresh()
    }
}
