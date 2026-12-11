using System.Net;

namespace Twurker.Core;

public interface ILiveChecker
{
    /// <summary>true live, false offline, null unknown (network error, odd response).</summary>
    Task<bool?> IsLiveAsync(string channel, CancellationToken cancel = default);
}

/// <summary>
/// Decides whether a channel is live from its stream preview image, which Twitch serves while a
/// stream is live and redirects to a "404_preview" placeholder when it isn't. The channel page's
/// JSON-LD is only a fallback for when the preview can't be checked: it lags in both directions
/// (it can say "live" for ~20 minutes after a stream ends, and it can miss a stream that's
/// running, as it did for willneff on 2026-12-11).
/// </summary>
public sealed class PageLiveChecker : ILiveChecker
{
    public const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) "
        + "Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0";

    private readonly HttpClient _http;

    public PageLiveChecker(HttpMessageHandler? handler = null)
    {
        handler ??= new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
    }

    public async Task<bool?> IsLiveAsync(string channel, CancellationToken cancel = default)
    {
        var enc = Uri.EscapeDataString(channel);
        if (await PreviewSaysLiveAsync(enc, cancel).ConfigureAwait(false) is bool live) return live;
        return await PageSaysLiveAsync(channel, enc, cancel).ConfigureAwait(false);
    }

    /// <summary>true: a real preview image (live). false: the "404_preview" placeholder (offline).
    /// null: the check failed, so the caller falls back to the channel page.</summary>
    private async Task<bool?> PreviewSaysLiveAsync(string channel, CancellationToken cancel)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, PreviewUrl(channel, Random.Shared.Next(81, 321)));
            request.Headers.CacheControl = new() { NoCache = true };
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.RequestMessage?.RequestUri is not Uri final) return null;
            return !PreviewSaysOffline(final);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The channel page's JSON-LD (see <see cref="LiveParser"/>); null if it can't be read.</summary>
    private async Task<bool?> PageSaysLiveAsync(string channel, string enc, CancellationToken cancel)
    {
        try
        {
            using var response = await _http.GetAsync($"https://www.twitch.tv/{enc}", cancel).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK) return null;
            var html = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            return LiveParser.Parse(html, channel);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Twitch's CDN caches the "no preview" redirect for 15 minutes and ignores query
    /// strings, but each image size is cached separately, so callers vary the width.</summary>
    public static Uri PreviewUrl(string channel, int width) =>
        new($"https://static-cdn.jtvnw.net/previews-ttv/live_user_{channel.ToLowerInvariant()}-{width}x{width * 9 / 16}.jpg");

    /// <summary>Offline channels' previews redirect to a "404_preview" placeholder.</summary>
    public static bool PreviewSaysOffline(Uri finalUrl) => finalUrl.AbsolutePath.Contains("/404_preview");
}
