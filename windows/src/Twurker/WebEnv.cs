using Microsoft.Web.WebView2.Core;
using Twurker.Core;

namespace Twurker;

/// <summary>
/// One shared WebView2 environment and profile, so signing in once (in Settings) applies to every
/// stream tab. Autoplay with sound is allowed.
/// </summary>
internal static class WebEnv
{
    private static Task<CoreWebView2Environment>? _env;
    private static bool _warnedMissing;

    public static Task<CoreWebView2Environment> GetAsync()
    {
        return _env ??= Create();

        static async Task<CoreWebView2Environment> Create()
        {
            try
            {
                var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
                return await CoreWebView2Environment.CreateAsync(null, Paths.WebData, options);
            }
            catch (Exception e)
            {
                _env = null;  // try again next time
                Log.Write($"WebView2 unavailable: {e.Message}");
                if (e is WebView2RuntimeNotFoundException && !_warnedMissing)
                {
                    _warnedMissing = true;
                    var answer = MessageBox.Show(
                        "Twurker needs the Microsoft Edge WebView2 Runtime to play streams. It's built into Windows 11 "
                        + "and most Windows 10 PCs, but it isn't installed here.\n\nOpen the download page?",
                        "Twurker", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (answer == DialogResult.Yes) Shell.Open("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
                }
                throw;
            }
        }
    }

    /// <summary>A web view for a stream tab, hosted in <paramref name="parent"/>. With a quality,
    /// Twitch's player starts at it.</summary>
    public static async Task<CoreWebView2Controller> CreateStreamViewAsync(IntPtr parent, StreamQuality quality)
    {
        var env = await GetAsync();
        var controller = await env.CreateCoreWebView2ControllerAsync(parent);
        controller.DefaultBackgroundColor = Ui.StripBack;
        var web = controller.CoreWebView2;
        Configure(web);
        await web.AddScriptToExecuteOnDocumentCreatedAsync(Scripts.StartWatching);
        await web.AddScriptToExecuteOnDocumentCreatedAsync(Scripts.QualityPreset(quality));
        return controller;
    }

    public static void Configure(CoreWebView2 web)
    {
        web.Settings.IsStatusBarEnabled = false;
        web.Settings.IsZoomControlEnabled = true;
        // Links that would open a new window (popouts, socials) go to the default browser.
        web.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) && (uri.Scheme == "https" || uri.Scheme == "http"))
                Shell.Open(uri.ToString());
        };
    }
}
