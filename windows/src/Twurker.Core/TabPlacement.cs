namespace Twurker.Core;

/// <summary>Where a newly opened stream goes: as a tab in an existing stream window, or a window of its own.</summary>
public static class TabPlacement
{
    /// <summary>One existing stream window (a group of tabs).</summary>
    /// <param name="Minimized">The window is minimized to the taskbar.</param>
    /// <param name="LastActive">Higher means used more recently.</param>
    /// <param name="Tabs">How many tabs the window holds.</param>
    public readonly record struct Candidate(bool Minimized, int LastActive, int Tabs = 1);

    /// <summary>A window with this many tabs is full: the next stream opens in a new window.</summary>
    public const int MaxTabsPerWindow = 5;

    /// <summary>Index of the window the new tab should join, or null when there is none with room
    /// (open a new window). An on-screen window wins over a minimized one; after that, the most recently used.</summary>
    public static int? Host(IReadOnlyList<Candidate> candidates)
    {
        int? best = null;
        for (var i = 0; i < candidates.Count; i++)
        {
            if (candidates[i].Tabs >= MaxTabsPerWindow) continue;
            if (best is not int b) { best = i; continue; }
            var x = candidates[i];
            var y = candidates[b];
            if (x.Minimized != y.Minimized ? !x.Minimized : x.LastActive > y.LastActive) best = i;
        }
        return best;
    }
}

/// <summary>Labels and icons for a stream tab's mute toggle.</summary>
public static class TabAudio
{
    /// <summary>Segoe Fluent Icons / Segoe MDL2 Assets glyphs: Volume and Mute.</summary>
    public static string Glyph(bool muted) => muted ? "\uE74F" : "\uE767";

    public static string MenuTitle(bool muted) => muted ? "Unmute Tab" : "Mute Tab";

    public static string Tooltip(string channel, bool muted) =>
        muted ? $"{channel} is muted. Click to unmute." : $"Click to mute {channel}.";
}

/// <summary>The status line shown for a streamer in the tray menu and Settings.</summary>
public static class ChannelStatus
{
    public static string Describe(bool pollingOn, bool checking, ChannelState? state, bool tabOpen, bool tabMuted, bool autoOpen)
    {
        if (!pollingOn) return "paused";
        if (state?.LastResult is not bool last) return checking ? "checking…" : "not checked yet";
        if (state.ConfirmingOffline) return "offline, confirming…";
        if (state.Watching)
        {
            if (!tabOpen) return autoOpen ? "online (tab closed)" : "online";
            return tabMuted ? "online (muted)" : "online";
        }
        return last ? "online" : "offline";
    }

    public static bool IsOnline(string status) => status.StartsWith("online", StringComparison.Ordinal);
}
