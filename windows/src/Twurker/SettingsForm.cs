using Twurker.Core;

namespace Twurker;

/// <summary>Streamers, Twitch account, general and playback settings, in rounded cards that follow
/// the Windows light or dark theme.</summary>
internal sealed class SettingsForm : Form
{
    private const int Width0 = 520;      // content width, in 96-DPI pixels
    private const int CardPadX = 18;
    private const int CardPadY = 12;
    private const int RowHeight0 = 38;
    /// <summary>Space around the content, the same on every side.</summary>
    private const int Margin0 = 24;
    /// <summary>Streamers shown at a time; the list scrolls past that.</summary>
    private const int VisibleRows = 6;

    private readonly AppModel _model;
    private readonly TwitchAccount _account;
    private readonly ToolTip _tips = new() { AutoPopDelay = 15000, InitialDelay = 300 };
    private readonly List<(string channel, StatusDot dot, TextLabel status, RoundButton gear)> _rows = [];
    private List<string> _shownChannels = [];

    // Rebuilt with the rest of the window when the theme changes.
    private TableLayoutPanel _main = null!;
    private ScrollList _list = null!;
    private ScrollList _scroll = null!;
    private InputBox _newChannel = null!;
    private TextLabel _addError = null!;
    private TextLabel _accountText = null!;
    private RoundButton _accountButton = null!;
    private RoundCheckBox _autoWhenViewed = null!;

    public SettingsForm(AppModel model, TwitchAccount account)
    {
        _model = model;
        _account = account;
        Text = L.T("settings.title");
        Icon = Ui.AppIcon(SystemInformation.IconSize);
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        Build();

        _model.Changed += OnModelChanged;
        _account.Changed += RefreshAccount;
        Theme.Changed += OnThemeChanged;
        FormClosed += (_, _) =>
        {
            _model.Changed -= OnModelChanged;
            _account.Changed -= RefreshAccount;
            Theme.Changed -= OnThemeChanged;
        };
    }

