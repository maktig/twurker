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
        let live = model.channels.contains { model.states[$0]?.watching == true }
        let image = MenuBarGlyph.image(active: model.isActive)
        image.accessibilityDescription = "Twurker"
        item.button?.image = image
        var tip = model.isActive ? "Twurker: polling" : "Twurker: paused"
        if live { tip += " (lurking a live stream)" }
        tip += "\nClick to turn polling \(model.isActive ? "off" : "on"). Right-click for the menu."
        item.button?.toolTip = tip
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
            mi.toolTip = "Open twitch.tv/\(c) in a lurk window"
            menu.addItem(mi)
        }

        menu.addItem(.separator())
        menu.addItem(action(model.isActive ? "Turn Polling Off" : "Turn Polling On", #selector(togglePolling)))
        menu.addItem(action("Check Now", #selector(checkNow)))

        let freqItem = NSMenuItem(title: "Polling Frequency", action: nil, keyEquivalent: "")
        let sub = NSMenu()
        for f in PollFrequency.allCases {
            let mi = NSMenuItem(title: f.title, action: #selector(setFrequency(_:)), keyEquivalent: "")
            mi.target = self
            mi.tag = f.rawValue
            mi.state = f == model.frequency ? .on : .off
            sub.addItem(mi)
        }
        freqItem.submenu = sub
        menu.addItem(freqItem)

        menu.addItem(.separator())
        menu.addItem(action("About Twurker…", #selector(showAbout)))
        menu.addItem(action("Settings…", #selector(showSettings), key: ","))
        menu.addItem(action("Quit Twurker", #selector(quit), key: "q"))
        return menu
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

    @objc private func togglePolling() { model.setActive(!model.isActive) }
    @objc private func checkNow() { model.checkNow() }
    @objc private func showAbout() { AboutPanel.show() }
    @objc private func showSettings() { openSettings() }
    @objc private func quit() { NSApp.terminate(nil) }

    @objc private func setFrequency(_ sender: NSMenuItem) {
        if let f = PollFrequency(rawValue: sender.tag) { model.frequency = f }
    }

    @objc private func openChannel(_ sender: NSMenuItem) {
        if let c = sender.representedObject as? String { model.windows.open(c) }
    }
}
