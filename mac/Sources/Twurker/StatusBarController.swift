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
        item.button?.toolTip = L.t(model.isActive ? "menu.tooltip.on" : "menu.tooltip.off")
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
                header = L.t("menu.polling.next", ["time": Self.time.string(from: next)])
            } else {
                header = L.t("menu.polling.checking")
            }
        } else {
            header = L.t("menu.polling.off")
        }
        menu.addItem(disabled(header))

        if model.channels.isEmpty {
            menu.addItem(disabled(L.t("menu.noStreamers")))
        }
        // Online streamers first, so they're never tucked into "More Streamers".
        let streamers = model.channels
            .map { (channel: $0, status: model.status(of: $0)) }
            .enumerated()
            .sorted { a, b in
                let x = a.element.status.hasPrefix("online"), y = b.element.status.hasPrefix("online")
                return x != y ? x : a.offset < b.offset
            }
            .map { entry -> NSMenuItem in
                let (c, status) = entry.element
                let dot = status.hasPrefix("online") ? "🟢" : status == "offline" ? "🔴" : "⚪️"
                let mi = NSMenuItem(title: "\(dot) \(c): \(status)", action: #selector(openChannel(_:)), keyEquivalent: "")
                mi.target = self
                mi.representedObject = c
                mi.toolTip = L.t("menu.openChannel", ["channel": c])
                return mi
            }
        addCapped(streamers, to: menu, cap: rowsThatFit(reserved: 14), more: L.t("menu.moreStreamers"))

        if model.windows.hasTabs {
            menu.addItem(.separator())
            let all = action(L.t(model.windows.allMuted ? "menu.unmuteAll" : "menu.muteAll"), #selector(toggleMuteAll), key: "m")
            all.keyEquivalentModifierMask = [.command, .option, .shift]
            menu.addItem(all)
        }
        if model.windows.windowCount > 1 {
            menu.addItem(action(L.t("menu.mergeWindows"), #selector(mergeWindows)))
        }
        if !model.channels.isEmpty {
            menu.addItem(watchTimeItem())
        }

        menu.addItem(.separator())
        menu.addItem(action(L.t(model.isActive ? "menu.pollingOff" : "menu.pollingOn"), #selector(togglePolling)))
        menu.addItem(action(L.t("menu.checkNow"), #selector(checkNow)))

        menu.addItem(.separator())
        menu.addItem(action(L.t("menu.settings"), #selector(showSettings), key: ","))
        menu.addItem(action(L.t("menu.about"), #selector(showAbout)))
        menu.addItem(.separator())
        menu.addItem(action(L.t("menu.quit"), #selector(quit), key: "q"))
        return menu
    }

    /// "Watch Time This Week" submenu: how long each streamer's tab has been open since the week began.
    private func watchTimeItem() -> NSMenuItem {
        let item = NSMenuItem(title: L.t("menu.watchTime"), action: nil, keyEquivalent: "")
        let sub = NSMenu()
        sub.autoenablesItems = false
        let times = model.channels
            .map { ($0, model.watchTimeThisWeek($0)) }
            .filter { $0.1 >= 60 }
            .sorted { $0.1 > $1.1 }
        if times.isEmpty {
            sub.addItem(disabled(L.t("menu.watchTime.none")))
        } else {
            let rows = times.map { disabled("\($0.0): \(WatchLog.format($0.1))") }
            addCapped(rows, to: sub, cap: rowsThatFit(reserved: 3), more: L.t("menu.more"))
            if times.count > 1 {
                sub.addItem(.separator())
                sub.addItem(disabled(L.t("menu.watchTime.total", ["time": WatchLog.format(times.reduce(0) { $0 + $1.1 })])))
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

    /// How many menu rows fit in 85% of the screen's height, leaving room for `reserved` other
    /// rows, so the menu never runs off the screen (the same rule as the Windows tray menu).
    private func rowsThatFit(reserved: Int) -> Int {
        let screen = item.button?.window?.screen ?? NSScreen.main
        let height = screen?.visibleFrame.height ?? 800
        let row: CGFloat = 24  // a standard menu row, in points
        return max(5, Int(height * 0.85 / row) - reserved)
    }

    /// Adds up to `cap` items; the rest go into a "More (n)" submenu, which is capped the same way.
    private func addCapped(_ items: [NSMenuItem], to menu: NSMenu, cap: Int, more: String) {
        guard items.count > cap else {
            items.forEach(menu.addItem)
            return
        }
        items.prefix(cap - 1).forEach(menu.addItem)
        let rest = Array(items.dropFirst(cap - 1))
        let holder = NSMenuItem(title: "\(more) (\(rest.count))", action: nil, keyEquivalent: "")
        let sub = NSMenu()
        sub.autoenablesItems = false
        addCapped(rest, to: sub, cap: rowsThatFit(reserved: 0), more: more)
        holder.submenu = sub
        menu.addItem(holder)
    }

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
