import AppKit
import UserNotifications

private let liveCategory = "live"
private let watchActionID = "watch"

/// "<streamer> is live" notifications, with a Watch button that opens the stream's tab.
@MainActor
final class LiveNotifier: NSObject, UNUserNotificationCenterDelegate {
    /// Called with the streamer's name when you click Watch (or the notification itself).
    var onWatch: ((String) -> Void)?

    /// nil when running outside an app bundle (e.g. `swift run`), where notifications can't work.
    private var center: UNUserNotificationCenter? {
        Bundle.main.bundleIdentifier == nil ? nil : UNUserNotificationCenter.current()
    }

    func setUp() {
        guard let center else { return }
        center.delegate = self
        let watch = UNNotificationAction(identifier: watchActionID, title: "Watch", options: [.foreground])
        center.setNotificationCategories([
            UNNotificationCategory(identifier: liveCategory, actions: [watch], intentIdentifiers: [])
        ])
    }

    /// Asks macOS for permission the first time; afterwards this does nothing visible.
    func requestPermission() {
        center?.requestAuthorization(options: [.alert, .sound]) { granted, error in
            if let error { NSLog("Twurker: notification permission error: %@", error.localizedDescription) }
            else if !granted { NSLog("Twurker: notifications not allowed") }
        }
    }

    func postLive(_ channel: String, opened: Bool) {
        guard let center else { return }
        let content = UNMutableNotificationContent()
        content.title = "\(channel) is live"
        content.body = opened ? "The stream is open in Twurker." : "Click Watch to open the stream."
        content.sound = .default
        content.categoryIdentifier = liveCategory
        content.userInfo = ["channel": channel]
        let request = UNNotificationRequest(identifier: "live-\(channel)", content: content, trigger: nil)
        center.add(request) { error in
            if let error { NSLog("Twurker: couldn't post notification: %@", error.localizedDescription) }
        }
    }

    // Show banners even while Twurker is the active app.
    nonisolated func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification,
        withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void
    ) {
        completionHandler([.banner, .sound])
    }

    nonisolated func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        didReceive response: UNNotificationResponse,
        withCompletionHandler completionHandler: @escaping () -> Void
    ) {
        let action = response.actionIdentifier
        let channel = response.notification.request.content.userInfo["channel"] as? String
        if let channel, action == watchActionID || action == UNNotificationDefaultActionIdentifier {
            Task { @MainActor in self.onWatch?(channel) }
        }
        completionHandler()
    }
}
