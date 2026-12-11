using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Twurker;

/// <summary>Icons, colors and fonts shared by the windows.</summary>
internal static class Ui
{
    public static readonly Color Purple = Color.FromArgb(0x91, 0x46, 0xFF);
    public static readonly Color StripBack = Color.FromArgb(0x0E, 0x0E, 0x10);
    public static readonly Color TabBack = Color.FromArgb(0x18, 0x18, 0x1B);
    public static readonly Color TabSelected = Color.FromArgb(0x26, 0x26, 0x2C);
    public static readonly Color TabHover = Color.FromArgb(0x1F, 0x1F, 0x23);
    public static readonly Color TextBright = Color.FromArgb(0xEF, 0xEF, 0xF1);
    public static readonly Color TextDim = Color.FromArgb(0xAD, 0xAD, 0xB8);
    public static readonly Color Online = Color.FromArgb(0x22, 0xC5, 0x5E);
    public static readonly Color Offline = Color.FromArgb(0xEF, 0x44, 0x44);
    public static readonly Color Unknown = Color.FromArgb(0x9C, 0xA3, 0xAF);

    /// <summary>Windows 11's icon font, or Windows 10's.</summary>
    public static string IconFontFamily { get; } = PickIconFont();

    private static string PickIconFont()
    {
        using var fonts = new InstalledFontCollection();
        return fonts.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    }

    public static Font IconFont(float points) => new(IconFontFamily, points, FontStyle.Regular, GraphicsUnit.Point);

    public const string GlyphInfo = "\uE946";
    public const string GlyphSettings = "\uE713";
    public const string GlyphRemove = "\uE738";
    public const string GlyphClose = "\uE8BB";
    public const string GlyphCheck = "\uE73E";
    public const string GlyphChevronDown = "\uE70D";

    /// <summary>The app icon at a given size (from the multi-size Twurker.ico).</summary>
    public static Icon AppIcon(Size size)
    {
        using var stream = typeof(Ui).Assembly.GetManifestResourceStream("Twurker.ico")!;
        return new Icon(stream, size);
    }

    public static Bitmap AppImage(int size)
    {
        using var icon = AppIcon(new Size(size, size));
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawIcon(icon, new Rectangle(0, 0, size, size));
        return bmp;
    }

    /// <summary>Tray icon: the app icon in color while polling, faded gray while it's off.</summary>
    public static Icon TrayIcon(bool active)
    {
        var size = SystemInformation.SmallIconSize;
        if (active) return AppIcon(size);
        using var color = AppImage(size.Width);
        using var gray = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(gray))
        using (var attrs = new ImageAttributes())
        {
            attrs.SetColorMatrix(new ColorMatrix(
            [
                [0.30f, 0.30f, 0.30f, 0, 0],
                [0.59f, 0.59f, 0.59f, 0, 0],
                [0.11f, 0.11f, 0.11f, 0, 0],
                [0, 0, 0, 0.6f, 0],
                [0.15f, 0.15f, 0.15f, 0, 1],
            ]));
            g.DrawImage(color, new Rectangle(0, 0, size.Width, size.Height), 0, 0, size.Width, size.Height, GraphicsUnit.Pixel, attrs);
        }
        return Icon.FromHandle(gray.GetHicon());
    }

    /// <summary>A small colored dot for menu items (green online, red offline, gray otherwise).</summary>
    public static Bitmap Dot(Color color, int size = 16)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        var d = size * 0.55f;
        g.FillEllipse(brush, (size - d) / 2, (size - d) / 2, d, d);
        return bmp;
    }

    public static Color StatusColor(string status) =>
        Core.ChannelStatus.IsOnline(status) ? Online : status == "offline" ? Offline : Unknown;
}
