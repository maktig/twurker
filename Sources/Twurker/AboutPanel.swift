import AppKit

/// The standard macOS About panel, with credits.
@MainActor
enum AboutPanel {
    private static let repository = "github.com/maktig/twurker"

    static func show() {
        let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? ""
        NSApp.activate(ignoringOtherApps: true)
        NSApp.orderFrontStandardAboutPanel(options: [
            .applicationIcon: NSApp.applicationIconImage as Any,
            .applicationName: "Twurker",
            .applicationVersion: version,
            .version: "",  // hide the build number in parentheses
            .credits: credits,
        ])
    }

    private static var credits: NSAttributedString {
        let style = NSMutableParagraphStyle()
        style.alignment = .center
        let base: [NSAttributedString.Key: Any] = [
            .font: NSFont.systemFont(ofSize: NSFont.smallSystemFontSize),
            .foregroundColor: NSColor.labelColor,
            .paragraphStyle: style,
        ]
        let text = NSMutableAttributedString()
        func add(_ string: String, link: String? = nil) {
            var attributes = base
            if let link, let url = URL(string: link) { attributes[.link] = url }
            text.append(NSAttributedString(string: string, attributes: attributes))
        }
        add("Twurker (short for Twitch lurker) supports your favorite Twitch streamers: it checks whether they're live, opens their stream automatically, and closes it when the stream ends.\n\n")
        add("Created by Shawn Hurd\n")
        add("shawn@northerncold.net", link: "mailto:shawn@northerncold.net")
        add("\n\nThis application is open source on GitHub\n")
        add(repository, link: "https://\(repository)")
        return text
    }
}
