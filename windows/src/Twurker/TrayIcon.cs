using Microsoft.Win32;
using Twurker.Core;

namespace Twurker;

/// <summary>
/// The system tray icon. Left-click turns polling on or off (color = on, gray = off).
/// Right-click opens the menu.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly AppModel _model;
    private readonly Action _showSettings;
    private readonly Action _quit;
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu = new();
    private Size _iconSize;
    private Icon? _onIcon;
    private Icon? _offIcon;
    private AboutForm? _about;

    public LiveNotifier Notifier { get; }

    public TrayIcon(AppModel model, Action showSettings, Action quit)
    {
        _model = model;
        _showSettings = showSettings;
        _quit = quit;
        _icon = new NotifyIcon { ContextMenuStrip = _menu, Visible = true };
        Notifier = new LiveNotifier(_icon);
        _icon.BalloonTipClicked += (_, _) => Notifier.BalloonClicked();
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) _model.SetActive(!_model.IsActive);
        };
        _menu.Opening += (_, e) =>
        {
            Build();
            e.Cancel = false;
        };
        _model.Changed += Refresh;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        LoadIcons();
        Refresh();
    }

    /// <summary>Loads the tray frames for the current tray size. Returns false if they're already loaded.</summary>
    private bool LoadIcons()
    {
        var size = Ui.TrayIconSize();
        if (size == _iconSize && _onIcon is not null) return false;
        var (oldOn, oldOff) = (_onIcon, _offIcon);
        _iconSize = size;
        _onIcon = Ui.TrayIcon(active: true, size);
        _offIcon = Ui.TrayIcon(active: false, size);
        if (oldOn is not null) Refresh();
        oldOn?.Dispose();
        oldOff?.Dispose();
        return true;
    }

    // Display scaling changes arrive as either event, depending on how they were made.
    private void OnDisplayChanged(object? sender, EventArgs e) => LoadIcons();

    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.Desktop or UserPreferenceCategory.General) LoadIcons();
    }

    private void Refresh()
    {
        _icon.Icon = _model.IsActive ? _onIcon : _offIcon;
        _icon.Text = _model.IsActive
            ? L.T("menu.tooltip.on")
            : L.T("menu.tooltip.off");
    }

    private void Build()
    {
        _menu.SuspendLayout();
        foreach (var old in _menu.Items.OfType<ToolStripItem>().ToList()) old.Dispose();
        _menu.Items.Clear();
        var items = _menu.Items;

        var header = !_model.IsActive ? L.T("menu.polling.off")
            : _model.NextCheck is DateTime next && !_model.Checking ? L.T("menu.polling.next", ("time", next.ToString("t")))
            : L.T("menu.polling.checking");
        items.Add(Disabled(header));

        if (_model.Channels.Count == 0) items.Add(Disabled(L.T("menu.noStreamers")));
        // Online streamers first, so they're never tucked into "More Streamers".
        var streamers = _model.Channels
            .Select(c => (channel: c, status: _model.Status(c)))
            .OrderBy(x => Core.ChannelStatus.IsOnline(x.status) ? 0 : 1)
            .Select(x => (ToolStripItem)new ToolStripMenuItem($"{x.channel}: {x.status}", null, (_, _) => _model.OpenStream(x.channel, activate: true))
            {
                Tag = Ui.StatusColor(x.status),
                ToolTipText = L.T("menu.openChannel", ("channel", x.channel)),
            })
            .ToList();
        AddCapped(items, streamers, RowsThatFit(reserved: 14), L.T("menu.moreStreamers"));

        var windows = _model.Windows;
        if (windows.HasTabs)
        {
            items.Add(new ToolStripSeparator());
            items.Add(new ToolStripMenuItem(L.T(windows.AllMuted ? "menu.unmuteAll" : "menu.muteAll"), null, (_, _) => windows.ToggleMuteAll())
            {
                ShortcutKeyDisplayString = "Ctrl+Alt+Shift+M",
            });
        }
        if (windows.WindowCount > 1) items.Add(new ToolStripMenuItem(L.T("menu.mergeWindows"), null, (_, _) => windows.MergeWindows()));
        if (_model.Channels.Count > 0) items.Add(WatchTimeItem());

        items.Add(new ToolStripSeparator());
        items.Add(new ToolStripMenuItem(L.T(_model.IsActive ? "menu.pollingOff" : "menu.pollingOn"), null, (_, _) => _model.SetActive(!_model.IsActive)));
        items.Add(new ToolStripMenuItem(L.T("menu.checkNow"), null, (_, _) => _model.CheckNow()));

        items.Add(new ToolStripSeparator());
        items.Add(new ToolStripMenuItem(L.T("menu.settings"), null, (_, _) => _showSettings()));
        items.Add(new ToolStripMenuItem(L.T("menu.about"), null, (_, _) => ShowAbout()));
        items.Add(new ToolStripSeparator());
        items.Add(new ToolStripMenuItem(L.T("menu.quit"), null, (_, _) => _quit()));
        Theme.StyleMenu(_menu);
        _menu.ResumeLayout();
    }

    /// <summary>"Watch Time This Week": how long each streamer's tab has been open since the week began.</summary>
    private ToolStripMenuItem WatchTimeItem()
    {
        var item = new ToolStripMenuItem(L.T("menu.watchTime"));
        var times = _model.Channels.Select(c => (c, t: _model.WatchTimeThisWeek(c))).Where(x => x.t >= 60).OrderByDescending(x => x.t).ToList();
        if (times.Count == 0)
        {
            item.DropDownItems.Add(Disabled(L.T("menu.watchTime.none")));
            return item;
        }
        var rows = times.Select(x => (ToolStripItem)Disabled($"{x.c}: {WatchLog.Format(x.t)}")).ToList();
        AddCapped(item.DropDownItems, rows, RowsThatFit(reserved: 3), L.T("menu.more"));
        if (times.Count > 1)
        {
            item.DropDownItems.Add(new ToolStripSeparator());
            item.DropDownItems.Add(Disabled(L.T("menu.watchTime.total", ("time", WatchLog.Format(times.Sum(x => x.t))))));
        }
        return item;
    }

    public void ShowHint(string title, string text) => _icon.ShowBalloonTip(8000, title, text, ToolTipIcon.Info);

    /// <summary>How many menu rows fit in 85% of the screen's height, leaving room for
    /// <paramref name="reserved"/> other rows. Menus never grow past the screen and need no scrolling.</summary>
    private int RowsThatFit(int reserved)
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        var k = _menu.DeviceDpi / 96f;
        using var font = Theme.UiFont(9.5f);
        var row = TextRenderer.MeasureText("Ag", font).Height + (int)(12 * k) + 1;
        return Math.Max(5, (int)(area.Height * 0.85 / row) - reserved);
    }

    /// <summary>Adds up to <paramref name="cap"/> items; the rest go into a "More" submenu, which
    /// is capped the same way.</summary>
    private void AddCapped(ToolStripItemCollection target, List<ToolStripItem> items, int cap, string more)
    {
        if (items.Count <= cap)
        {
            foreach (var i in items) target.Add(i);
            return;
        }
        foreach (var i in items.Take(cap - 1)) target.Add(i);
        var rest = items.Skip(cap - 1).ToList();
        var sub = new ToolStripMenuItem($"{more} ({rest.Count})");
        AddCapped(sub.DropDownItems, rest, RowsThatFit(reserved: 0), more);
        target.Add(sub);
    }

    private static ToolStripMenuItem Disabled(string text) => new(text) { Enabled = false };

    private void ShowAbout()
    {
        if (_about is null || _about.IsDisposed) _about = new AboutForm();
        _about.Show();
        _about.Activate();
    }

    public void Dispose()
    {
        _model.Changed -= Refresh;
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _onIcon?.Dispose();
        _offIcon?.Dispose();
        _about?.Dispose();
    }
}
