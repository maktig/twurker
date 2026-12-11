import AppKit

/// The release notes page bundled in the app (built from docs/changelog.html),
/// or the copy on GitHub when running outside the app bundle.
@MainActor
enum ReleaseNotes {
    private static let onlineURL = URL(string: "https://github.com/maktig/twurker/blob/main/mac/docs/changelog.html")!

    /// Opens the release notes in the default browser. The bundled page is copied to a
    /// temporary folder first, so the browser can read it; if that fails, the GitHub copy opens.
    static func open() {
        guard let bundled = Bundle.main.url(forResource: "changelog", withExtension: "html") else {
            NSWorkspace.shared.open(onlineURL)
            return
        }
        let copy = FileManager.default.temporaryDirectory.appendingPathComponent("Twurker Release Notes.html")
        do {
            try? FileManager.default.removeItem(at: copy)
            try FileManager.default.copyItem(at: bundled, to: copy)
        } catch {
            NSWorkspace.shared.open(onlineURL)
            return
        }
        guard let browser = NSWorkspace.shared.urlForApplication(toOpen: onlineURL) else {
            if !NSWorkspace.shared.open(copy) { NSWorkspace.shared.open(onlineURL) }
            return
        }
        NSWorkspace.shared.open([copy], withApplicationAt: browser, configuration: NSWorkspace.OpenConfiguration()) { _, error in
            if error != nil {
                DispatchQueue.main.async { NSWorkspace.shared.open(onlineURL) }
            }
        }
    }
}
