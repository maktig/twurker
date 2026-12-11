import Foundation

public protocol LiveChecking: Sendable {
    /// `true` live, `false` offline, `nil` unknown (network error, odd response).
    func isLive(_ channel: String) async -> Bool?
}

/// Decides with the stream's preview image: Twitch serves a real image while a channel is live
/// and redirects to a "404_preview" placeholder when it is offline. The channel page's JSON-LD
/// lags in both directions (it can say "live" ~20 minutes after a stream ends, and it can miss a
/// live stream entirely, as seen with willneff on 2026-12-11), so it is only a fallback when the
/// preview check itself fails.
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
        guard let enc = channel.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed) else { return nil }
        if let live = await previewSaysLive(enc) { return live }
        return await pageSaysLive(channel, enc)
    }

    /// `nil` when the preview can't be checked (network error, non-2xx status).
    private func previewSaysLive(_ channel: String) async -> Bool? {
        guard let url = Self.previewURL(channel: channel, width: Int.random(in: 81...320)) else { return nil }
        let request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalAndRemoteCacheData)
        guard let (_, response) = try? await session.data(for: request),
              let http = response as? HTTPURLResponse, (200..<300).contains(http.statusCode),
              let final = http.url else { return nil }
        return !Self.previewSaysOffline(finalURL: final)
    }

    private func pageSaysLive(_ channel: String, _ enc: String) async -> Bool? {
        guard let url = URL(string: "https://www.twitch.tv/\(enc)"),
              let (data, response) = try? await session.data(from: url),
              let http = response as? HTTPURLResponse, http.statusCode == 200 else { return nil }
        return LiveParser.parse(html: String(decoding: data, as: UTF8.self), channel: channel)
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
