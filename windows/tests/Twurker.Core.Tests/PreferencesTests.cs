using System.Text.Json;
using Twurker.Core;
using Xunit;

namespace Twurker.Core.Tests;

public class ChannelPrefsTests
{
    [Fact]
    public void DefaultsFollowAppSettings()
    {
        var p = new ChannelPrefs();
        Assert.True(p.IsDefault);
        Assert.True(p.AutoOpen);
        Assert.False(p.StartsMuted(false));
        Assert.True(p.StartsMuted(true));
        Assert.Equal(StreamQuality.P480, p.QualityOrDefault(StreamQuality.P480));
    }

    [Fact]
    public void OverridesWin()
    {
        Assert.True(new ChannelPrefs { Mute = ChannelMute.Muted }.StartsMuted(false));
        Assert.False(new ChannelPrefs { Mute = ChannelMute.Unmuted }.StartsMuted(true));
        Assert.Equal(StreamQuality.P1080, new ChannelPrefs { Quality = StreamQuality.P1080 }.QualityOrDefault(StreamQuality.Auto));
        Assert.False(new ChannelPrefs { AutoOpen = false }.IsDefault);
    }

    [Fact]
    public void RoundTripsThroughJson()
    {
        var prefs = new Dictionary<string, ChannelPrefs>
        {
            ["valdudes"] = new() { AutoOpen = false, Mute = ChannelMute.Muted, Quality = StreamQuality.P720 },
        };
        var json = JsonSerializer.Serialize(prefs, AppSettings.Json);
        Assert.Contains("\"720p\"", json);
        Assert.Contains("\"muted\"", json);
        Assert.Equal(prefs["valdudes"], JsonSerializer.Deserialize<Dictionary<string, ChannelPrefs>>(json, AppSettings.Json)!["valdudes"]);
    }

    [Fact]
    public void MissingOrUnknownKeysFallBackToDefaults()
    {
        const string json = """{"a":{},"b":{"mute":"loud","quality":"4k","autoOpen":false}}""";
        var decoded = JsonSerializer.Deserialize<Dictionary<string, ChannelPrefs>>(json, AppSettings.Json)!;
        Assert.Equal(new ChannelPrefs(), decoded["a"]);
        Assert.Equal(new ChannelPrefs { AutoOpen = false }, decoded["b"]);
    }
}

public class StreamQualityTests
{
    [Fact]
    public void TitlesAndStorageValues()
    {
        Assert.Equal(["Auto", "1080p", "720p", "480p"], StreamQualityInfo.All.Select(q => q.Title()));
        Assert.Equal("auto", StreamQuality.Auto.StorageValue());
        Assert.Equal("720p", StreamQuality.P720.StorageValue());
    }

    [Fact]
    public void ScriptsCarryTheQuality()
    {
        Assert.Contains("default: \"480p\"", Scripts.QualityPreset(StreamQuality.P480));
        Assert.EndsWith("})(\"auto\");", Scripts.SwitchQuality(StreamQuality.Auto).TrimEnd());
        Assert.Contains(@"/^(\d+)p/", Scripts.SwitchQuality(StreamQuality.P720));
    }
}

public class AppSettingsTests
{
    [Fact]
    public void EmptyOrBrokenJsonGivesDefaults()
    {
        foreach (var json in new[] { "{}", "not json", "null" })
        {
            var s = AppSettings.Parse(json);
            Assert.Empty(s.Channels);
            Assert.Equal(PollFrequency.Min30, s.Frequency);
            Assert.True(s.StartAtLogin);
            Assert.True(s.ActivateOnLaunch);
            Assert.True(s.NotifyLive);
            Assert.True(s.AutoQualityWhenViewed);
            Assert.False(s.MuteNewStreams);
            Assert.Equal(StreamQuality.Auto, s.Quality);
        }
    }

