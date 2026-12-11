import Foundation

/// The labels shared with the Windows app, from shared/strings.json (build.sh copies it into
/// the app's Resources). `L.t("menu.quit")`, or with values: `L.t("menu.openChannel", ["channel": c])`.
enum L {
    private static let table: [String: String] = {
        guard let url = Bundle.main.url(forResource: "strings", withExtension: "json"),
              let data = try? Data(contentsOf: url),
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            assertionFailure("strings.json is missing from the app bundle")
            return [:]
        }
        var out: [String: String] = [:]
        for (key, value) in json {
            if let text = value as? String {
                out[key] = text
            } else if let perPlatform = value as? [String: String], let text = perPlatform["mac"] {
                out[key] = text
            }
        }
        return out
    }()

    static func t(_ key: String, _ values: [String: String] = [:]) -> String {
        guard var text = table[key] else {
            assertionFailure("No label for \(key) in strings.json")
            return key
        }
        for (name, value) in values { text = text.replacingOccurrences(of: "{\(name)}", with: value) }
        return text
    }
}
