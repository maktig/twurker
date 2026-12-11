using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Twurker.Core;

/// <summary>Video quality a stream tab asks Twitch's player for.</summary>
[JsonConverter(typeof(StreamQualityConverter))]
public enum StreamQuality { Auto, P1080, P720, P480 }

public static class StreamQualityInfo
{
    public static readonly StreamQuality[] All = [StreamQuality.Auto, StreamQuality.P1080, StreamQuality.P720, StreamQuality.P480];

    /// <summary>Value for the video-quality key Twitch's player reads from localStorage when it
    /// starts. Twitch accepts a bare resolution ("720p") and picks 720p30 or 720p60.</summary>
    public static string StorageValue(this StreamQuality q) => q switch
    {
        StreamQuality.P1080 => "1080p",
        StreamQuality.P720 => "720p",
        StreamQuality.P480 => "480p",
        _ => "auto",
    };

    public static string Title(this StreamQuality q) => q == StreamQuality.Auto ? "Auto" : q.StorageValue();

    public static StreamQuality? Parse(string? s) => All.Cast<StreamQuality?>().FirstOrDefault(q => q!.Value.StorageValue() == s);
}

/// <summary>Unknown values read as Auto.</summary>
public sealed class StreamQualityConverter : JsonConverter<StreamQuality>
{
    public override StreamQuality Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String ? StreamQualityInfo.Parse(reader.GetString()) ?? StreamQuality.Auto : StreamQuality.Auto;

    public override void Write(Utf8JsonWriter writer, StreamQuality value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.StorageValue());
}

/// <summary>Unknown values read as "use the default" (null).</summary>
public sealed class OptionalStreamQualityConverter : JsonConverter<StreamQuality?>
{
    public override bool HandleNull => true;

    public override StreamQuality? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String ? StreamQualityInfo.Parse(reader.GetString()) : null;

    public override void Write(Utf8JsonWriter writer, StreamQuality? value, JsonSerializerOptions options)
    {
        if (value is StreamQuality q) writer.WriteStringValue(q.StorageValue());
        else writer.WriteNullValue();
    }
}

/// <summary>Per-streamer sound choice.</summary>
[JsonConverter(typeof(ChannelMuteConverter))]
public enum ChannelMute { UseDefault, Muted, Unmuted }

public static class ChannelMuteInfo
{
    public static readonly ChannelMute[] All = [ChannelMute.UseDefault, ChannelMute.Muted, ChannelMute.Unmuted];

    public static string Title(this ChannelMute m) => m switch
    {
        ChannelMute.Muted => "Always start muted",
        ChannelMute.Unmuted => "Always start with sound",
        _ => "Use default",
    };

    internal static string Key(this ChannelMute m) => m switch
    {
        ChannelMute.Muted => "muted",
        ChannelMute.Unmuted => "unmuted",
        _ => "useDefault",
    };
}

public sealed class ChannelMuteConverter : JsonConverter<ChannelMute>
{
    public override ChannelMute Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var s = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        return ChannelMuteInfo.All.FirstOrDefault(m => m.Key() == s, ChannelMute.UseDefault);
    }

    public override void Write(Utf8JsonWriter writer, ChannelMute value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Key());
}

/// <summary>Settings for one streamer. Anything left at its default follows the app-wide setting.</summary>
public sealed record ChannelPrefs
{
    /// <summary>Open a tab automatically when this streamer goes live.</summary>
    public bool AutoOpen { get; init; } = true;
    public ChannelMute Mute { get; init; } = ChannelMute.UseDefault;
    /// <summary>null = use the app-wide quality.</summary>
    [JsonConverter(typeof(OptionalStreamQualityConverter))]
    public StreamQuality? Quality { get; init; }

    [JsonIgnore]
    public bool IsDefault => this == new ChannelPrefs();

    public bool StartsMuted(bool muteNewStreams) => Mute switch
    {
        ChannelMute.Muted => true,
        ChannelMute.Unmuted => false,
        _ => muteNewStreams,
    };

    public StreamQuality QualityOrDefault(StreamQuality global) => Quality ?? global;
}

/// <summary>How long each streamer's tab has been open, by day (local dates).</summary>
public sealed class WatchLog
{
    /// <summary>channel -> "yyyy-MM-dd" -> seconds</summary>
    public Dictionary<string, Dictionary<string, double>> Days { get; set; } = [];

    public static string DayKey(DateTime local) => local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public void Add(double seconds, string channel, DateTime local)
    {
        if (seconds <= 0) return;
        if (!Days.TryGetValue(channel, out var log)) Days[channel] = log = [];
        var key = DayKey(local);
        log[key] = log.GetValueOrDefault(key) + seconds;
    }

    /// <summary>Seconds watched in the calendar week containing <paramref name="now"/>.</summary>
    public double WeekTotal(string channel, DateTime now, DayOfWeek firstDay)
    {
        if (!Days.TryGetValue(channel, out var log)) return 0;
        var back = ((int)now.DayOfWeek - (int)firstDay + 7) % 7;
        var start = now.Date.AddDays(-back);
        double total = 0;
        for (var i = 0; i < 7; i++) total += log.GetValueOrDefault(DayKey(start.AddDays(i)));
        return total;
    }

    /// <summary>Drops days older than <paramref name="keepDays"/> before now, and streamers with nothing left.</summary>
    public void Prune(DateTime now, int keepDays = 35)
    {
        var oldest = DayKey(now.Date.AddDays(-keepDays));
        foreach (var channel in Days.Keys.ToList())
        {
            var kept = Days[channel].Where(kv => string.CompareOrdinal(kv.Key, oldest) >= 0)
                .ToDictionary(kv => kv.Key, kv => kv.Value);  // keys sort as dates
            if (kept.Count == 0) Days.Remove(channel);
            else Days[channel] = kept;
        }
    }

    /// <summary>"3h 12m", "45m", "under 1m".</summary>
    public static string Format(double seconds)
    {
        var minutes = (int)(seconds / 60);
        if (minutes < 1) return "under 1m";
        int h = minutes / 60, m = minutes % 60;
        if (h == 0) return $"{m}m";
        return m == 0 ? $"{h}h" : $"{h}h {m}m";
    }
}
