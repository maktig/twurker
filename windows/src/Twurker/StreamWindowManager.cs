using Microsoft.Web.WebView2.Core;
using Twurker.Core;

namespace Twurker;

/// <summary>
/// Every live stream opens as a tab in one Twurker window. Tabs can be dragged out into their own
/// windows (or back in), and each tab has its own mute toggle. We only ever close tabs we opened.
/// </summary>
internal sealed class StreamWindowManager
{
    /// <summary>How long a tab stays showing after opening "minimized", so playback can start.</summary>
    private static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, StreamTab> _tabs = [];
    private readonly List<StreamWindow> _windows = [];
    private readonly Dictionary<StreamWindow, int> _lastActive = [];
    private readonly HashSet<string> _pendingMinimize = [];
    private readonly Func<WindowBounds?> _loadBounds;
    private readonly Action<WindowBounds> _saveBounds;
    private int _activeCounter;

    /// <summary>The user closed a stream's tab (or its window).</summary>
    public event Action<string>? UserClosed;
    /// <summary>A tab was opened, closed, muted or unmuted.</summary>
    public event Action? Changed;

    public StreamWindowManager(Func<WindowBounds?> loadBounds, Action<WindowBounds> saveBounds)
    {
        _loadBounds = loadBounds;
        _saveBounds = saveBounds;
    }

    public bool IsOpen(string channel) => _tabs.ContainsKey(channel);
    public bool IsMuted(string channel) => _tabs.TryGetValue(channel, out var t) && t.Muted;
    public IReadOnlyCollection<string> OpenChannels => _tabs.Keys;
    public bool HasTabs => _tabs.Count > 0;
    /// <summary>True when every open tab is muted.</summary>
    public bool AllMuted => _tabs.Count > 0 && _tabs.Values.All(t => t.Muted);
    /// <summary>Number of separate stream windows (each may hold several tabs).</summary>
    public int WindowCount => _windows.Count;

    // MARK: open and close

    /// <summary>Opens (or brings forward) a stream tab. With Minimized, the new tab shows briefly so
    /// playback can start, then the window goes back to the taskbar (or, if the window is on screen,
    /// back to the tab you were on).</summary>
    public void Open(string channel, TabOptions options)
    {
        if (_tabs.TryGetValue(channel, out var existing))
        {
            if (!options.Minimized)
            {
                _pendingMinimize.Remove(channel);
                BringForward(existing, options.Activate);
            }
            return;
        }

        var candidates = _windows.Select(w => new TabPlacement.Candidate(
            w.WindowState == FormWindowState.Minimized, _lastActive.GetValueOrDefault(w), w.Tabs.Count)).ToList();
        var hostIndex = TabPlacement.Host(candidates);
        var host = hostIndex is int i ? _windows[i] : NewOverflowWindow();
        var tab = new StreamTab(channel, options.Muted, options.AutoWhenViewed && options.Quality != StreamQuality.Auto, host);
        _tabs[channel] = tab;
        if (options.Minimized) _pendingMinimize.Add(channel); else _pendingMinimize.Remove(channel);

        if (hostIndex is not null)
        {
            var hostWasMinimized = host.WindowState == FormWindowState.Minimized;
            var previous = host.Selected;
            host.AddTab(tab, select: true);
            Show(host, options.Activate);
            if (options.Minimized)
            {
                After(WarmUp, () =>
                {
                    if (!_pendingMinimize.Remove(channel) || tab.Closed || tab.Host != host) return;
                    // Go back to the tab that was showing, then back to the taskbar if that's where it was.
                    if (previous is not null && !previous.Closed && previous.Host == host && host.Selected == tab) host.Select(previous);
                    if (hostWasMinimized) Native.MinimizeWithoutActivating(host);
                });
            }
        }
        else
        {
            host.AddTab(tab, select: true);
            host.ShowFirstTime(options.Activate);
            if (options.Minimized)
            {
                After(WarmUp, () =>
                {
                    if (!_pendingMinimize.Remove(channel) || tab.Closed) return;
                    if (tab.Host.Tabs.Count == 1) Native.MinimizeWithoutActivating(tab.Host);
                });
            }
        }
        MarkActive(host);
        _ = AttachViewAsync(tab, options.Quality);
        UpdateAwake();
        Changed?.Invoke();
        if (tab.AwaitingAuto) After(WarmUp + TimeSpan.FromSeconds(1), () => CheckForAuto(channel));
    }

