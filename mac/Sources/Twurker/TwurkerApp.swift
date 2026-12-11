import AppKit
import Combine
import SwiftUI

// Plain AppKit entry point: a SwiftUI `Settings { EmptyView() }` placeholder scene is shown
// as a blank window at launch on macOS 27. (LSUIElement in Info.plist hides the Dock icon.)
@main
@MainActor
enum TwurkerApp {
    private static let delegate = AppDelegate()  // NSApplication.delegate is weak

    static func main() {
        let app = NSApplication.shared
        app.delegate = delegate
        app.mainMenu = makeMainMenu()
        app.run()
    }

    /// Never visible, but its key equivalents make Cmd-C/V/X/A/Z/W/Q work in our windows.
    private static func makeMainMenu() -> NSMenu {
        let main = NSMenu()
        func add(_ title: String, _ entries: [(String, Selector, String)]) {
            let menu = NSMenu(title: title)
            for (name, sel, key) in entries {
                let item = menu.addItem(withTitle: name, action: sel, keyEquivalent: key.lowercased())
                if key != key.lowercased() { item.keyEquivalentModifierMask = [.command, .shift] }
            }
            let item = NSMenuItem()
            item.submenu = menu
            main.addItem(item)
        }
        add("Twurker", [("Quit Twurker", #selector(NSApplication.terminate(_:)), "q")])
        add("File", [("Close", #selector(NSWindow.performClose(_:)), "w")])
        add("Edit", [
            ("Undo", Selector(("undo:")), "z"),
            ("Redo", Selector(("redo:")), "Z"),
            ("Cut", #selector(NSText.cut(_:)), "x"),
            ("Copy", #selector(NSText.copy(_:)), "c"),
            ("Paste", #selector(NSText.paste(_:)), "v"),
            ("Select All", #selector(NSText.selectAll(_:)), "a"),
        ])
        add("Window", [
            ("Minimize", #selector(NSWindow.performMiniaturize(_:)), "m"),
            ("Mute Tab", #selector(StreamWindowManager.toggleStreamMute(_:)), "M"),
            ("Show Previous Tab", #selector(NSWindow.selectPreviousTab(_:)), "{"),
            ("Show Next Tab", #selector(NSWindow.selectNextTab(_:)), "}"),
            ("Move Tab to New Window", #selector(NSWindow.moveTabToNewWindow(_:)), ""),
            ("Merge All Windows", #selector(NSWindow.mergeAllWindows(_:)), ""),
        ])
        if let window = main.items.last?.submenu {
            let muteAll = NSMenuItem(title: "Mute All Tabs", action: #selector(StreamWindowManager.toggleMuteAll(_:)), keyEquivalent: "m")
            muteAll.keyEquivalentModifierMask = [.command, .option, .shift]
            window.insertItem(muteAll, at: 2)
        }
        return main
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var statusBar: StatusBarController?
    private var settingsWindow: NSWindow?
    private var settingsResize: AnyCancellable?

    func applicationDidFinishLaunching(_ notification: Notification) {
        // Single instance: if another copy is already running, quit this one.
        if let id = Bundle.main.bundleIdentifier {
            let me = NSRunningApplication.current.processIdentifier
            let others = NSRunningApplication.runningApplications(withBundleIdentifier: id)
                .filter { $0.processIdentifier != me }
            if !others.isEmpty {
                NSApp.terminate(nil)
                return
            }
        }
        NSApp.setActivationPolicy(.accessory)

        let model = AppModel.shared
        statusBar = StatusBarController(model: model) { [weak self] in self?.showSettings() }
        model.launch()
    }

    func applicationWillTerminate(_ notification: Notification) {
        AppModel.shared.shutdown()
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }

    func showSettings() {
        if settingsWindow == nil {
            let view = SettingsView(model: AppModel.shared, account: TwitchAccount.shared)
            let host = NSHostingController(rootView: view)
            host.sizingOptions = []  // the window's height is set by fitSettingsWindow
            let window = NSWindow(contentViewController: host)
            window.title = L.t("settings.title")
            window.styleMask = [.titled, .closable]
            window.isReleasedWhenClosed = false
            window.tabbingMode = .disallowed  // never tab in with stream windows
            settingsWindow = window
            // Adding or removing a streamer, or signing in or out, changes the content's height.
            settingsResize = AppModel.shared.objectWillChange
                .merge(with: TwitchAccount.shared.objectWillChange)
                .debounce(for: .milliseconds(50), scheduler: RunLoop.main)
                .sink { [weak self] _ in self?.fitSettingsWindow() }
            fitSettingsWindow()
            window.center()
        }
        TwitchAccount.shared.refresh()
        NSApp.activate(ignoringOtherApps: true)
        fitSettingsWindow()
        settingsWindow?.makeKeyAndOrderFront(nil)
    }

    /// Sizes Settings to its content, but no taller than the screen it's on (less a margin);
    /// past that, the form scrolls. Keeps the window's top edge where it was, and all of it
    /// on screen.
    private func fitSettingsWindow() {
        guard let window = settingsWindow,
              let area = (window.screen ?? NSScreen.main)?.visibleFrame else { return }
        let probe = NSHostingView(rootView: SettingsView(model: AppModel.shared, account: TwitchAccount.shared)
            .fixedSize(horizontal: false, vertical: true))
        let contentHeight = probe.fittingSize.height
        let chrome = window.frame.height - window.contentLayoutRect.height
        let height = min(contentHeight + chrome, area.height - 40)
        var frame = window.frame
        frame.origin.y += frame.height - height
        frame.size = NSSize(width: SettingsView.width, height: height)
        frame.origin.x = min(max(frame.minX, area.minX), area.maxX - frame.width)
        frame.origin.y = min(max(frame.minY, area.minY), area.maxY - frame.height)
        if frame != window.frame { window.setFrame(frame, display: true) }
    }
}
