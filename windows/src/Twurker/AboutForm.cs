namespace Twurker;

/// <summary>Twurker's About window: icon, name, version with a Release Notes link under it,
/// then the description and credits. Everything is centered, with the same margin on every side.</summary>
internal sealed class AboutForm : Form
{
    private const string Repository = "github.com/maktig/twurker";
    private const string Email = "shawn@northerncold.net";
    private const int ContentWidth0 = 300;
    private const int Margin0 = 28;

    public AboutForm()
    {
        Text = "About Twurker";
        Icon = Ui.AppIcon(SystemInformation.IconSize);
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        Build();
        Theme.Changed += OnThemeChanged;
        FormClosed += (_, _) => Theme.Changed -= OnThemeChanged;
    }

    private int S(int px) => LogicalToDeviceUnits(px);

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

    /// <summary>Stacks the pieces top to bottom, each centered, then sizes the window around them.</summary>
    private void Build()
    {
        SuspendLayout();
        foreach (Control c in Controls.Cast<Control>().ToList()) c.Dispose();
        Controls.Clear();
        var p = Theme.Current;
        BackColor = p.Window;
        var width = S(ContentWidth0);
        var y = S(Margin0);

        void Place(Control c, int gapBefore)
        {
            y += S(gapBefore);
            var size = c.GetPreferredSize(new Size(width, 0));
            size.Width = Math.Min(size.Width, width);
            c.Bounds = new Rectangle(S(Margin0) + (width - size.Width) / 2, y, size.Width, size.Height);
            Controls.Add(c);
            y += size.Height;
        }

        Label Line(string text, Font? font = null, Color? color = null) => new()
        {
            Text = text,
            AutoSize = false,
            MaximumSize = new Size(width, 0),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = font ?? Font,
            ForeColor = color ?? p.Text,
            BackColor = p.Window,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
        };

        LinkLabel Link(string text, Action open)
        {
            var link = new LinkLabel
            {
                Text = text,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                LinkColor = p.Accent,
                ActiveLinkColor = p.Accent,
                VisitedLinkColor = p.Accent,
                LinkBehavior = LinkBehavior.HoverUnderline,
                BackColor = p.Window,
                Padding = Padding.Empty,
            };
            link.LinkClicked += (_, _) => open();
            return link;
        }

        Place(new PictureBox { Image = Ui.AppImage(S(96)), Size = new Size(S(96), S(96)), SizeMode = PictureBoxSizeMode.Zoom, BackColor = p.Window }, 0);
        Place(Line("Twurker", Theme.UiFont(15f, FontStyle.Bold)), 10);
        Place(Line($"Version {Application.ProductVersion}", color: p.TextDim), 2);
        Place(Link("Release Notes", ReleaseNotes.Open), 2);
        Place(Line("Twurker, short for Twitch lurker, is a Windows system tray app that checks to see when your favorite "
                   + "Twitch streamers are live and automatically launches their stream"), 16);
        Place(Line("Created by Shawn Hurd"), 16);
        Place(Link(Email, () => Shell.Open($"mailto:{Email}")), 2);
        Place(Line("This application is open source on GitHub"), 16);
        Place(Link(Repository, () => Shell.Open($"https://{Repository}")), 2);

        ClientSize = new Size(width + S(Margin0) * 2, y + S(Margin0));
        ResumeLayout();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