    private async Task AttachViewAsync(StreamTab tab, StreamQuality quality)
    {
        CoreWebView2Controller view;
        try
        {
            view = await WebEnv.CreateStreamViewAsync(tab.Host.ContentHandle, quality);
        }
        catch (Exception e)
        {
            Log.Write($"Couldn't open a web view for {tab.Channel}: {e.Message}");
            if (!tab.Closed) CloseTab(tab, byUser: false);
            return;
        }
        if (tab.Closed)
        {
            view.Close();
            return;
        }
        tab.View = view;
        if (view.ParentWindow != tab.Host.ContentHandle) view.ParentWindow = tab.Host.ContentHandle;  // moved while loading
        var web = view.CoreWebView2;
        web.IsMuted = tab.Muted;
        view.AcceleratorKeyPressed += (_, e) =>
        {
            if (e.KeyEventKind is not (CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown)) return;
            var keys = (Keys)e.VirtualKey | Control.ModifierKeys;
            if (HandleShortcut(tab.Host, keys)) e.Handled = true;
        };
        web.ContainsFullScreenElementChanged += (_, _) =>
        {
            if (tab.Host.Selected == tab) tab.Host.SetFullScreen(web.ContainsFullScreenElement);
        };
        web.Navigate($"https://www.twitch.tv/{Uri.EscapeDataString(tab.Channel)}");
        tab.Host.LayoutViews();
        if (tab.Host.Selected == tab && tab.Host.ContainsFocus) view.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
        CheckForAuto(tab.Channel);
    }

    /// <summary>Closes a tab Twurker opened (the stream ended, polling was turned off, ...).</summary>
    public void Close(string channel)
    {
        if (_tabs.TryGetValue(channel, out var tab)) CloseTab(tab, byUser: false);
    }

    public void CloseAll()
    {
        foreach (var tab in _tabs.Values.ToList()) CloseTab(tab, byUser: false);
    }

    /// <summary>The close button, middle-click, Ctrl+W or Close Tab.</summary>
    public void CloseByUser(StreamTab tab) => CloseTab(tab, byUser: true);

    private void CloseTab(StreamTab tab, bool byUser)
    {
        if (tab.Closed) return;
        tab.Closed = true;
        _tabs.Remove(tab.Channel);
        _pendingMinimize.Remove(tab.Channel);
        var host = tab.Host;
        host.RemoveTab(tab);
        tab.View?.Close();
        tab.View = null;
        if (host.Tabs.Count == 0) host.CloseProgrammatically();
        UpdateAwake();
        if (byUser) UserClosed?.Invoke(tab.Channel);
        Changed?.Invoke();
    }

    /// <summary>The window's own close button: every tab in it counts as closed by you.</summary>
    public void WindowClosedByUser(StreamWindow window)
    {
        foreach (var tab in window.Tabs.ToList()) CloseTab(tab, byUser: true);
    }

    // MARK: mute

    public void SetMuted(string channel, bool muted)
    {
        if (!_tabs.TryGetValue(channel, out var tab)) return;
        tab.Muted = muted;
        if (tab.View is { } view) view.CoreWebView2.IsMuted = muted;
        tab.Host.Strip.Invalidate();
        Changed?.Invoke();
    }

    public void ToggleMute(string channel) => SetMuted(channel, !IsMuted(channel));

