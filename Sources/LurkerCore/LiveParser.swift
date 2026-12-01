import Foundation

/// Decides whether a twitch.tv channel page is live from its schema.org JSON-LD.
///
/// A live channel page carries a `BroadcastEvent` with `"isLiveBroadcast": true`
/// (and a rolling `endDate` ~20-30 min in the future). Offline pages have JSON-LD
/// (profile, VOD highlights) without it. Visible text like "OFFLINE" is ignored.
public enum LiveParser {
    /// - Returns: `true` live, `false` offline, `nil` if the page isn't recognisable
    ///   (captcha, error page, empty body) so the caller can treat it as unknown.
    public static func parse(html: String, channel: String, now: Date = Date()) -> Bool? {
        var sawJSON = false
        for block in ldJSONBlocks(in: html) {
            guard let data = block.data(using: .utf8),
                  let obj = try? JSONSerialization.jsonObject(with: data, options: [.fragmentsAllowed])
            else { continue }
            sawJSON = true
            for node in walk(obj) where (node["isLiveBroadcast"] as? Bool) == true {
                if let end = node["endDate"] as? String, let endDate = parseISO(end) {
                    if endDate > now { return true }
                } else {
                    return true
                }
            }
        }
        if sawJSON { return false }
        let low = html.lowercased()
        if low.contains("<html") && low.contains("twitch.tv") && low.contains(channel.lowercased()) {
            return false
        }
        return nil
    }

    static func ldJSONBlocks(in html: String) -> [String] {
        let pattern = #"<script[^>]*type=["']application/ld\+json["'][^>]*>(.*?)</script>"#
        guard let re = try? NSRegularExpression(
            pattern: pattern, options: [.caseInsensitive, .dotMatchesLineSeparators]
        ) else { return [] }
        let ns = html as NSString
        return re.matches(in: html, range: NSRange(location: 0, length: ns.length)).map {
            ns.substring(with: $0.range(at: 1)).trimmingCharacters(in: .whitespacesAndNewlines)
        }
    }

    static func walk(_ obj: Any) -> [[String: Any]] {
        var out: [[String: Any]] = []
        if let dict = obj as? [String: Any] {
            out.append(dict)
            for v in dict.values { out += walk(v) }
        } else if let arr = obj as? [Any] {
            for v in arr { out += walk(v) }
        }
        return out
    }

    static func parseISO(_ s: String) -> Date? {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime]
        if let d = f.date(from: s) { return d }
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f.date(from: s)
    }
}
