using Twurker.Core;
using Xunit;

namespace Twurker.Core.Tests;

public class ChannelStateTests
{
    [Fact]
    public void OpensOnceWhenLive()
    {
        var s = new ChannelState();
        Assert.Equal(StreamAction.None, s.Update(false, false));
        Assert.Equal(StreamAction.Open, s.Update(true, false));
        Assert.Equal(StreamAction.None, s.Update(true, true));
        Assert.True(s.Watching);
    }

    [Fact]
    public void ClosesAfterTwoOfflineChecks()
    {
        var s = new ChannelState();
        s.Update(true, false);
        Assert.Equal(StreamAction.None, s.Update(false, true));
        Assert.True(s.ConfirmingOffline);
        Assert.Equal(StreamAction.Close, s.Update(false, true));
        Assert.False(s.Watching);
        Assert.Equal(StreamAction.None, s.Update(false, false));
    }

    [Fact]
    public void OfflineBlipDoesNotClose()
    {
        var s = new ChannelState();
        s.Update(true, false);
        s.Update(false, true);
        Assert.Equal(StreamAction.None, s.Update(true, true));
        Assert.Equal(0, s.OfflineStrikes);
    }

    [Fact]
    public void UnknownNeverChangesState()
    {
        var s = new ChannelState();
        s.Update(true, false);
        var before = s with { };
        Assert.Equal(StreamAction.None, s.Update(null, true));
        Assert.Equal(before, s);
    }

    [Fact]
    public void UserClosedStaysClosedUntilNextStream()
    {
        var s = new ChannelState();
        s.Update(true, false);
        Assert.Equal(StreamAction.None, s.Update(true, false));  // user closed it
        Assert.True(s.UserClosed);
        Assert.Equal(StreamAction.None, s.Update(true, false));
        s.Update(false, false);
        Assert.Equal(StreamAction.Close, s.Update(false, false));
        Assert.Equal(StreamAction.Open, s.Update(true, false));  // next stream
    }
}

public class ChannelStatusTests
{
    private static ChannelState Live()
    {
        var s = new ChannelState();
        s.Update(true, false);
        return s;
    }

    [Fact]
    public void Describe()
    {
        Assert.Equal("paused", ChannelStatus.Describe(false, false, Live(), true, false, true));
        Assert.Equal("checking…", ChannelStatus.Describe(true, true, null, false, false, true));
        Assert.Equal("not checked yet", ChannelStatus.Describe(true, false, null, false, false, true));
        Assert.Equal("online", ChannelStatus.Describe(true, false, Live(), true, false, true));
        Assert.Equal("online (muted)", ChannelStatus.Describe(true, false, Live(), true, true, true));
        Assert.Equal("online (tab closed)", ChannelStatus.Describe(true, false, Live(), false, false, true));
        Assert.Equal("online", ChannelStatus.Describe(true, false, Live(), false, false, false));
        var confirming = Live();
        confirming.Update(false, true);
        Assert.Equal("offline, confirming…", ChannelStatus.Describe(true, false, confirming, true, false, true));
        var offline = new ChannelState();
        offline.Update(false, false);
        Assert.Equal("offline", ChannelStatus.Describe(true, false, offline, false, false, true));
    }
}

public class ScheduleTests
{
    [Fact]
    public void OfflineDelayIsFrequencyWithJitter()
    {
        var rng = new Random(1);
        var seen = new HashSet<int>();
        for (var i = 0; i < 200; i++)
        {
            var d = Schedule.NextDelay(PollFrequency.Min30, [new ChannelState()], false, rng);
            Assert.InRange(d, 27 * 60, 33 * 60);
            seen.Add((int)d);
        }
        Assert.True(seen.Count > 100);
    }

    [Fact]
    public void JitterCappedAtFiveMinutes()
    {
        Assert.Equal(300, Schedule.JitterSpread(PollFrequency.Hour1.Seconds()));
        Assert.Equal(30, Schedule.JitterSpread(PollFrequency.Min5.Seconds()));
    }

    [Fact]
    public void LiveUsesShortInterval()
    {
        var s = new ChannelState();
        s.Update(true, false);
        var d = Schedule.NextDelay(PollFrequency.Hour1, [new ChannelState(), s], false, new Random(2));
        var spread = Schedule.JitterSpread(Schedule.LiveInterval);
        Assert.InRange(d, Schedule.LiveInterval - spread, Schedule.LiveInterval + spread);
    }

