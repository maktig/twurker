using System.Reflection;
using System.Text.Json;

namespace Twurker;

/// <summary>The labels shared with the macOS app, from shared/strings.json (embedded in the exe).
/// <c>L.T("menu.quit")</c>, or with values: <c>L.T("menu.openChannel", ("channel", c))</c>.</summary>
internal static class L
{
    private static readonly Dictionary<string, string> Table = Load();

    private static Dictionary<string, string> Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("strings.json")
            ?? throw new InvalidOperationException("strings.json is missing from the app");
        using var doc = JsonDocument.Parse(stream);
        var table = new Dictionary<string, string>();
        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            if (entry.Value.ValueKind == JsonValueKind.String)
                table[entry.Name] = entry.Value.GetString()!;
            else if (entry.Value.ValueKind == JsonValueKind.Object && entry.Value.TryGetProperty("windows", out var text))
                table[entry.Name] = text.GetString()!;
        }
        return table;
    }

    public static string T(string key, params (string name, string value)[] values)
    {
        if (!Table.TryGetValue(key, out var text))
        {
            System.Diagnostics.Debug.Fail($"No label for {key} in strings.json");
            return key;
        }
        foreach (var (name, value) in values) text = text.Replace("{" + name + "}", value);
        return text;
    }
}
