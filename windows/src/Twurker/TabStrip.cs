using System.Drawing.Drawing2D;
using Twurker.Core;

namespace Twurker;

/// <summary>
/// The row of stream tabs at the top of a stream window. Each tab has a speaker button (mute
/// just that stream), its name and a close button. Drag a tab sideways to reorder it, off the
/// strip to give it its own window, or onto another stream window's strip to move it there.
/// </summary>
internal sealed class TabStrip : Control
{
    private readonly StreamWindow _window;
    private readonly StreamWindowManager _manager;
    private readonly ToolTip _tip = new() { InitialDelay = 500, ReshowDelay = 100 };
    private string? _tipText;

    private StreamTab? _hoverTab;
    private Part _hoverPart;
    private StreamTab? _pressedTab;
    private Part _pressedPart;
    private Point _pressedAt;
    private bool _dragging;

    private enum Part { None, Body, Mute, Close }

    private static Palette P => Theme.Current;

    public TabStrip(StreamWindow window, StreamWindowManager manager)
    {
        _window = window;
        _manager = manager;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw, true);
        Height = Scale(36);
        Font = Theme.UiFont(9f);
    }

    private float Factor => DeviceDpi / 96f;
    private int Scale(int px) => (int)Math.Round(px * Factor);

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Height = Scale(36);
    }

    // MARK: geometry

    private Rectangle TabRect(int index)
    {
        var count = Math.Max(1, _window.Tabs.Count);
        var left = Scale(6);
        var width = Math.Clamp((Width - left * 2) / count, Scale(110), Scale(220));
        return new Rectangle(left + index * width, Scale(4), width - Scale(2), Height - Scale(4));
    }

    private Rectangle MuteRect(Rectangle tab) => new(tab.X + Scale(6), tab.Y + (tab.Height - Scale(24)) / 2, Scale(24), Scale(24));
    private Rectangle CloseRect(Rectangle tab) => new(tab.Right - Scale(26), tab.Y + (tab.Height - Scale(20)) / 2, Scale(20), Scale(20));

    private (StreamTab? tab, Part part) HitTest(Point p)
    {
        for (var i = 0; i < _window.Tabs.Count; i++)
        {
            var r = TabRect(i);
            if (!r.Contains(p)) continue;
            var tab = _window.Tabs[i];
            if (MuteRect(r).Contains(p)) return (tab, Part.Mute);
            if (CloseRect(r).Contains(p)) return (tab, Part.Close);
            return (tab, Part.Body);
        }
        return (null, Part.None);
    }

    private int IndexAt(int x)
    {
        for (var i = 0; i < _window.Tabs.Count; i++)
            if (x < TabRect(i).Right) return i;
        return _window.Tabs.Count - 1;
    }

    // MARK: painting

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(P.StripBack);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var iconFont = Ui.IconFont(9.5f);
        using var smallIconFont = Ui.IconFont(7.5f);
        for (var i = 0; i < _window.Tabs.Count; i++)
        {
            var tab = _window.Tabs[i];
            var r = TabRect(i);
            var selected = tab == _window.Selected;
            var back = selected ? P.TabSelected : tab == _hoverTab ? P.TabHover : P.TabBack;
            using (var path = TopRounded(r, Scale(6)))
            using (var brush = new SolidBrush(back))
                g.FillPath(brush, path);
            if (selected)
            {
                using var accent = new SolidBrush(Ui.Purple);
                g.FillRectangle(accent, r.X + Scale(6), r.Y, r.Width - Scale(12), Scale(2));
            }

            var mute = MuteRect(r);
            if (tab == _hoverTab && _hoverPart == Part.Mute) FillCircle(g, mute, P.TabButtonHover);
            TextRenderer.DrawText(g, TabAudio.Glyph(tab.Muted), iconFont, mute,
                tab.Muted ? P.TabTextDim : P.TabText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            var close = CloseRect(r);
            if (tab == _hoverTab && _hoverPart == Part.Close) FillCircle(g, close, P.TabButtonHover);
            TextRenderer.DrawText(g, Ui.GlyphClose, smallIconFont, close, P.TabTextDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            var text = Rectangle.FromLTRB(mute.Right + Scale(6), r.Y, close.Left - Scale(4), r.Bottom);
            TextRenderer.DrawText(g, tab.Channel, Font, text, selected ? P.TabText : P.TabTextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    private static void FillCircle(Graphics g, Rectangle r, Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, r);
    }

    private static GraphicsPath TopRounded(Rectangle r, int radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
        path.CloseFigure();
        return path;
    }

    // MARK: mouse

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var (tab, part) = HitTest(e.Location);
        if (tab is null) return;
        if (e.Button == MouseButtons.Left)
        {
            _pressedTab = tab;
            _pressedPart = part;
            _pressedAt = e.Location;
            _dragging = false;
            if (part == Part.Body) _window.Select(tab);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pressedTab is { } pressed && e.Button == MouseButtons.Left)
        {
            var drag = SystemInformation.DragSize;
            if (!_dragging && (Math.Abs(e.X - _pressedAt.X) > drag.Width || Math.Abs(e.Y - _pressedAt.Y) > drag.Height))
            {
                _dragging = true;
                Capture = true;
            }
            if (_dragging)
            {
                if (ClientRectangle.Contains(e.Location))
                {
                    Cursor = Cursors.Default;
                    var target = IndexAt(e.X);
                    if (target != _window.Tabs.IndexOf(pressed)) _window.MoveTabTo(pressed, target);
                }
                else
                {
                    Cursor = Cursors.SizeAll;  // dropping here moves the tab out
                }
                return;
            }
        }

        var (tab, part) = HitTest(e.Location);
        if (tab != _hoverTab || part != _hoverPart)
        {
            _hoverTab = tab;
            _hoverPart = part;
            Invalidate();
        }
        var tip = tab is null ? null
            : part == Part.Mute ? TabAudio.Tooltip(tab.Channel, tab.Muted)
            : part == Part.Close ? $"Close {tab.Channel}"
            : $"twitch.tv/{tab.Channel}";
        if (tip != _tipText)
        {
            _tipText = tip;
            _tip.SetToolTip(this, tip);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverTab = null;
        _hoverPart = Part.None;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var pressed = _pressedTab;
        var pressedPart = _pressedPart;
        var wasDragging = _dragging;
        _pressedTab = null;
        _dragging = false;
        Capture = false;
        Cursor = Cursors.Default;

        if (e.Button == MouseButtons.Middle)
        {
            if (HitTest(e.Location).tab is { } middle) _manager.CloseByUser(middle);
            return;
        }
        if (e.Button == MouseButtons.Right)
        {
            if (HitTest(e.Location).tab is { } right) ShowTabMenu(right, e.Location);
            return;
        }
        if (pressed is null) return;
        if (wasDragging)
        {
            if (!ClientRectangle.Contains(e.Location)) _manager.DropTab(pressed, PointToScreen(e.Location));
            return;
        }
        var (tab, part) = HitTest(e.Location);
        if (tab != pressed || part != pressedPart) return;
        if (part == Part.Mute) _manager.ToggleMute(tab.Channel);
        else if (part == Part.Close) _manager.CloseByUser(tab);
    }

    private void ShowTabMenu(StreamTab tab, Point at)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem(TabAudio.MenuTitle(tab.Muted), null, (_, _) => _manager.ToggleMute(tab.Channel))
        {
            ShortcutKeyDisplayString = "Ctrl+Shift+M",
        });
        menu.Items.Add(new ToolStripMenuItem("Move Tab to New Window", null, (_, _) => _manager.MoveToNewWindow(tab, null))
        {
            Enabled = _window.Tabs.Count > 1,
        });
        menu.Items.Add(new ToolStripMenuItem("Open in Browser", null, (_, _) => Shell.Open($"https://www.twitch.tv/{tab.Channel}")));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Close Tab", null, (_, _) => _manager.CloseByUser(tab)) { ShortcutKeyDisplayString = "Ctrl+W" });
        Theme.StyleMenu(menu);
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(this, at);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
