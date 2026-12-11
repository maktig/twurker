import AppKit
import Combine
import LurkerCore

/// The menu bar icon. Left-click toggles polling on/off (filled bubble = active,
/// outline = paused). Right-click, or Control/Option-click, opens the menu.
@MainActor
final class StatusBarController: NSObject, NSMenuDelegate {
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let model: AppModel
    private let openSettings: () -> Void
    private var cancellable: AnyCancellable?

    init(model: AppModel, openSettings: @escaping () -> Void) {
        self.model = model
        self.openSettings = openSettings
        super.init()
        if let button = item.button {
            button.target = self
            button.action = #selector(clicked(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }
        cancellable = model.objectWillChange.sink { [weak self] _ in
            DispatchQueue.main.async { self?.refreshIcon() }
        }
        refreshIcon()
    }

    private func refreshIcon() {
        let image = MenuBarGlyph.image(active: model.isActive)
        image.accessibilityDescription = "Twurker"
        item.button?.image = image
        item.button?.toolTip = model.isActive
            ? "Twurker: polling on\nClick to turn polling off. Right-click for the menu."
            : "Twurker: polling off\nClick to turn polling on. Right-click for the menu."
    }

    @objc private func clicked(_ sender: Any?) {
        guard let event = NSApp.currentEvent else { return }
        let wantsMenu = event.type == .rightMouseUp
            || event.modifierFlags.contains(.control)
            || event.modifierFlags.contains(.option)
        if wantsMenu {
            showMenu()
        } else {
            model.setActive(!model.isActive)
        }
    }

    private func showMenu() {
        let menu = buildMenu()
        menu.delegate = self
        item.menu = menu
        item.button?.performClick(nil)  // pops the menu up under the icon
    }

    func menuDidClose(_ menu: NSMenu) {
        item.menu = nil  // so the next left-click toggles instead of opening the menu
    }

    private func buildMenu() -> NSMenu {
        let menu = NSMenu()
        menu.autoenablesItems = false

        let header: String
        if model.isActive {
            if let next = model.nextCheck {
                header = "Polling: on · next check \(Self.time.string(from: next))"
            } else {
                header = "Polling: on · checking…"
            }
        } else {
            header = "Polling: off"
        }
        menu.addItem(disabled(header))

        if model.channels.isEmpty {
            menu.addItem(disabled("No streamers. Add some in Settings…"))
        }
        for c in model.channels {
            let status = model.status(of: c)
            let dot = status.hasPrefix("online") ? "🟢" : status == "offline" ? "🔴" : "⚪️"
            let mi = NSMenuItem(title: "\(dot) \(c): \(status)", action: #selector(openChannel(_:)), keyEquivalent: "")
            mi.target = self
            mi.representedObject = c
            mi.toolTip = "Open twitch.tv/\(c) in a Twurker tab"
            menu.addItem(mi)
        }

        if model.windows.hasTabs {
            menu.addItem(.separator())
            let all = action(model.windows.allMuted ? "Unmute All Streams" : "Mute All Streams", #selector(toggleMuteAll), key: "m")
            all.keyEquivalentModifierMask = [.command, .option, .shift]
            menu.addItem(all)
        }
        if model.windows.windowCount > 1 {
            menu.addItem(action("Merge Stream Windows", #selector(mergeWindows)))
        }
        if !model.channels.isEmpty {
            menu.addItem(watchTimeItem())
        }

        menu.addItem(.separator())
        menu.addItem(action(model.isActive ? "Turn Polling Off" : "Turn Polling On", #selector(togglePolling)))
        menu.addItem(action("Check Now", #selector(checkNow)))

        menu.addItem(.separator())
        menu.addItem(action("Settings…", #selector(showSettings), key: ","))
        menu.addItem(action("About Twurker", #selector(showAbout)))
        menu.addItem(.separator())
        menu.addItem(action("Quit Twurker", #selector(quit), key: "q"))
        return menu
    }

    /// "Watch Time This Week" submenu: how long each streamer's tab has been open since the week began.
    private func watchTimeItem() -> NSMenuItem {
        let item = NSMenuItem(title: "Watch Time This Week", action: nil, keyEquivalent: "")
        let sub = NSMenu()
        sub.autoenablesItems = false
        let times = model.channels
            .map { ($0, model.watchTimeThisWeek($0)) }
            .filter { $0.1 >= 60 }
            .sorted { $0.1 > $1.1 }
        if times.isEmpty {
            sub.addItem(disabled("Nothing watched yet this week"))
        } else {
            for (c, t) in times { sub.addItem(disabled("\(c): \(WatchLog.format(t))")) }
            if times.count > 1 {
                sub.addItem(.separator())
                sub.addItem(disabled("Total: \(WatchLog.format(times.reduce(0) { $0 + $1.1 }))"))
            }
        }
        item.submenu = sub
        return item
    }

    private static let time: DateFormatter = {
        let f = DateFormatter()
        f.timeStyle = .short
        f.dateStyle = .none
        return f
    }()

    private func disabled(_ title: String) -> NSMenuItem {
        let mi = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        mi.isEnabled = false
        return mi
    }

    private func action(_ title: String, _ sel: Selector, key: String = "") -> NSMenuItem {
        let mi = NSMenuItem(title: title, action: sel, keyEquivalent: key)
        mi.target = self
        return mi
    }

    @objc private func toggleMuteAll() { model.windows.toggleMuteAll(nil) }
    @objc private func mergeWindows() { model.windows.mergeStreamWindows(nil) }
    @objc private func togglePolling() { model.setActive(!model.isActive) }
    @objc private func checkNow() { model.checkNow() }
    @objc private func showAbout() { AboutPanel.show() }
    @objc private func showSettings() { openSettings() }
    @objc private func quit() { NSApp.terminate(nil) }

    @objc private func openChannel(_ sender: NSMenuItem) {
        if let c = sender.representedObject as? String { model.openStream(c) }
    }
}
