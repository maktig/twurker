using Microsoft.Web.WebView2.Core;
using Twurker.Core;

namespace Twurker;

/// <summary>How a stream tab starts.</summary>
internal sealed record TabOptions(
    bool Minimized = false,
    bool Muted = false,
    StreamQuality Quality = StreamQuality.Auto,
    /// <summary>Switch to Auto once you look at the tab (only matters when Quality isn't Auto).</summary>
    bool AutoWhenViewed = false,
    /// <summary>Bring the window forward with keyboard focus (you asked for it), rather than quietly.</summary>
    bool Activate = false);

/// <summary>One live stream: a web view that lives as a tab in a stream window.</summary>
internal sealed class StreamTab(string channel, bool muted, bool awaitingAuto, StreamWindow host)
{
    public string Channel { get; } = channel;
    public CoreWebView2Controller? View { get; set; }
    public bool Muted { get; set; } = muted;
    /// <summary>Still at its starting quality, waiting to switch to Auto when viewed.</summary>
    public bool AwaitingAuto { get; set; } = awaitingAuto;
    public StreamWindow Host { get; set; } = host;
    public bool Closed { get; set; }
}

/// <summary>A window holding one or more stream tabs, with a tab strip on top.</summary>
internal sealed class StreamWindow : Form
{
    private readonly StreamWindowManager _manager;
    private readonly Panel _content;
    private bool _closingProgrammatically;
    private bool _activateOnShow;
    private FormWindowState _stateBeforeFullScreen;
    private Rectangle _boundsBeforeFullScreen;

    public List<StreamTab> Tabs { get; } = [];
    public StreamTab? Selected { get; private set; }
    public TabStrip Strip { get; }
    public bool FullScreen { get; private set; }
    /// <summary>Set once the window has started closing.</summary>
    public bool IsClosing { get; private set; }

    public StreamWindow(StreamWindowManager manager)
    {
        _manager = manager;
        AutoScaleMode = AutoScaleMode.Dpi;
        Icon = Ui.AppIcon(SystemInformation.IconSize);
        Text = "Twurker";
        BackColor = Theme.Current.StripBack;
        MinimumSize = new Size(480, 320);
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;

        _content = new Panel { Dock = DockStyle.Fill, BackColor = Ui.StripBack };
        Strip = new TabStrip(this, manager) { Dock = DockStyle.Top };
        Controls.Add(_content);
        Controls.Add(Strip);

        _content.Resize += (_, _) => LayoutViews();
        Move += (_, _) => { foreach (var t in Tabs) t.View?.NotifyParentWindowPositionChanged(); };
        ResizeEnd += (_, _) => _manager.SaveBounds(this);
        Resize += (_, _) => LayoutViews();
        Activated += (_, _) => _manager.WindowActivated(this);
        Theme.Changed += OnThemeChanged;
        FormClosed += (_, _) => Theme.Changed -= OnThemeChanged;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyTitleBar(this);
    }

    private void OnThemeChanged()
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(() =>
        {
            BackColor = Theme.Current.StripBack;
            Theme.ApplyTitleBar(this);
            Strip.Invalidate();
        });
    }

    /// <summary>Where web views attach.</summary>
    public IntPtr ContentHandle => _content.Handle;

    public Rectangle StripScreenBounds => Strip.RectangleToScreen(Strip.ClientRectangle);

    protected override bool ShowWithoutActivation => !_activateOnShow;

    /// <summary>Shows the window for the first time; quietly unless <paramref name="activate"/>.</summary>
    public void ShowFirstTime(bool activate)
    {
        _activateOnShow = activate;
        Show();
        _activateOnShow = false;
    }

    public void AddTab(StreamTab tab, bool select)
    {
        tab.Host = this;
        Tabs.Add(tab);
        if (tab.View is { } view && view.ParentWindow != ContentHandle) view.ParentWindow = ContentHandle;
        if (select || Selected is null) Select(tab);
        else LayoutViews();
        Strip.Invalidate();
    }

    public void RemoveTab(StreamTab tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index < 0) return;
        Tabs.RemoveAt(index);
        if (tab == Selected)
        {
            Selected = null;
            if (FullScreen) SetFullScreen(false);
            if (Tabs.Count > 0) Select(Tabs[Math.Min(index, Tabs.Count - 1)]);
        }
        LayoutViews();
        Strip.Invalidate();
    }

    public void Select(StreamTab tab)
    {
        if (!Tabs.Contains(tab)) return;
        Selected = tab;
        Text = $"{tab.Channel} · Twurker";
        LayoutViews();
        Strip.Invalidate();
        if (ContainsFocus) tab.View?.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
        _manager.TabShown(tab);
    }

    public void SelectRelative(int step)
    {
        if (Selected is null || Tabs.Count < 2) return;
        var i = (Tabs.IndexOf(Selected) + step + Tabs.Count) % Tabs.Count;
        Select(Tabs[i]);
    }

    public void MoveTabTo(StreamTab tab, int index)
    {
        if (!Tabs.Remove(tab)) return;
        Tabs.Insert(Math.Clamp(index, 0, Tabs.Count), tab);
        Strip.Invalidate();
    }

    /// <summary>Only the selected tab's web view is shown; the others keep playing in the background.</summary>
    public void LayoutViews()
    {
        var minimized = WindowState == FormWindowState.Minimized;
        foreach (var tab in Tabs)
        {
            if (tab.View is not { } view) continue;
            var show = tab == Selected && !minimized;
            if (show) view.Bounds = _content.ClientRectangle;
            if (view.IsVisible != show) view.IsVisible = show;
        }
    }

    public void SetFullScreen(bool on)
    {
        if (on == FullScreen) return;
        FullScreen = on;
        SuspendLayout();
        if (on)
        {
            _stateBeforeFullScreen = WindowState;
            _boundsBeforeFullScreen = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            Strip.Visible = false;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
        }
        else
        {
            Strip.Visible = true;
            FormBorderStyle = FormBorderStyle.Sizable;
            Bounds = _boundsBeforeFullScreen;
            WindowState = _stateBeforeFullScreen;
        }
        ResumeLayout();
        LayoutViews();
    }

    public void CloseProgrammatically()
    {
        if (IsClosing || IsDisposed) return;
        _closingProgrammatically = true;
        Close();
    }

    /// <summary>Closes after the current event finishes (used when a drag empties this window).</summary>
    public void CloseProgrammaticallySoon()
    {
        _closingProgrammatically = true;
        if (IsHandleCreated) BeginInvoke(CloseProgrammatically);
        else CloseProgrammatically();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        _manager.HandleShortcut(this, keyData) || base.ProcessCmdKey(ref msg, keyData);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        IsClosing = true;
        _manager.SaveBounds(this);
        if (!_closingProgrammatically) _manager.WindowClosedByUser(this);
    }
}
