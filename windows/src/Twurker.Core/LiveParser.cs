using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Twurker.Core;

/// <summary>
/// Decides whether a twitch.tv channel page is live from its schema.org JSON-LD.
/// A live channel page carries a BroadcastEvent with "isLiveBroadcast": true (and a rolling
/// endDate ~20-30 min ahead). Offline pages have JSON-LD (profile, VOD highlights) without it.
/// Visible text like "OFFLINE" is ignored.
/// </summary>
public static partial class LiveParser
{
    /// <returns>true live, false offline, null if the page isn't recognisable (captcha, error
    /// page, empty body) so the caller can treat it as unknown.</returns>
    public static bool? Parse(string html, string channel, DateTimeOffset? now = null)
    {
        var at = now ?? DateTimeOffset.UtcNow;
        var sawJson = false;
        foreach (var block in LdJsonBlocks(html))
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(block); }
            catch (JsonException) { continue; }
            using (doc)
            {
                sawJson = true;
                foreach (var node in Walk(doc.RootElement))
                {
                    if (!node.TryGetProperty("isLiveBroadcast", out var flag) || flag.ValueKind != JsonValueKind.True)
                        continue;
                    if (node.TryGetProperty("endDate", out var end) && end.ValueKind == JsonValueKind.String
                        && ParseIso(end.GetString()) is DateTimeOffset endDate)
                    {
                        if (endDate > at) return true;
                    }
                    else
                    {
                        return true;
                    }
                }
            }
        }
        if (sawJson) return false;
        var low = html.ToLowerInvariant();
        if (low.Contains("<html") && low.Contains("twitch.tv") && low.Contains(channel.ToLowerInvariant()))
            return false;
        return null;
    }

    [GeneratedRegex(@"<script[^>]*type=[""']application/ld\+json[""'][^>]*>(.*?)</script>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex LdJsonPattern();

    internal static IEnumerable<string> LdJsonBlocks(string html) =>
        LdJsonPattern().Matches(html).Select(m => m.Groups[1].Value.Trim());

    internal static IEnumerable<JsonElement> Walk(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                yield return e;
                foreach (var p in e.EnumerateObject())
                    foreach (var x in Walk(p.Value)) yield return x;
                break;
            case JsonValueKind.Array:
                foreach (var v in e.EnumerateArray())
                    foreach (var x in Walk(v)) yield return x;
                break;
        }
    }

    internal static DateTimeOffset? ParseIso(string? s) =>
        DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
}