    /// <summary>Mutes every tab, or unmutes them all if they're all muted.</summary>
    public void ToggleMuteAll()
    {
        var mute = !AllMuted;
        foreach (var c in _tabs.Keys.ToList()) SetMuted(c, mute);
    }

    // MARK: windows

    /// <summary>Gathers every stream window's tabs into the most recently used window.</summary>
    public void MergeWindows()
    {
        if (_windows.Count < 2) return;
        var target = _windows.MaxBy(w => _lastActive.GetValueOrDefault(w))!;
        foreach (var w in _windows.Where(w => w != target).ToList())
            foreach (var tab in w.Tabs.ToList()) MoveTab(tab, target, select: false);
        Show(target, activate: true);
    }

    /// <summary>A tab dragged off its strip: onto another window's strip moves it there,
    /// anywhere else gives it a window of its own.</summary>
    public void DropTab(StreamTab tab, Point screen)
    {
        var target = _windows.FirstOrDefault(w => w != tab.Host && w.Visible
            && w.WindowState != FormWindowState.Minimized && w.StripScreenBounds.Contains(screen));
        if (target is not null)
        {
            MoveTab(tab, target, select: true);
            Show(target, activate: true);
        }
        else if (tab.Host.Tabs.Count > 1)
        {
            MoveToNewWindow(tab, screen);
        }
    }

    public void MoveToNewWindow(StreamTab tab, Point? screen)
    {
        if (tab.Host.Tabs.Count < 2) return;
        var source = tab.Host;
        var window = NewWindow(source);
        var offset = SystemInformation.CaptionHeight * 2;
        window.Location = screen is Point p ? new Point(p.X - offset * 2, p.Y - offset / 2) : source.Location + new Size(offset, offset);
        window.ShowFirstTime(activate: true);
        MoveTab(tab, window, select: true);
        MarkActive(window);
    }

    private void MoveTab(StreamTab tab, StreamWindow target, bool select)
    {
        var source = tab.Host;
        if (source == target) return;
        source.RemoveTab(tab);
        target.AddTab(tab, select);
        if (source.Tabs.Count == 0) source.CloseProgrammaticallySoon();
        Changed?.Invoke();
    }

    /// <summary>A window for a stream that found every window full (or none open). With others
    /// open, it sits down and to the right of the most recently used one instead of on top of it.</summary>
    private StreamWindow NewOverflowWindow()
    {
        var latest = _windows.Where(w => w.WindowState != FormWindowState.Minimized)
            .MaxBy(w => _lastActive.GetValueOrDefault(w));
        var window = NewWindow(latest);
        if (latest is null) return window;
        var offset = SystemInformation.CaptionHeight * 2;
        var area = Screen.FromControl(latest).WorkingArea;
        var bounds = new Rectangle(latest.Location + new Size(offset, offset), latest.Size);
        if (!area.Contains(bounds)) bounds.Location = area.Location;  // wrap back to the corner
        window.WindowState = FormWindowState.Normal;
        window.Bounds = bounds;
        return window;
    }