    private int S(int px) => LogicalToDeviceUnits(px);
    private int Inner => S(Width0) - S(CardPadX) * 2;
    private static Palette P => Theme.Current;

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
            Theme.ApplyTitleBar(this);
            Build();
        });
    }

    private void Build()
    {
        SuspendLayout();
        foreach (Control c in Controls.Cast<Control>().ToList()) c.Dispose();
        Controls.Clear();
        BackColor = P.Window;
        ForeColor = P.Text;

        _main = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = P.Window };
        _main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(Width0)));
        BuildStreamers();
        BuildAccount();
        BuildGeneral();
        BuildPlayback();
        _main.Location = new Point(S(Margin0), S(Margin0));
        _main.SizeChanged += (_, _) => FitToContent();
        // The whole window scrolls when it's taller than the screen allows.
        _scroll = new ScrollList { BackColor = P.Window, Step = S(RowHeight0) * 2 };
        _scroll.Content.Controls.Add(_main);
        Controls.Add(_scroll);
        ResumeLayout();
        RebuildRows();
        RefreshAccount();
        FitToContent();
        BlurOnClick(this);
    }

    /// <summary>Sizes the window to its content plus the same margin on all four sides, but no
    /// taller than the screen it's on; past that, the window scrolls.</summary>
    private void FitToContent()
    {
        if (_scroll is null) return;
        var size = _main.GetPreferredSize(Size.Empty);
        _main.Size = size;
        var contentHeight = size.Height + S(Margin0) * 2;
        var area = Screen.FromControl(this).WorkingArea;
        var chrome = Height - ClientSize.Height;
        var maxClient = Math.Max(S(320), area.Height / 2 - chrome);  // at most half the screen
        var clientHeight = Math.Min(contentHeight, maxClient);
        var scrolls = contentHeight > clientHeight;
        var clientWidth = size.Width + S(Margin0) * 2 + (scrolls ? _scroll.BarWidth : 0);
        ClientSize = new Size(clientWidth, clientHeight);
        _scroll.Bounds = new Rectangle(0, 0, clientWidth, clientHeight);
        _scroll.SetContentHeight(contentHeight);
        KeepOnScreen();
    }

    /// <summary>Moves the window, if needed, so all of it is inside the screen's working area.</summary>
    private void KeepOnScreen()
    {
        var area = Screen.FromControl(this).WorkingArea;
        var x = Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width));
        var y = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height));
        if (x != Left || y != Top) Location = new Point(x, y);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        FitToContent();
        // Open centered on the screen, fully visible.
        var area = Screen.FromControl(this).WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        KeepOnScreen();
    }

    /// <summary>Clicking anything outside the Add Streamer box (background, text, a gear, a
    /// checkbox, a dropdown) takes focus out of it.</summary>
    private void BlurOnClick(Control root)
    {
        if (root is InputBox or TextBox) return;
        root.MouseDown -= Blur;
        root.MouseDown += Blur;
        root.ControlAdded -= HookAdded;
        root.ControlAdded += HookAdded;
        foreach (Control c in root.Controls) BlurOnClick(c);
    }

    private void HookAdded(object? sender, ControlEventArgs e) => BlurOnClick(e.Control!);

    private void Blur(object? sender, MouseEventArgs e)
    {
        if (!_newChannel.Box.Focused) return;
        ActiveControl = null;
        Focus();
    }

    /// <summary>Scrolls the window so a control (the Add Streamer row) is in view.</summary>
    private void EnsureVisible(Control c)
    {
        var y = _scroll.Content.PointToClient(c.PointToScreen(Point.Empty)).Y;
        var bottom = y + c.Height + S(Margin0);
        if (bottom > _scroll.Offset + _scroll.Height) _scroll.ScrollTo(bottom - _scroll.Height);
        else if (y < _scroll.Offset) _scroll.ScrollTo(y - S(Margin0));
    }

    private Card Section(string title)
    {
        var first = _main.Controls.Count == 0;
        var heading = new TextLabel
        {
            Text = title,
            Font = Theme.UiFont(11f, FontStyle.Bold),
            ForeColor = P.Text,
            BackColor = P.Window,
            Margin = new Padding(0, first ? 0 : S(20), 0, S(8)),
        };
        heading.Fit();
        _main.Controls.Add(heading);
        var card = new Card
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(S(CardPadX), S(CardPadY), S(CardPadX), S(CardPadY)),
            Margin = Padding.Empty,
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Inner));
        _main.Controls.Add(card);
        return card;
    }

    private TextLabel Footer(Card card, string text)
    {
        var label = new TextLabel
        {
            Text = $"{L.T("settings.notePrefix")} {text}",
            Font = Font,
            MaximumSize = new Size(Inner, 0),  // wrap, never truncate
            ForeColor = P.TextDim,
            BackColor = P.Card,
            Margin = new Padding(0, S(8), 0, S(2)),
        };
        label.Fit();
        card.Controls.Add(label);
        return label;
    }

    private void BuildStreamers()
    {
        var card = Section(L.T("settings.streamers.header"));
        _list = new ScrollList { Margin = Padding.Empty, BackColor = P.Card, Step = S(RowHeight0) };
        card.Controls.Add(_list);

        _newChannel = new InputBox { Size = new Size(Inner - S(92), S(32)), Margin = Padding.Empty };
        _newChannel.Box.Hint = L.T("settings.streamers.addHint");
        _newChannel.Box.Font = Font;
        var add = new RoundButton { Text = L.T("settings.streamers.add"), Style = RoundButton.Kind.Accent, Enabled = false, Margin = new Padding(S(8), 0, 0, 0) };
        add.Size = new Size(S(84), S(32));
        _newChannel.Box.TextChanged += (_, _) => add.Enabled = _newChannel.Box.Text.Trim().Length > 0;
        _newChannel.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            AddChannel();
        };
        add.Click += (_, _) => AddChannel();
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(8), 0, 0), BackColor = P.Card };
        row.Controls.Add(_newChannel);
        row.Controls.Add(add);
        card.Controls.Add(row);

        _addError = new TextLabel { Font = Font, MaximumSize = new Size(Inner, 0), ForeColor = P.Danger, BackColor = P.Card, Visible = false, Margin = new Padding(0, S(6), 0, 0) };
        card.Controls.Add(_addError);
    }

    private void BuildAccount()
    {
        var card = Section(L.T("settings.account.header"));
        var row = new Panel { Size = new Size(Inner, S(36)), Margin = Padding.Empty, BackColor = P.Card };
        _accountText = new TextLabel { Ellipsis = true, BackColor = P.Card };
        _accountButton = new RoundButton();
        _accountButton.Click += async (_, _) =>
        {
            if (_account.IsSignedIn) await _account.SignOutAsync();
            else _account.ShowSignIn();
        };
        row.Controls.Add(_accountText);
        row.Controls.Add(_accountButton);
        card.Controls.Add(row);
        Footer(card, L.T("settings.account.note"));
    }

    private void BuildGeneral()
    {
        var card = Section(L.T("settings.general.header"));
        card.Controls.Add(DropdownRow(L.T("settings.general.frequency"), null,
            PollFrequencyInfo.All.Select(f => f.Title()).ToArray(),
            Array.IndexOf(PollFrequencyInfo.All, _model.Frequency),
            i => _model.Frequency = PollFrequencyInfo.All[i]));
        card.Controls.Add(CheckRow(new RoundCheckBox(), L.T("settings.general.startAtLogin"), L.T("settings.general.startAtLogin.info"),
            _model.StartAtLogin, v => _model.StartAtLogin = v));
        card.Controls.Add(CheckRow(new RoundCheckBox(), L.T("settings.general.activateOnLaunch"), L.T("settings.general.activateOnLaunch.info"),
            _model.ActivateOnLaunch, v => _model.ActivateOnLaunch = v));
        card.Controls.Add(CheckRow(new RoundCheckBox(), L.T("settings.general.startMinimized"), L.T("settings.general.startMinimized.info"),
            _model.StartMinimized, v => _model.StartMinimized = v));
        card.Controls.Add(CheckRow(new RoundCheckBox(), L.T("settings.general.notifyLive"), L.T("settings.general.notifyLive.info"),
            _model.NotifyLive, v => _model.NotifyLive = v));
    }

    private void BuildPlayback()
    {
        var card = Section(L.T("settings.playback.header"));
        _autoWhenViewed = new RoundCheckBox();
        card.Controls.Add(DropdownRow(L.T("settings.playback.quality"), L.T("settings.playback.quality.info"),
            StreamQualityInfo.All.Select(q => q.Title()).ToArray(),
            Array.IndexOf(StreamQualityInfo.All, _model.Quality),
            i =>
            {
                _model.Quality = StreamQualityInfo.All[i];
                _autoWhenViewed.Enabled = _model.Quality != StreamQuality.Auto;
            }));
        card.Controls.Add(CheckRow(_autoWhenViewed, L.T("settings.playback.autoWhenViewed"), L.T("settings.playback.autoWhenViewed.info"),
            _model.AutoWhenViewed, v => _model.AutoWhenViewed = v));
        _autoWhenViewed.Enabled = _model.Quality != StreamQuality.Auto;
        card.Controls.Add(CheckRow(new RoundCheckBox(), L.T("settings.playback.muteNew"), L.T("settings.playback.muteNew.info"),
            _model.MuteNewStreams, v => _model.MuteNewStreams = v));
        Footer(card, L.T("settings.playback.note"));
    }

    private Control CheckRow(RoundCheckBox box, string text, string? info, bool value, Action<bool> set)
    {
        box.Text = text;
        box.Font = Font;
        box.Checked = value;
        box.BackColor = P.Card;
        box.Margin = Padding.Empty;
        box.FitToText();
        box.CheckedChanged += (_, _) => set(box.Checked);
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(2), 0, S(2)), BackColor = P.Card };
        row.Controls.Add(box);
        if (info is not null) row.Controls.Add(InfoIcon(info, box.Height));
        return row;
    }

    private Control DropdownRow(string text, string? info, string[] items, int selected, Action<int> set)
    {
        var height = S(40);
        var row = new Panel { Size = new Size(Inner, height), Margin = new Padding(0, 0, 0, S(4)), BackColor = P.Card };
        var label = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = P.Card, Margin = Padding.Empty, Padding = Padding.Empty };
        var name = new TextLabel { Text = text, Font = Font, ForeColor = P.Text, BackColor = P.Card, Margin = Padding.Empty };
        name.Fit();
        name.Height = S(24);
        label.Controls.Add(name);
        if (info is not null) label.Controls.Add(InfoIcon(info, name.Height));
        label.Location = new Point(0, (height - label.PreferredSize.Height) / 2);
        var dropdown = new Dropdown(items, Math.Max(0, selected)) { Size = new Size(S(170), S(32)), Font = Font };
        dropdown.Location = new Point(Inner - dropdown.Width, (height - dropdown.Height) / 2);
        dropdown.SelectionChanged += set;
        row.Controls.Add(label);
        row.Controls.Add(dropdown);
        return row;
    }

    /// <summary>An info icon that explains the setting on hover.</summary>
    private Label InfoIcon(string info, int rowHeight)
    {
        var icon = new Label
        {
            Text = Ui.GlyphInfo,
            Font = Ui.IconFont(9f),
            ForeColor = P.TextDim,
            BackColor = P.Card,
            AutoSize = false,
            Size = new Size(S(22), rowHeight),
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(S(2), 0, 0, 0),
            AccessibleName = info,
        };
        _tips.SetToolTip(icon, info);
        return icon;
    }

    // MARK: streamer list

    private void RebuildRows()
    {
        var added = _shownChannels.Count > 0 && _model.Channels.Count > _shownChannels.Count;
        var addedAt = added ? _model.Channels.ToList().FindIndex(c => !_shownChannels.Contains(c)) : -1;
        var content = _list.Content;
        content.SuspendLayout();
        foreach (Control c in content.Controls.Cast<Control>().ToList()) c.Dispose();
        content.Controls.Clear();
        _rows.Clear();
        _shownChannels = _model.Channels.ToList();

        // Rows sit at fixed positions in the list's content panel, which moves as the list scrolls.
        var rowHeight = S(RowHeight0);
        var scrolls = _shownChannels.Count > VisibleRows;
        var width = Inner - (scrolls ? _list.BarWidth + S(4) : 0);
        _list.Size = new Size(Inner, rowHeight * Math.Clamp(_shownChannels.Count, 1, VisibleRows));

        if (_shownChannels.Count == 0)
        {
            content.Controls.Add(new TextLabel
            {
                Text = L.T("settings.streamers.empty"),
                Font = Font,
                ForeColor = P.TextDim,
                BackColor = P.Card,
                Bounds = new Rectangle(0, 0, width, rowHeight),
            });
        }
        for (var i = 0; i < _shownChannels.Count; i++)
        {
            var row = StreamerRow(_shownChannels[i], width, rowHeight, divider: i > 0);
            row.Location = new Point(0, i * rowHeight);
            content.Controls.Add(row);
        }
        content.ResumeLayout();
        _list.SetContentHeight(rowHeight * Math.Max(1, _shownChannels.Count));
        // Show the streamer you just added (the list is sorted, so it can land anywhere).
        if (addedAt >= 0) _list.ScrollTo(rowHeight * addedAt - (_list.Height - rowHeight) / 2);
        if (_main.IsHandleCreated) FitToContent();
        if (added && _newChannel.IsHandleCreated) EnsureVisible(_newChannel);  // keep the Add box in view
    }

    private Panel StreamerRow(string channel, int width, int height, bool divider)
    {
        var row = new Panel { Size = new Size(width, height), BackColor = P.Card };
        if (divider) row.Controls.Add(new Panel { Bounds = new Rectangle(0, 0, width, 1), BackColor = P.Dark ? P.CardBorder : P.Window });
        var status = _model.Status(channel);
        var dot = new StatusDot
        {
            ForeColor = Ui.StatusColor(status),
            BackColor = P.Card,
            Bounds = new Rectangle(0, 0, S(18), height),
        };
        var name = new TextLabel
        {
            Text = channel,
            Font = Font,
            ForeColor = P.Text,
            BackColor = P.Card,
            Bounds = new Rectangle(S(24), 0, S(200), height),
            Ellipsis = true,
        };
        var statusLabel = new TextLabel
        {
            Text = status,
            Font = Font,
            ForeColor = P.TextDim,
            BackColor = P.Card,
            Bounds = new Rectangle(S(228), 0, width - S(228) - S(80), height),
            Ellipsis = true,
            AlignRight = true,
        };
        var gear = IconButton(Ui.GlyphSettings, width - S(70));
        gear.TextColor = _model.Prefs(channel).IsDefault ? P.Text : P.Accent;
        // Clicking the gear while its menu is open closes it: the click that closes the menu
        // also reaches the gear, so ignore a click that comes right after the menu closed.
        long closedAt = 0;
        gear.Click += (_, _) =>
        {
            if (Environment.TickCount64 - closedAt < 300) return;
            var menu = ChannelMenu(channel);
            menu.Closed += (_, _) => closedAt = Environment.TickCount64;
            menu.Show(gear, new Point(0, gear.Height + S(2)));
        };
        _tips.SetToolTip(gear, L.T(_model.Prefs(channel).IsDefault ? "settings.streamers.settingsFor" : "settings.streamers.settingsForCustomized", ("channel", channel)));
        var remove = IconButton(Ui.GlyphRemove, width - S(34));
        remove.TextColor = Ui.Offline;  // the same red as an offline status dot
        // After the click finishes: removing rebuilds the list, which disposes this button.
        remove.Click += (_, _) => BeginInvoke(() => _model.RemoveChannel(channel));
        _tips.SetToolTip(remove, L.T("settings.streamers.remove", ("channel", channel)));

        row.Controls.AddRange([dot, name, statusLabel, gear, remove]);
        _rows.Add((channel, dot, statusLabel, gear));
        return row;

        RoundButton IconButton(string glyph, int x) => new()
        {
            Text = glyph,
            Font = Ui.IconFont(10f),
            Style = RoundButton.Kind.Ghost,
            Bounds = new Rectangle(x, (height - S(32)) / 2, S(32), S(32)),
        };
    }

    /// <summary>Per-streamer settings, plus this week's watch time.</summary>
    private ContextMenuStrip ChannelMenu(string channel)
    {
        var p = _model.Prefs(channel);
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem(L.T("streamer.autoOpen"), null,
            (_, _) => _model.SetPrefs(channel, p with { AutoOpen = !p.AutoOpen })) { Checked = p.AutoOpen, CheckOnClick = true });

        var sound = new ToolStripMenuItem(L.T("streamer.sound"));
        foreach (var m in ChannelMuteInfo.All)
            sound.DropDownItems.Add(new ToolStripMenuItem(m.Title(), null, (_, _) => _model.SetPrefs(channel, p with { Mute = m })) { Checked = p.Mute == m, CheckOnClick = true });
        menu.Items.Add(sound);

        var quality = new ToolStripMenuItem(L.T("streamer.quality"));
        quality.DropDownItems.Add(new ToolStripMenuItem(L.T("streamer.qualityDefault", ("quality", _model.Quality.Title())), null,
            (_, _) => _model.SetPrefs(channel, p with { Quality = null })) { Checked = p.Quality is null, CheckOnClick = true });
        foreach (var q in StreamQualityInfo.All)
            quality.DropDownItems.Add(new ToolStripMenuItem(q.Title(), null, (_, _) => _model.SetPrefs(channel, p with { Quality = q })) { Checked = p.Quality == q, CheckOnClick = true });
        menu.Items.Add(quality);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(L.T("streamer.watchedThisWeek", ("time", WatchLog.Format(_model.WatchTimeThisWeek(channel))))) { Enabled = false });
        Theme.StyleMenu(menu);
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        return menu;
    }

    private void AddChannel()
    {
        var raw = _newChannel.Box.Text;
        if (raw.Trim().Length == 0) return;
        if (_model.AddChannel(raw) is string error)
        {
            _addError.Text = error;
            _addError.Fit();
            _addError.Visible = true;
            FitToContent();
        }
        else
        {
            if (_addError.Visible)
            {
                _addError.Visible = false;
                FitToContent();
            }
            _newChannel.Box.Clear();
        }
    }

    private void OnModelChanged()
    {
        if (IsDisposed) return;
        if (!_model.Channels.SequenceEqual(_shownChannels))
        {
            RebuildRows();
            return;
        }
        foreach (var (channel, dot, status, gear) in _rows)
        {
            var text = _model.Status(channel);
            status.Text = text;
            dot.ForeColor = Ui.StatusColor(text);
            gear.TextColor = _model.Prefs(channel).IsDefault ? P.Text : P.Accent;
            gear.Invalidate();
        }
    }

    private void RefreshAccount()
    {
        if (IsDisposed) return;
        var row = _accountButton.Parent!;
        if (_account.IsSignedIn)
        {
            _accountText.Text = L.T("settings.account.signedIn", ("username", _account.Username ?? L.T("settings.account.signedInFallback")));
            _accountText.ForeColor = P.SignedIn;
            _accountText.Font = Theme.UiFont(9f, FontStyle.Bold);
            _accountButton.Text = L.T("settings.account.signOut");
            _accountButton.Style = RoundButton.Kind.Standard;
        }
        else
        {
            _accountText.Text = L.T("settings.account.signedOut");
            _accountText.ForeColor = P.TextDim;
            _accountText.Font = Font;
            _accountButton.Text = L.T("settings.account.signIn");
            _accountButton.Style = RoundButton.Kind.Accent;
        }
        _accountButton.Size = _accountButton.GetPreferredSize(Size.Empty);
        _accountButton.Location = new Point(row.Width - _accountButton.Width, (row.Height - _accountButton.Height) / 2);
        _accountText.Bounds = new Rectangle(0, 0, _accountButton.Left - S(8), row.Height);
        _accountButton.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tips.Dispose();
        base.Dispose(disposing);
    }
}
