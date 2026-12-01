import Foundation

public protocol LiveChecking: Sendable {
    /// `true` live, `false` offline, `nil` unknown (network error, odd response).
    func isLive(_ channel: String) async -> Bool?
}

/// Fetches https://www.twitch.tv/<channel> and parses its JSON-LD. After a stream ends, Twitch
/// can keep serving a page that says "live" for about 20 minutes, so a "live" page is
/// confirmed with the stream's preview image, which disappears much sooner.
public struct PageLiveChecker: LiveChecking {
    public static let userAgent =
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 "
        + "(KHTML, like Gecko) Version/18.0 Safari/605.1.15"

    let session: URLSession

    public init(session: URLSession? = nil) {
        if let session {
            self.session = session
        } else {
            let cfg = URLSessionConfiguration.ephemeral
            cfg.timeoutIntervalForRequest = 20
            cfg.httpAdditionalHeaders = [
                "User-Agent": Self.userAgent,
                "Accept-Language": "en-US,en;q=0.9",
            ]
            self.session = URLSession(configuration: cfg)
        }
    }

    public func isLive(_ channel: String) async -> Bool? {
        guard let enc = channel.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed),
              let url = URL(string: "https://www.twitch.tv/\(enc)") else { return nil }
        do {
            let (data, response) = try await session.data(from: url)
            guard let http = response as? HTTPURLResponse, http.statusCode == 200 else { return nil }
            let html = String(decoding: data, as: UTF8.self)
            let pageSays = LiveParser.parse(html: html, channel: channel)
            guard pageSays == true else { return pageSays }
        } catch {
            return nil
        }
        return await !previewIsMissing(enc)
    }

    /// True only if Twitch clearly has no preview image; any error trusts the page.
    private func previewIsMissing(_ channel: String) async -> Bool {
        guard let url = Self.previewURL(channel: channel, width: Int.random(in: 81...320)) else { return false }
        let request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalAndRemoteCacheData)
        guard let (_, response) = try? await session.data(for: request),
              let final = response.url else { return false }
        return Self.previewSaysOffline(finalURL: final)
    }

    /// Twitch's CDN caches the "no preview" redirect for 15 minutes and ignores query strings,
    /// but each image size is cached separately, so callers vary the width.
    public static func previewURL(channel: String, width: Int) -> URL? {
        URL(string: "https://static-cdn.jtvnw.net/previews-ttv/live_user_\(channel.lowercased())-\(width)x\(width * 9 / 16).jpg")
    }

    /// Offline channels' previews redirect to a "404_preview" placeholder.
    public static func previewSaysOffline(finalURL: URL) -> Bool {
        finalURL.path.contains("/404_preview")
    }
}