    [Fact]
    public void ConfirmingOfflineUsesConfirmInterval()
    {
        var s = new ChannelState();
        s.Update(true, false);
        s.Update(false, true);
        Assert.Equal(Schedule.ConfirmInterval, Schedule.NextDelay(PollFrequency.Min30, [s], false, new Random(3)));
    }

    [Fact]
    public void UnknownRetriesSooner() =>
        Assert.True(Schedule.NextDelay(PollFrequency.Hour1, [new ChannelState()], true, new Random(4)) <= Schedule.ErrorRetry);

    [Fact]
    public void FrequencyFromSavedMinutes()
    {
        Assert.Equal(PollFrequency.Min15, PollFrequencyInfo.FromMinutes(15));
        Assert.Equal(PollFrequency.Hour1, PollFrequencyInfo.FromMinutes(120));  // the Mac's old 2-hour option
        Assert.Equal(PollFrequency.Min30, PollFrequencyInfo.FromMinutes(7));
        Assert.Equal(["5 minutes", "10 minutes", "15 minutes", "30 minutes", "1 hour"], PollFrequencyInfo.All.Select(f => f.Title()));
    }
}

public class ChannelNameTests
{
    [Theory]
    [InlineData("ExampleStreamer", "examplestreamer")]
    [InlineData("  otherstreamer ", "otherstreamer")]
    [InlineData("https://www.twitch.tv/OtherStreamer/videos?x=1", "otherstreamer")]
    [InlineData("twitch.tv/examplestreamer", "examplestreamer")]
    [InlineData("@examplestreamer", "examplestreamer")]
    [InlineData("no spaces allowed", null)]
    [InlineData("ab", null)]
    [InlineData("", null)]
    [InlineData("ünicode", null)]
    public void Normalize(string raw, string? expected) => Assert.Equal(expected, ChannelName.Normalize(raw));

    [Fact]
    public void SortedIsAToZWithoutDuplicates() =>
        Assert.Equal(["abc", "abc_1", "mid", "zed"], ChannelName.Sorted(["zed", "abc_1", "mid", "abc", "mid"]));
}

public class TabPlacementTests
{
    private static TabPlacement.Candidate C(bool minimized, int lastActive) => new(minimized, lastActive);

    [Fact] public void NoWindowsMeansNewWindow() => Assert.Null(TabPlacement.Host([]));
    [Fact] public void SingleWindowIsHost() => Assert.Equal(0, TabPlacement.Host([C(false, 1)]));
    [Fact] public void MostRecentlyUsedWins() => Assert.Equal(1, TabPlacement.Host([C(false, 1), C(false, 5), C(false, 3)]));
    [Fact] public void OnScreenBeatsMinimizedEvenIfOlder() => Assert.Equal(1, TabPlacement.Host([C(true, 9), C(false, 2)]));
    [Fact] public void AllMinimizedPicksMostRecent() => Assert.Equal(1, TabPlacement.Host([C(true, 4), C(true, 7)]));
    [Fact] public void FullWindowIsSkipped() =>
        Assert.Equal(0, TabPlacement.Host([new(false, 1, 4), new(false, 9, TabPlacement.MaxTabsPerWindow)]));
    [Fact] public void AllFullMeansNewWindow() =>
        Assert.Null(TabPlacement.Host([new(false, 1, TabPlacement.MaxTabsPerWindow), new(true, 2, 7)]));
}

public class TabAudioTests
{
    [Fact]
    public void MenuTitleOffersTheOppositeAction()
    {
        Assert.Equal("Mute Tab", TabAudio.MenuTitle(false));
        Assert.Equal("Unmute Tab", TabAudio.MenuTitle(true));
    }

    [Fact]
    public void TooltipNamesChannel()
    {
        Assert.Equal("Click to mute valdudes.", TabAudio.Tooltip("valdudes", false));
        Assert.Equal("valdudes is muted. Click to unmute.", TabAudio.Tooltip("valdudes", true));
    }

    [Fact] public void GlyphsDiffer() => Assert.NotEqual(TabAudio.Glyph(true), TabAudio.Glyph(false));
}
