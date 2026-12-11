using Twurker.Core;
using Xunit;

namespace Twurker.Core.Tests;

public class LiveParserTests
{
    private static string Ld(string json) => $"<script type=\"application/ld+json\">{json}</script>";
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-01T07:50:00Z");

    // Shapes captured from real twitch.tv pages on 2026-12-01.
    private static readonly string RealLive = "<html><head>" + Ld("""
        {"@context":"http://schema.org","@graph":[{"@type":"BreadcrumbList","itemListElement":[]},
        {"@type":"ItemList","itemListElement":[{"@type":"VideoObject","name":"LiveStreamer","uploadDate":"2026-11-30T21:42:47Z",
        "publication":{"@type":"BroadcastEvent","endDate":"2026-12-01T08:11:38Z","startDate":"2026-11-30T21:42:47Z","isLiveBroadcast":true}}]},
        {"@type":"ProfilePage","name":"LiveStreamer - Twitch"}]}
        """) + "</head><body></body></html>";

    private static readonly string RealOffline = "<html><head>" + Ld("""
        {"@context":"http://schema.org","@graph":[{"@type":"ProfilePage","name":"ExampleStreamer - Twitch","mainEntity":{"@type":"Person","name":"ExampleStreamer"}},
        {"@type":"ItemList","itemListElement":[{"@type":"VideoObject","name":"Example Highlight","url":"https://www.twitch.tv/videos/1234567890"}]}]}
        """) + "</head><body></body></html>";

    [Fact] public void RealLivePage() => Assert.True(LiveParser.Parse(RealLive, "livestreamer", Now));
    [Fact] public void RealOfflinePage() => Assert.False(LiveParser.Parse(RealOffline, "examplestreamer", Now));

    [Fact]
    public void EndedBroadcastIsOffline()
    {
        var html = "<html>" + Ld("""{"publication":{"isLiveBroadcast":true,"endDate":"2026-12-01T07:00:00Z"}}""") + "</html>";
        Assert.False(LiveParser.Parse(html, "x", Now));
    }

    [Fact]
    public void NoEndDateIsLive()
    {
        var html = "<html>" + Ld("""{"publication":{"isLiveBroadcast":true}}""") + "</html>";
        Assert.True(LiveParser.Parse(html, "x", Now));
    }

    [Fact]
    public void OfflineShellWithoutJsonLd()
    {
        var html = """<html><head><meta property="og:url" content="https://www.twitch.tv/examplestreamer"></head></html>""";
        Assert.False(LiveParser.Parse(html, "examplestreamer", Now));
    }

    [Fact]
    public void UnrecognisedIsUnknown()
    {
        Assert.Null(LiveParser.Parse("", "examplestreamer", Now));
        Assert.Null(LiveParser.Parse("<html><body>captcha</body></html>", "examplestreamer", Now));
    }

    [Fact]
    public void VisibleOfflineTextIgnored()
    {
        var html = RealLive.Replace("<body>", "<body>OFFLINE livestreamer is offline.");
        Assert.True(LiveParser.Parse(html, "livestreamer", Now));
    }

    [Fact]
    public void BrokenBlockThenGoodBlock()
    {
        var html = """<html><script type="application/ld+json">{nope</script>""" + RealLive;
        Assert.True(LiveParser.Parse(html, "livestreamer", Now));
    }
}

public class PreviewTests
{
    [Fact]
    public void PlaceholderMeansOffline() =>
        Assert.True(PageLiveChecker.PreviewSaysOffline(new Uri("https://static-cdn.jtvnw.net/ttv-static/404_preview-137x77.jpg")));

    [Fact]
    public void RealPreviewMeansLive() =>
        Assert.False(PageLiveChecker.PreviewSaysOffline(new Uri("https://static-cdn.jtvnw.net/previews-ttv/live_user_examplestreamer-137x77.jpg")));

    [Fact]
    public void PreviewUrl() => Assert.Equal(
        "https://static-cdn.jtvnw.net/previews-ttv/live_user_examplestreamer-320x180.jpg",
        PageLiveChecker.PreviewUrl("ExampleStreamer", 320).ToString());
}

/// <summary>PageLiveChecker against canned HTTP responses (no network).</summary>
public class PageLiveCheckerTests
{
    private const string LivePage = """<html><script type="application/ld+json">{"publication":{"isLiveBroadcast":true}}</script></html>""";
    private const string OfflinePage = """<html><script type="application/ld+json">{"@type":"ProfilePage"}</script></html>""";

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            var response = respond(request);
            response.RequestMessage ??= request;
            return Task.FromResult(response);
        }
    }

    private static HttpResponseMessage Page(string html) => new(System.Net.HttpStatusCode.OK) { Content = new StringContent(html) };

    /// <summary>Simulates the CDN redirecting an offline preview to the placeholder.</summary>
    private static HttpResponseMessage Preview(HttpRequestMessage request, bool offline) => new(System.Net.HttpStatusCode.OK)
    {
        RequestMessage = new HttpRequestMessage(HttpMethod.Get, offline
            ? "https://static-cdn.jtvnw.net/ttv-static/404_preview-137x77.jpg"
            : request.RequestUri!.ToString()),
    };

    private static bool IsPage(HttpRequestMessage r) => r.RequestUri!.Host == "www.twitch.tv";

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task PreviewDecides(bool previewOffline, bool expected)
    {
        var handler = new FakeHandler(r => IsPage(r) ? Page(LivePage) : Preview(r, previewOffline));
        Assert.Equal(expected, await new PageLiveChecker(handler).IsLiveAsync("examplestreamer"));
        Assert.Single(handler.Requests);  // the page isn't needed
        Assert.StartsWith("https://static-cdn.jtvnw.net/previews-ttv/live_user_examplestreamer-", handler.Requests[0].ToString());
    }

    [Fact]
    public async Task LiveEvenWhenThePageMissesIt()
    {
        // willneff, 2026-12-11: live, but the page's JSON-LD had no isLiveBroadcast.
        var handler = new FakeHandler(r => IsPage(r) ? Page(OfflinePage) : Preview(r, offline: false));
        Assert.True(await new PageLiveChecker(handler).IsLiveAsync("willneff"));
    }

    [Fact]
    public async Task OfflineEvenWhenThePageStillSaysLive()
    {
        var handler = new FakeHandler(r => IsPage(r) ? Page(LivePage) : Preview(r, offline: true));
        Assert.False(await new PageLiveChecker(handler).IsLiveAsync("examplestreamer"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreviewErrorFallsBackToThePage(bool pageLive)
    {
        var handler = new FakeHandler(r => IsPage(r) ? Page(pageLive ? LivePage : OfflinePage) : throw new HttpRequestException("cdn down"));
        Assert.Equal(pageLive, await new PageLiveChecker(handler).IsLiveAsync("examplestreamer"));
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task PreviewErrorStatusFallsBackToThePage()
    {
        var handler = new FakeHandler(r => IsPage(r) ? Page(OfflinePage) : new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
        Assert.False(await new PageLiveChecker(handler).IsLiveAsync("examplestreamer"));
    }

    [Fact]
    public async Task BothFailingIsUnknown()
    {
        var handler = new FakeHandler(r => IsPage(r) ? new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden) : throw new HttpRequestException("down"));
        Assert.Null(await new PageLiveChecker(handler).IsLiveAsync("examplestreamer"));
    }

    [Fact]
    public async Task NetworkErrorIsUnknown()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("down"));
        Assert.Null(await new PageLiveChecker(handler).IsLiveAsync("examplestreamer"));
    }
}
