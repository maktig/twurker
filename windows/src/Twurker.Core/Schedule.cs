namespace Twurker.Core;

public enum PollFrequency { Min5 = 5, Min10 = 10, Min15 = 15, Min30 = 30, Hour1 = 60 }

public static class PollFrequencyInfo
{
    public static readonly PollFrequency[] All =
        [PollFrequency.Min5, PollFrequency.Min10, PollFrequency.Min15, PollFrequency.Min30, PollFrequency.Hour1];

    public static double Seconds(this PollFrequency f) => (int)f * 60.0;
    public static string Title(this PollFrequency f) => f == PollFrequency.Hour1 ? "1 hour" : $"{(int)f} minutes";

    /// <summary>Saved minutes to a frequency; anything unknown becomes 30 minutes, anything over an hour 1 hour.</summary>
    public static PollFrequency FromMinutes(int minutes)
    {
        minutes = Math.Min(minutes, 60);
        return All.Contains((PollFrequency)minutes) ? (PollFrequency)minutes : PollFrequency.Min30;
    }
}

public static class Schedule
{
    /// <summary>How often to re-check while a stream is live (to notice when it ends).</summary>
    public const double LiveInterval = 60;
    /// <summary>Delay before the second "offline" check that confirms a stream ended.</summary>
    public const double ConfirmInterval = 45;
    /// <summary>Retry delay after a failed check, when nothing is live.</summary>
    public const double ErrorRetry = 300;

    /// <summary>±10% random jitter, capped at ±5 minutes.</summary>
    public static double JitterSpread(double baseSeconds) => Math.Min(baseSeconds * 0.1, 300);

    public static double Jittered(double baseSeconds, Random rng)
    {
        var spread = JitterSpread(baseSeconds);
        return Math.Max(30, baseSeconds + (rng.NextDouble() * 2 - 1) * spread);
    }

    /// <summary>Seconds until the next check, given every channel's state after this round.</summary>
    public static double NextDelay(PollFrequency frequency, IEnumerable<ChannelState> states, bool anyUnknown, Random rng)
    {
        var list = states.ToList();
        if (list.Any(s => s.ConfirmingOffline)) return ConfirmInterval;
        if (list.Any(s => s.Watching)) return Jittered(LiveInterval, rng);
        var normal = Jittered(frequency.Seconds(), rng);
        return anyUnknown ? Math.Min(ErrorRetry, normal) : normal;
    }
}

/// <summary>Normalises what the user types into a channel login ("https://twitch.tv/ExampleStreamer/" -> "examplestreamer").</summary>
public static class ChannelName
{
    public static string? Normalize(string raw)
    {
        var s = raw.Trim().ToLowerInvariant();
        foreach (var prefix in new[] { "https://", "http://", "www.", "twitch.tv/", "@" })
            if (s.StartsWith(prefix, StringComparison.Ordinal)) s = s[prefix.Length..];
        var i = s.IndexOf("twitch.tv/", StringComparison.Ordinal);
        if (i >= 0) s = s[(i + "twitch.tv/".Length)..];
        s = s.Split('/')[0].Split('?')[0];
        var ok = s.Length is >= 3 and <= 25 && s.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');
        return ok ? s : null;
    }

    /// <summary>The streamer list in the order it's shown: A to Z, no duplicates.</summary>
    public static List<string> Sorted(IEnumerable<string> names) =>
        names.Distinct().Order(StringComparer.Ordinal).ToList();
}
