import AppKit
import SwiftUI

/// Twurker's own About window: icon, name, version with a Release Notes link under it,
/// then the description and credits. Sized to its content, so nothing scrolls.
@MainActor
enum AboutPanel {
    private static var window: NSWindow?

    static func show() {
        if window == nil {
            let host = NSHostingController(rootView: AboutView())
            let w = NSWindow(contentViewController: host)
            w.title = ""
            w.styleMask = [.titled, .closable, .fullSizeContentView]
            w.titlebarAppearsTransparent = true
            w.isMovableByWindowBackground = true
            w.isReleasedWhenClosed = false
            w.tabbingMode = .disallowed
            w.center()
            window = w
        }
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }
}

private struct AboutView: View {
    private static let repository = "github.com/maktig/twurker"
    private let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? ""

    var body: some View {
        VStack(spacing: 6) {
            Image(nsImage: NSApp.applicationIconImage)
                .resizable()
                .frame(width: 96, height: 96)
            Text("Twurker").font(.title2.bold())
            Text("Version \(version)").font(.callout).foregroundStyle(.secondary)
            Button("Release Notes") { ReleaseNotes.open() }
                .buttonStyle(.link)
                .font(.callout)

            Text("Twurker, short for Twitch lurker, is a macOS menu bar app that checks to see when your favorite Twitch streamers are live and automatically launches their stream")
                .font(.callout)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.top, 10)

            VStack(spacing: 2) {
                Text("Created by Shawn Hurd")
                Link("shawn@northerncold.net", destination: URL(string: "mailto:shawn@northerncold.net")!)
            }
            .font(.callout)
            .padding(.top, 8)

            VStack(spacing: 2) {
                Text("This application is open source on GitHub")
                Link(Self.repository, destination: URL(string: "https://\(Self.repository)")!)
            }
            .font(.callout)
            .padding(.top, 8)
        }
        .padding(.horizontal, 28)
        .padding(.top, 8)
        .padding(.bottom, 24)
        .frame(width: 340)
        .fixedSize(horizontal: false, vertical: true)
    }
}