    private StreamWindow NewWindow(StreamWindow? like)
    {
        var window = new StreamWindow(this);
        var saved = _loadBounds();
        var size = like?.Size ?? (saved is { } b ? new Size(b.Width, b.Height) : new Size(1100, 680));
        var bounds = saved is { } s ? new Rectangle(s.X, s.Y, size.Width, size.Height) : Rectangle.Empty;
        if (bounds.IsEmpty || !Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(bounds)))
        {
            var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
            bounds = new Rectangle(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height);
        }
        window.Bounds = bounds;
        if (like is null && saved is { Maximized: true }) window.WindowState = FormWindowState.Maximized;
        window.FormClosed += (_, _) =>
        {
            _windows.Remove(window);
            _lastActive.Remove(window);
            Changed?.Invoke();
        };
        _windows.Add(window);
        _ = window.Handle;  // web views need the window's handle before it's shown
        return window;
    }

    public void SaveBounds(StreamWindow window)
    {
        if (window.FullScreen || window.WindowState == FormWindowState.Minimized) return;
        var r = window.WindowState == FormWindowState.Normal ? window.Bounds : window.RestoreBounds;
        _saveBounds(new WindowBounds(r.X, r.Y, r.Width, r.Height, window.WindowState == FormWindowState.Maximized));
    }

    private void BringForward(StreamTab tab, bool activate)
    {
        tab.Host.Select(tab);
        Show(tab.Host, activate);
        MarkActive(tab.Host);
    }

    private static void Show(StreamWindow window, bool activate)
    {
        if (!activate)
        {
            Native.ShowWithoutActivating(window);
            return;
        }
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
    }

    private void MarkActive(StreamWindow window) => _lastActive[window] = ++_activeCounter;

    public void WindowActivated(StreamWindow window)
    {
        MarkActive(window);
        if (window.Selected is { AwaitingAuto: true } tab) After(TimeSpan.FromSeconds(1), () => CheckForAuto(tab.Channel));
    }

    /// <summary>A tab became the one showing in its window.</summary>
    public void TabShown(StreamTab tab)
    {
        // A short delay, so flicking through tabs doesn't switch each one.
        if (tab.AwaitingAuto) After(TimeSpan.FromSeconds(1), () => CheckForAuto(tab.Channel));
    }

    // MARK: quality

    /// <summary>Switches an open tab's quality now (used when its per-streamer setting changes).</summary>
    public void SetQuality(string channel, StreamQuality quality)
    {
        if (!_tabs.TryGetValue(channel, out var tab)) return;
        tab.AwaitingAuto = false;
        _ = tab.View?.CoreWebView2.ExecuteScriptAsync(Scripts.SwitchQuality(quality));
    }

    /// <summary>Switches a tab that started at a lower quality to Auto once you're looking at it:
    /// its window is the active window, not minimized, and it's the tab showing.</summary>
    private void CheckForAuto(string channel)
    {
        if (!_tabs.TryGetValue(channel, out var tab) || !tab.AwaitingAuto || tab.View is null
            || _pendingMinimize.Contains(channel)) return;
        var host = tab.Host;
        if (Form.ActiveForm != host || host.WindowState == FormWindowState.Minimized || host.Selected != tab) return;
        tab.AwaitingAuto = false;
        _ = tab.View.CoreWebView2.ExecuteScriptAsync(Scripts.SwitchQuality(StreamQuality.Auto));
    }

    // MARK: keyboard

    /// <summary>Stream window shortcuts. Returns true when the key was used.</summary>
    public bool HandleShortcut(StreamWindow window, Keys keys)
    {
        switch (keys)
        {
            case Keys.Control | Keys.W:
            case Keys.Control | Keys.F4:
                if (window.Selected is { } tab) CloseByUser(tab);
                return true;
            case Keys.Control | Keys.Tab:
            case Keys.Control | Keys.PageDown:
                window.SelectRelative(1);
                return true;
            case Keys.Control | Keys.Shift | Keys.Tab:
            case Keys.Control | Keys.PageUp:
                window.SelectRelative(-1);
                return true;
            case Keys.Control | Keys.Shift | Keys.M:
                if (window.Selected is { } t) ToggleMute(t.Channel);
                return true;
            case Keys.Control | Keys.Alt | Keys.Shift | Keys.M:
                ToggleMuteAll();
                return true;
            case Keys.Escape when window.FullScreen:
                window.SetFullScreen(false);
                return true;
            default:
                return false;
        }
    }

    // MARK: helpers

    /// <summary>Keep the PC from idle-sleeping while any stream is open.</summary>
    private void UpdateAwake() => KeepAwake.Set(_tabs.Count > 0);

    /// <summary>Runs <paramref name="action"/> on the UI thread after a delay.</summary>
    private static void After(TimeSpan delay, Action action)
    {
        var timer = new System.Windows.Forms.Timer { Interval = (int)delay.TotalMilliseconds };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
            action();
        };
        timer.Start();
    }
}
