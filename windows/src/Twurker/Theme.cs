using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Twurker;

/// <summary>Colors for one Windows theme (light or dark), modeled on Windows 11 and Microsoft Edge.</summary>
internal sealed record Palette(
    bool Dark,
    Color Window, Color Card, Color CardBorder,
    Color Text, Color TextDim,
    Color Input, Color InputBorder, Color InputHover,
    Color Button, Color ButtonHover, Color ButtonPressed, Color ButtonBorder,
    Color Accent, Color AccentText,
    Color MenuBack, Color MenuHover, Color MenuText, Color MenuTextDim, Color MenuSeparator, Color MenuBorder,
    Color StripBack, Color TabBack, Color TabHover, Color TabSelected, Color TabText, Color TabTextDim, Color TabButtonHover,
    Color SignedIn, Color Danger)
{
    public static readonly Palette Light = new(
        Dark: false,
        Window: Rgb(0xF3F3F3), Card: Rgb(0xFBFBFB), CardBorder: Rgb(0xE5E5E5),
        Text: Rgb(0x1B1B1B), TextDim: Rgb(0x5F5F5F),
        Input: Rgb(0xFFFFFF), InputBorder: Rgb(0xC8C8C8), InputHover: Rgb(0xF9F9F9),
        Button: Rgb(0xFEFEFE), ButtonHover: Rgb(0xF5F5F5), ButtonPressed: Rgb(0xEBEBEB), ButtonBorder: Rgb(0xD1D1D1),
        Accent: Rgb(0x772CE8), AccentText: Color.White,
        MenuBack: Rgb(0xF9F9F9), MenuHover: Rgb(0xEAEAEA), MenuText: Rgb(0x1B1B1B), MenuTextDim: Rgb(0x8A8A8A),
        MenuSeparator: Rgb(0xE0E0E0), MenuBorder: Rgb(0xD5D5D5),
        StripBack: Rgb(0xE9E9EB), TabBack: Rgb(0xE9E9EB), TabHover: Rgb(0xDCDCDF), TabSelected: Rgb(0xFFFFFF),
        TabText: Rgb(0x1B1B1B), TabTextDim: Rgb(0x5F5F5F), TabButtonHover: Rgb(0xD0D0D4),
        SignedIn: Rgb(0x0F7B0F), Danger: Rgb(0xC42B1C));

    public static readonly Palette DarkTheme = new(
        Dark: true,
        Window: Rgb(0x202020), Card: Rgb(0x2B2B2B), CardBorder: Rgb(0x1D1D1D),
        Text: Rgb(0xFFFFFF), TextDim: Rgb(0xC5C5C5),
        Input: Rgb(0x2D2D2D), InputBorder: Rgb(0x4A4A4A), InputHover: Rgb(0x323232),
        Button: Rgb(0x373737), ButtonHover: Rgb(0x3F3F3F), ButtonPressed: Rgb(0x313131), ButtonBorder: Rgb(0x474747),
        Accent: Rgb(0x7C3AED), AccentText: Color.White,
        MenuBack: Rgb(0x2C2C2C), MenuHover: Rgb(0x3D3D3D), MenuText: Rgb(0xFFFFFF), MenuTextDim: Rgb(0x8F8F8F),
        MenuSeparator: Rgb(0x454545), MenuBorder: Rgb(0x454545),
        StripBack: Rgb(0x0E0E10), TabBack: Rgb(0x18181B), TabHover: Rgb(0x1F1F23), TabSelected: Rgb(0x26262C),
        TabText: Rgb(0xEFEFF1), TabTextDim: Rgb(0xADADB8), TabButtonHover: Rgb(0x35353B),
        SignedIn: Rgb(0x6CCB5F), Danger: Rgb(0xFF99A4));

    private static Color Rgb(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
}

/// <summary>Follows the Windows "app mode" (Settings > Personalization > Colors), live.</summary>
internal static class Theme
{
    public static Palette Current { get; private set; } = Read();

    /// <summary>Windows switched between light and dark.</summary>
    public static event Action? Changed;

    static Theme()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)) return;
            var now = Read();
            if (now.Dark == Current.Dark) return;
            Current = now;
            Changed?.Invoke();
        };
    }

    private static Palette Read()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0 ? Palette.DarkTheme : Palette.Light;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return Palette.Light;
        }
    }

    public static bool IsWindows11 { get; } = Environment.OSVersion.Version.Build >= 22000;

    public static Font UiFont(float points = 9f, FontStyle style = FontStyle.Regular) => new("Segoe UI", points, style);

    // MARK: window chrome (DWM)

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmWindowCornerPreference = 33;
    private const int CornerRound = 2;
    private const int CornerRoundSmall = 3;

    /// <summary>Dark or light title bar to match the theme.</summary>
    public static void ApplyTitleBar(Form form)
    {
        if (!form.IsHandleCreated) return;
        var dark = Current.Dark ? 1 : 0;
        DwmSetWindowAttribute(form.Handle, DwmUseImmersiveDarkMode, ref dark, sizeof(int));
    }

    /// <summary>Rounded window corners (Windows 11; ignored on Windows 10).</summary>
    public static void RoundCorners(IntPtr hwnd, bool small)
    {
        var pref = small ? CornerRoundSmall : CornerRound;
        DwmSetWindowAttribute(hwnd, DwmWindowCornerPreference, ref pref, sizeof(int));
    }

    // MARK: menus

    /// <summary>Styles a menu and its submenus like Microsoft Edge's: themed colors, roomy rows,
    /// rounded highlight and rounded corners.</summary>
    public static void StyleMenu(ToolStripDropDown menu)
    {
        var p = Current;
        menu.Renderer = new MenuRenderer(p);
        menu.BackColor = p.MenuBack;
        menu.ForeColor = p.MenuText;
        menu.Font = UiFont(9.5f);
        var k = menu.DeviceDpi / 96f;
        menu.Padding = new Padding((int)(4 * k), (int)(4 * k), (int)(4 * k), (int)(4 * k));
        if (menu is ToolStripDropDownMenu dm)
        {
            // MenuRenderer draws each row itself (mark and text at fixed positions), so Windows'
            // own margin columns are off.
            dm.ShowImageMargin = false;
            dm.ShowCheckMargin = false;
        }
        if (menu.IsHandleCreated) RoundCorners(menu.Handle, small: false);
        else menu.HandleCreated += (_, _) => RoundCorners(menu.Handle, small: false);
        foreach (ToolStripItem item in menu.Items)
        {
            item.ForeColor = p.MenuText;
            if (item is not ToolStripMenuItem mi) continue;
            // Extra width on the right covers the text being drawn further in than Windows places it.
            mi.Padding = new Padding(0, (int)(6 * k), (int)(MenuRenderer.TextIndent * k), (int)(6 * k));
            if (mi.HasDropDownItems) StyleMenu(mi.DropDown);
        }
    }

    /// <summary>A menu item that can show a check mark (CheckOnClick) or a status dot (a Color in Tag).</summary>
    public static bool HasMark(ToolStripMenuItem item) => item.Checked || item.CheckOnClick || item.Tag is Color;

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class MenuRenderer(Palette p) : ToolStripRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(p.MenuBack);

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        // Windows 11 draws its own border around rounded windows.
        if (Theme.IsWindows11) return;
        using var pen = new Pen(p.MenuBorder);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2);
        using var path = Theme.RoundRect(r, 4);
        using var brush = new SolidBrush(p.MenuHover);
        g.FillPath(brush, path);
    }

    /// <summary>Draws the text centered in the row's full height (the default places it by the
    /// row's padding, which can leave it high).</summary>
    /// <summary>Where every row's text starts, from the row's left edge, in 96-DPI pixels.</summary>
    public const int TextIndent = 34;

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        var color = e.Item.Enabled ? p.MenuText : p.MenuTextDim;
        var flags = (e.TextFormat & ~(TextFormatFlags.Top | TextFormatFlags.Bottom)) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        var r = new Rectangle(e.TextRectangle.X, 0, e.TextRectangle.Width, e.Item.Height);
        // The main label (the shortcut text also comes through here, right-aligned) starts at a fixed
        // indent, with its check mark or status dot centered between the menu's edge and the text.
        if (e.Item is ToolStripMenuItem mi && e.Text == mi.Text)
        {
            var k = (mi.Owner?.DeviceDpi ?? 96) / 96f;
            var x = (int)(TextIndent * k);
            r = new Rectangle(x, 0, Math.Max(r.Right, x + r.Width) - x, e.Item.Height);
            flags &= ~(TextFormatFlags.HorizontalCenter | TextFormatFlags.Right);
            DrawMark(e.Graphics, mi, x, color);
        }
        TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, r, color, flags);
    }

    /// <summary>Check mark or status dot, centered between the menu's left edge and the text.</summary>
    private static void DrawMark(Graphics g, ToolStripMenuItem item, int textX, Color color)
    {
        if (!item.Checked && item.Tag is not Color) return;
        var k = (item.Owner?.DeviceDpi ?? 96) / 96f;
        // The menu's edge is Padding.Left to the left of the row.
        var edge = -(item.Owner?.Padding.Left ?? 0);
        var cx = (edge + textX) / 2f;
        var cy = item.Height / 2f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (item.Checked)
        {
            var s = 12 * k;
            var x = cx - s / 2;
            var y = cy - s / 2;
            using var pen = new Pen(color, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, [new PointF(x + 0.12f * s, y + 0.52f * s), new PointF(x + 0.40f * s, y + 0.80f * s), new PointF(x + 0.90f * s, y + 0.22f * s)]);
        }
        else if (item.Tag is Color dot)
        {
            var d = 9 * k;
            using var brush = new SolidBrush(dot);
            g.FillEllipse(brush, cx - d / 2, cy - d / 2, d, d);
        }
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var y = e.Item.Height / 2;
        using var pen = new Pen(p.MenuSeparator);
        e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
    }

    // Marks are drawn with the text (DrawMark), centered in our own gutter.
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }
    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e) { }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Enabled == false ? p.MenuTextDim : p.MenuText;
        base.OnRenderArrow(e);
    }
}
