using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Twurker;

/// <summary>
/// Twitch sign-in lives in the app's own WebView2 profile (shared with the stream tabs).
/// We never see or store the password.
/// </summary>
internal sealed class TwitchAccount
{
    public static TwitchAccount Shared { get; } = new();

    public string? Username { get; private set; }
    public bool IsSignedIn { get; private set; }
    public event Action? Changed;

    private SignInForm? _signIn;
    // A hidden web view for reading cookies while Settings is open.
    private Form? _probeHost;
    private CoreWebView2Controller? _probe;
    private Task<CoreWebView2Controller>? _probeTask;

    private async Task<CoreWebView2Controller> ProbeAsync()
    {
        if (_probe is not null) return _probe;
        return await (_probeTask ??= Create());

        async Task<CoreWebView2Controller> Create()
        {
            try
            {
                _probeHost ??= new Form { ShowInTaskbar = false };
                var env = await WebEnv.GetAsync();
                _probe = await env.CreateCoreWebView2ControllerAsync(_probeHost.Handle);
                _probe.IsVisible = false;
                return _probe;
            }
            finally
            {
                _probeTask = null;
            }
        }
    }

    /// <summary>Frees the hidden web view (Settings closed).</summary>
    public void ReleaseProbe()
    {
        if (_signIn is not null) return;
        _probe?.Close();
        _probe = null;
        _probeHost?.Dispose();
        _probeHost = null;
    }

    public async Task RefreshAsync()
    {
        try
        {
            var probe = await ProbeAsync();
            var cookies = await probe.CoreWebView2.CookieManager.GetCookiesAsync("https://www.twitch.tv");
            var signedIn = cookies.Any(c => c.Name == "auth-token" && !string.IsNullOrEmpty(c.Value));
            var login = cookies.FirstOrDefault(c => c.Name == "login")?.Value;
            var name = signedIn ? (login is null ? null : Uri.UnescapeDataString(login)) : null;
            if (signedIn != IsSignedIn || name != Username)
            {
                IsSignedIn = signedIn;
                Username = name;
                Changed?.Invoke();
            }
            if (signedIn && _signIn is { IsDisposed: false } window) window.SignedIn();
        }
        catch (Exception e)
        {
            Log.Write($"Couldn't read Twitch sign-in: {e.Message}");
        }
    }

    public void ShowSignIn()
    {
        if (_signIn is null || _signIn.IsDisposed)
        {
            _signIn = new SignInForm(this);
            _signIn.FormClosed += (_, _) =>
            {
                _signIn = null;
                _ = RefreshAsync();
            };
        }
        _signIn.Show();
        _signIn.Activate();
    }

    /// <summary>Forgets the Twitch sign-in: cookies and site storage in Twurker's web profile.</summary>
    public async Task SignOutAsync()
    {
        try
        {
            var probe = await ProbeAsync();
            probe.CoreWebView2.CookieManager.DeleteAllCookies();
            await probe.CoreWebView2.Profile.ClearBrowsingDataAsync(
                CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.AllDomStorage);
        }
        catch (Exception e)
        {
            Log.Write($"Couldn't sign out: {e.Message}");
        }
        await RefreshAsync();
    }
}

/// <summary>twitch.tv/login in a small window; closes itself once you're signed in.</summary>
internal sealed class SignInForm : Form
{
    private readonly TwitchAccount _account;
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 2000 };
    private bool _closing;

    public SignInForm(TwitchAccount account)
    {
        _account = account;
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Sign in to Twitch";
        Icon = Ui.AppIcon(SystemInformation.IconSize);
        ClientSize = new Size(520, 720);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(_web);
        _poll.Tick += (_, _) => _ = _account.RefreshAsync();
        Load += async (_, _) =>
        {
            try
            {
                await _web.EnsureCoreWebView2Async(await WebEnv.GetAsync());
                WebEnv.Configure(_web.CoreWebView2);
                _web.CoreWebView2.NavigationCompleted += (_, _) => _ = _account.RefreshAsync();
                _web.CoreWebView2.Navigate("https://www.twitch.tv/login");
                _poll.Start();
            }
            catch (Exception e)
            {
                Log.Write($"Sign-in window failed: {e.Message}");
                Close();
            }
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyTitleBar(this);
    }

    /// <summary>Signed in: close shortly after, so the page can finish.</summary>
    public void SignedIn()
    {
        if (_closing) return;
        _closing = true;
        _poll.Stop();
        var timer = new System.Windows.Forms.Timer { Interval = 1500 };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            if (!IsDisposed) Close();
        };
        timer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _poll.Dispose();
            _web.Dispose();
        }
        base.Dispose(disposing);
    }
}