    [Fact]
    public void RoundTripsThroughAFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"twurker-test-{Guid.NewGuid():N}", "settings.json");
        try
        {
            var s = new AppSettings
            {
                Channels = ["valdudes", "willneff"],
                Frequency = PollFrequency.Min15,
                Quality = StreamQuality.P480,
                MuteNewStreams = true,
                StreamWindow = new WindowBounds(10, 20, 1100, 680, false),
            };
            s.ChannelPrefs["valdudes"] = new ChannelPrefs { Mute = ChannelMute.Unmuted };
            s.WatchLog.Add(120, "valdudes", new DateTime(2026, 12, 8, 20, 0, 0));
            s.Save(path);
            var back = AppSettings.Load(path);
            Assert.Equal(s.Channels, back.Channels);
            Assert.Equal(PollFrequency.Min15, back.Frequency);
            Assert.Equal(StreamQuality.P480, back.Quality);
            Assert.True(back.MuteNewStreams);
            Assert.Equal(s.StreamWindow, back.StreamWindow);
            Assert.Equal(ChannelMute.Unmuted, back.ChannelPrefs["valdudes"].Mute);
            Assert.Equal(120, back.WatchLog.Days["valdudes"]["2026-12-08"]);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void CleansUpOddValues()
    {
        var s = AppSettings.Parse("""
            {"channels":["ValDudes","valdudes","bad name"],"pollMinutes":120,"quality":"4k",
             "channelPrefs":{"valdudes":{"autoOpen":true},"gone":{"autoOpen":false}}}
            """);
        Assert.Equal(["valdudes"], s.Channels);
        Assert.Equal(PollFrequency.Hour1, s.Frequency);
        Assert.Equal(StreamQuality.Auto, s.Quality);
        Assert.Empty(s.ChannelPrefs);  // default prefs and removed streamers aren't kept
    }

    [Fact]
    public void MissingFileGivesDefaults() =>
        Assert.Empty(AppSettings.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "nope.json")).Channels);
}

public class WatchLogTests
{
    private static DateTime D(string s) => DateTime.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void DayKeyUsesLocalDay() => Assert.Equal("2026-12-07", WatchLog.DayKey(D("2026-12-07T23:30:00")));

    [Fact]
    public void WeekTotalCountsOnlyThisWeek()
    {
        var log = new WatchLog();
        log.Add(600, "valdudes", D("2026-12-05T20:00:00"));   // Sat, last week
        log.Add(1200, "valdudes", D("2026-12-06T20:00:00"));  // Sun, this week
        log.Add(1800, "valdudes", D("2026-12-08T20:00:00"));  // Tue
        log.Add(60, "willneff", D("2026-12-08T20:00:00"));
        var now = D("2026-12-08T21:00:00");
        Assert.Equal(3000, log.WeekTotal("valdudes", now, DayOfWeek.Sunday));
        Assert.Equal(60, log.WeekTotal("willneff", now, DayOfWeek.Sunday));
        Assert.Equal(0, log.WeekTotal("nobody", now, DayOfWeek.Sunday));
        // Weeks that start on Monday leave Sunday out.
        Assert.Equal(1800, log.WeekTotal("valdudes", now, DayOfWeek.Monday));
    }

    [Fact]
    public void WeekStartsToday()
    {
        var log = new WatchLog();
        log.Add(60, "a", D("2026-12-07T01:00:00"));  // Monday
        log.Add(60, "a", D("2026-12-06T23:00:00"));  // Sunday
        Assert.Equal(60, log.WeekTotal("a", D("2026-12-07T02:00:00"), DayOfWeek.Monday));
    }

    [Fact]
    public void AddIgnoresNonPositive()
    {
        var log = new WatchLog();
        log.Add(0, "a", D("2026-12-08T10:00:00"));
        log.Add(-5, "a", D("2026-12-08T10:00:00"));
        Assert.Empty(log.Days);
    }

    [Fact]
    public void PruneDropsOldDaysAndEmptyChannels()
    {
        var log = new WatchLog();
        log.Add(100, "old", D("2026-10-01T10:00:00"));
        log.Add(100, "mixed", D("2026-10-01T10:00:00"));
        log.Add(200, "mixed", D("2026-12-07T10:00:00"));
        log.Prune(D("2026-12-08T10:00:00"));
        Assert.False(log.Days.ContainsKey("old"));
        Assert.Equal(new Dictionary<string, double> { ["2026-12-07"] = 200 }, log.Days["mixed"]);
    }

    [Theory]
    [InlineData(30, "under 1m")]
    [InlineData(45 * 60, "45m")]
    [InlineData(2 * 3600, "2h")]
    [InlineData(3 * 3600 + 12 * 60 + 59, "3h 12m")]
    public void Format(double seconds, string expected) => Assert.Equal(expected, WatchLog.Format(seconds));
}
