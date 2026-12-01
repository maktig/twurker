import AppKit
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
            for (name, sel, key) in entries { menu.addItem(withTitle: name, action: sel, keyEquivalent: key) }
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
        return main
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var statusBar: StatusBarController?
    private var settingsWindow: NSWindow?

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
            let window = NSWindow(contentViewController: NSHostingController(rootView: view))
            window.title = "Twurker Settings"
            window.styleMask = [.titled, .closable]
            window.isReleasedWhenClosed = false
            window.center()
            settingsWindow = window
        }
        TwitchAccount.shared.refresh()
        NSApp.activate(ignoringOtherApps: true)
        settingsWindow?.makeKeyAndOrderFront(nil)
    }
}
