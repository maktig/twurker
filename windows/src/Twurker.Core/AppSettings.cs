using System.Text.Json;
using System.Text.Json.Serialization;

namespace Twurker.Core;

/// <summary>Everything Twurker remembers between launches, saved as JSON.</summary>
public sealed class AppSettings
{
    public List<string> Channels { get; set; } = [];
    public int PollMinutes { get; set; } = (int)PollFrequency.Min30;
    public bool StartAtLogin { get; set; } = true;
    public bool ActivateOnLaunch { get; set; } = true;
    public bool StartMinimized { get; set; }
    public bool MuteNewStreams { get; set; }
    public StreamQuality Quality { get; set; } = StreamQuality.Auto;
    public bool AutoQualityWhenViewed { get; set; } = true;
    public bool NotifyLive { get; set; } = true;
    /// <summary>Per-streamer settings; streamers left at the defaults aren't stored.</summary>
    public Dictionary<string, ChannelPrefs> ChannelPrefs { get; set; } = [];
    public WatchLog WatchLog { get; set; } = new();
    /// <summary>Last stream window position, in screen pixels.</summary>
    public WindowBounds? StreamWindow { get; set; }

    [JsonIgnore]
    public PollFrequency Frequency
    {
        get => PollFrequencyInfo.FromMinutes(PollMinutes);
        set => PollMinutes = (int)value;
    }

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Reads settings, falling back to defaults for a missing or broken file
    /// (and for any setting it doesn't mention).</summary>
    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new AppSettings();
            return Parse(File.ReadAllText(path));
        }
        catch (IOException) { return new AppSettings(); }
        catch (UnauthorizedAccessException) { return new AppSettings(); }
    }

    public static AppSettings Parse(string json)
    {
        AppSettings s;
        try { s = JsonSerializer.Deserialize<AppSettings>(json, Json) ?? new AppSettings(); }
        catch (JsonException) { return new AppSettings(); }
        s.Channels = s.Channels.Select(ChannelName.Normalize).OfType<string>().Distinct().ToList();
        s.ChannelPrefs = s.ChannelPrefs.Where(kv => kv.Value is { IsDefault: false } && s.Channels.Contains(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value);
        s.WatchLog ??= new WatchLog();
        s.PollMinutes = (int)s.Frequency;
        return s;
    }

    /// <summary>Writes to a temporary file first, so a crash mid-write never leaves a broken file.</summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true);
    }
}

public sealed record WindowBounds(int X, int Y, int Width, int Height, bool Maximized);
