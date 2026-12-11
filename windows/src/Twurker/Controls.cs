using System.Drawing.Drawing2D;

namespace Twurker;

/// <summary>Helpers shared by the custom-painted controls below.</summary>
internal static class Draw
{
    /// <summary>Fills the area outside the rounded shape with the parent's color, so the corners blend in.</summary>
    public static void ClearToParent(Control c, Graphics g)
    {
        var back = c.Parent?.BackColor ?? Theme.Current.Window;
        g.Clear(back == Color.Transparent ? Theme.Current.Card : back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
    }

    public static void Rounded(Graphics g, RectangleF r, float radius, Color fill, Color border, float borderWidth = 1)
    {
        using var path = Theme.RoundRect(r, radius);
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        if (border.A == 0) return;
        using var pen = new Pen(border, borderWidth);
        g.DrawPath(pen, path);
    }

    public static float Dpi(Control c) => c.DeviceDpi / 96f;

    /// <summary>Mixes two colors: amount 0 is a, 1 is b.</summary>
    public static Color Blend(Color a, Color b, float amount) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));

    /// <summary>A check mark drawn as lines (icon-font glyphs sit off-center), centered in r.</summary>
    public static void CheckMark(Graphics g, RectangleF r, Color color, float width)
    {
        var s = Math.Min(r.Width, r.Height) * 0.62f;
        var x = r.X + (r.Width - s) / 2;
        var y = r.Y + (r.Height - s) / 2;
        using var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, [new PointF(x + 0.08f * s, y + 0.54f * s), new PointF(x + 0.38f * s, y + 0.84f * s), new PointF(x + 0.94f * s, y + 0.20f * s)]);
    }

    /// <summary>Text with no extra side padding, so it lines up exactly with other controls.</summary>
    public const TextFormatFlags Exact = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
}

/// <summary>A rounded push button. Standard has a fill and border, Accent is filled with the
/// accent color, Ghost is transparent until you hover it (for icon buttons).</summary>
internal sealed class RoundButton : Control
{
    public enum Kind { Standard, Accent, Ghost }

    private bool _hover, _pressed;
    public Kind Style { get; set; } = Kind.Standard;
    /// <summary>Overrides the text color (Ghost icon buttons).</summary>
    public Color? TextColor { get; set; }

    public RoundButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
        Cursor = Cursors.Default;
        TabStop = true;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font);
        var k = Draw.Dpi(this);
        return new Size(Math.Max((int)(80 * k), text.Width + (int)(24 * k)), (int)(32 * k));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.ClearToParent(this, g);
        var p = Theme.Current;
        var k = Draw.Dpi(this);
        var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        Color fill, border, text;
        switch (Style)
        {
            case Kind.Accent:
                fill = !Enabled ? Draw.Blend(p.Accent, Parent?.BackColor ?? p.Card, 0.45f)
                    : _pressed ? ControlPaint.Dark(p.Accent, 0.05f) : _hover ? ControlPaint.Light(p.Accent, 0.15f) : p.Accent;
                border = Color.Transparent;
                text = p.AccentText;
                break;
            case Kind.Ghost:
                fill = _pressed ? p.ButtonPressed : _hover ? p.ButtonHover : Parent?.BackColor ?? p.Card;
                border = Color.Transparent;
                text = TextColor ?? p.Text;
                break;
            default:
                fill = _pressed ? p.ButtonPressed : _hover ? p.ButtonHover : p.Button;
                border = p.ButtonBorder;
                text = TextColor ?? p.Text;
                break;
        }
        if (!Enabled && Style != Kind.Accent) text = p.TextDim;
        Draw.Rounded(g, r, 4 * k, fill, border);
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(p.Accent, 1.5f * k);
            using var path = Theme.RoundRect(new RectangleF(1, 1, Width - 2, Height - 2), 4 * k);
            g.DrawPath(pen, path);
        }
        // Measured and placed by hand: icon-font glyphs aren't centered by the usual flags.
        var size = TextRenderer.MeasureText(g, Text, Font, Size, Draw.Exact | TextFormatFlags.SingleLine);
        var at = new Point((Width - size.Width) / 2, (Height - size.Height) / 2);
        TextRenderer.DrawText(g, Text, Font, at, text, Draw.Exact | TextFormatFlags.SingleLine);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.KeyCode is Keys.Space or Keys.Enter) OnClick(EventArgs.Empty);
    }
}

/// <summary>A text box with rounded corners. When it has focus, every edge lights up in the accent color.</summary>
internal sealed class InputBox : Control
{
    private bool _hover;
    public HintTextBox Box { get; } = new() { BorderStyle = BorderStyle.None };

    public InputBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw, true);
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Box.MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        Box.MouseLeave += (_, _) => { _hover = false; Invalidate(); };
        Cursor = Cursors.IBeam;
        ApplyTheme();
    }

    public void ApplyTheme()
    {
        Box.BackColor = Theme.Current.Input;
        Box.ForeColor = Theme.Current.Text;
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize) => new(Width, (int)(32 * Draw.Dpi(this)));

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var k = Draw.Dpi(this);
        var pad = (int)(10 * k);
        Box.Width = Width - pad * 2;
        Box.Location = new Point(pad, (Height - Box.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.ClearToParent(this, g);
        var p = Theme.Current;
        var k = Draw.Dpi(this);
        var focused = Box.Focused;
        var fill = focused ? p.Input : _hover ? p.InputHover : p.Input;
        Box.BackColor = fill;
        if (focused)
        {
            Draw.Rounded(g, new RectangleF(1, 1, Width - 2, Height - 2), 5 * k, fill, p.Accent, 2 * k);
        }
        else
        {
            Draw.Rounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 5 * k, fill, p.InputBorder);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Box.Focus(); base.OnMouseDown(e); }
}

/// <summary>A text box whose hint stays visible while it has focus, until you type (the standard
/// PlaceholderText disappears as soon as you click in).</summary>
internal sealed class HintTextBox : TextBox
{
    private const int WmPaint = 0x000F;
    private string _hint = "";

    public string Hint
    {
        get => _hint;
        set { _hint = value; Invalidate(); }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != WmPaint || TextLength > 0 || _hint.Length == 0) return;
        using var g = Graphics.FromHwnd(Handle);
        TextRenderer.DrawText(g, _hint, Font, ClientRectangle, Theme.Current.TextDim, BackColor,
            TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

/// <summary>A rounded dropdown: shows the choice and a chevron; clicking opens an Edge-style menu.</summary>
internal sealed class Dropdown : Control
{
    private readonly string[] _items;
    private int _selected;
    private bool _hover, _open;
    private long _closedAt;

    public event Action<int>? SelectionChanged;

    public Dropdown(string[] items, int selected)
    {
        _items = items;
        _selected = Math.Clamp(selected, 0, items.Length - 1);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.ComboBox;
    }

    public int SelectedIndex => _selected;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.ClearToParent(this, g);
        var p = Theme.Current;
        var k = Draw.Dpi(this);
        var fill = _open ? p.ButtonPressed : _hover ? p.ButtonHover : p.Button;
        Draw.Rounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 5 * k, fill, Focused && ShowFocusCues ? p.Accent : p.ButtonBorder);
        var textRect = new Rectangle((int)(10 * k), 0, Width - (int)(36 * k), Height);
        TextRenderer.DrawText(g, _items[_selected], Font, textRect, Enabled ? p.Text : p.TextDim,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        using var icons = Ui.IconFont(7.5f);
        TextRenderer.DrawText(g, Ui.GlyphChevronDown, icons, new Rectangle(Width - (int)(30 * k), 0, (int)(22 * k), Height), p.TextDim,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Focus();
        // A click while the menu is open closes it (the click closes the menu, then reaches us).
        if (Environment.TickCount64 - _closedAt < 300) return;
        ShowMenu();
    }

    private void ShowMenu()
    {
        var menu = new ContextMenuStrip();
        for (var i = 0; i < _items.Length; i++)
        {
            var index = i;
            menu.Items.Add(new ToolStripMenuItem(_items[i], null, (_, _) => Select(index)) { Checked = i == _selected, CheckOnClick = true });
        }
        Theme.StyleMenu(menu);
        menu.MinimumSize = new Size(Width, 0);
        menu.Closed += (_, _) =>
        {
            _open = false;
            _closedAt = Environment.TickCount64;
            Invalidate();
            BeginInvoke(menu.Dispose);
        };
        _open = true;
        Invalidate();
        menu.Show(this, new Point(0, Height + 2));
    }

    private void Select(int index)
    {
        if (index == _selected) return;
        _selected = index;
        Invalidate();
        SelectionChanged?.Invoke(index);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Up: Select(Math.Max(0, _selected - 1)); break;
            case Keys.Down: Select(Math.Min(_items.Length - 1, _selected + 1)); break;
            case Keys.Space or Keys.Enter: ShowMenu(); break;
        }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

/// <summary>A checkbox with a rounded box, filled with the accent color when checked.</summary>
internal sealed class RoundCheckBox : CheckBox
{
    private bool _hover;

    public RoundCheckBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        AutoSize = false;
    }

    private int BoxSize => (int)(20 * Draw.Dpi(this));
    private int Gap => (int)(10 * Draw.Dpi(this));

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font);
        return new Size(BoxSize + Gap + text.Width + 2, Math.Max(text.Height, BoxSize) + (int)(10 * Draw.Dpi(this)));
    }

    public void FitToText() => Size = GetPreferredSize(Size.Empty);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.ClearToParent(this, g);
        var p = Theme.Current;
        var k = Draw.Dpi(this);
        var box = new RectangleF(0.5f, (Height - BoxSize) / 2f + 0.5f, BoxSize - 1, BoxSize - 1);
        if (Checked)
        {
            // Unavailable settings keep their purple, faded, so checked always reads the same.
            var fill = !Enabled ? Draw.Blend(p.Accent, Parent?.BackColor ?? p.Card, 0.5f)
                : _hover ? ControlPaint.Light(p.Accent, 0.15f) : p.Accent;
            Draw.Rounded(g, box, 4 * k, fill, Color.Transparent);
            Draw.CheckMark(g, box, p.AccentText, 1.8f * k);
        }
        else
        {
            Draw.Rounded(g, box, 4 * k, _hover && Enabled ? p.InputHover : p.Input, Enabled ? p.TextDim : p.InputBorder);
        }
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(p.Accent, 1.5f * k);
            using var path = Theme.RoundRect(RectangleF.Inflate(box, 2 * k, 2 * k), 6 * k);
            g.DrawPath(pen, path);
        }
        var textRect = new Rectangle(BoxSize + Gap, 0, Width - BoxSize - Gap, Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? p.Text : p.TextDim,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | Draw.Exact);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
}

/// <summary>A streamer's status: a filled dot in ForeColor, the same size as the tray menu's.</summary>
internal sealed class StatusDot : Control
{
    public StatusDot()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var d = 10 * Draw.Dpi(this);
        using var brush = new SolidBrush(ForeColor);
        g.FillEllipse(brush, (Width - d) / 2f, (Height - d) / 2f, d, d);
    }
}

/// <summary>A label whose text starts exactly at its left edge (WinForms labels add a few pixels),
/// so headings, settings and checkboxes line up. Wraps at MaximumSize.Width when set.</summary>
internal sealed class TextLabel : Control
{
    public bool Ellipsis { get; set; }
    public bool AlignRight { get; set; }

    public TextLabel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        TabStop = false;
    }

    private TextFormatFlags Flags => Draw.Exact
        | (MaximumSize.Width > 0 && !Ellipsis ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter)
        | (Ellipsis ? TextFormatFlags.EndEllipsis : 0)
        | (AlignRight ? TextFormatFlags.Right : 0);

    public override Size GetPreferredSize(Size proposedSize)
    {
        var max = MaximumSize.Width > 0 ? MaximumSize.Width : int.MaxValue;
        var size = TextRenderer.MeasureText(Text, Font, new Size(max, int.MaxValue), Flags);
        return new Size(Math.Min(size.Width, max), size.Height);
    }

    /// <summary>Sizes the label to its text.</summary>
    public void Fit() => Size = GetPreferredSize(Size.Empty);

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e) =>
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, Flags);
}

/// <summary>A rounded card that holds one Settings section, like the cards in Windows Settings.</summary>
internal sealed class Card : TableLayoutPanel
{
    public Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Current.Card;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Current.Window);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var k = Draw.Dpi(this);
        Draw.Rounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 8 * k, Theme.Current.Card, Theme.Current.CardBorder);
    }
}

/// <summary>
/// A list that scrolls with its own themed scroll bar, like Edge's: a thin rounded thumb with
/// arrows at both ends. Put rows in <see cref="Content"/> at fixed positions from the top.
/// </summary>
internal sealed class ScrollList : Control
{
    private readonly ScrollBarStrip _bar;
    private int _offset;
    private int _contentHeight;

    /// <summary>Holds the rows; it moves up as the list scrolls.</summary>
    public Panel Content { get; } = new() { Margin = Padding.Empty };
    /// <summary>How far one wheel notch or arrow click moves.</summary>
    public int Step { get; set; } = 38;

    public ScrollList()
    {
        _bar = new ScrollBarStrip(this) { Visible = false };
        Controls.Add(Content);
        Controls.Add(_bar);
    }

    public int Offset => _offset;
    public int MaxOffset => Math.Max(0, _contentHeight - Height);
    public int ContentHeight => _contentHeight;
    public int BarWidth => (int)(14 * Draw.Dpi(this));

    /// <summary>Call after adding rows: the total height of the rows.</summary>
    public void SetContentHeight(int height)
    {
        _contentHeight = height;
        LayoutParts();
        ScrollTo(_offset);
    }

    public void ScrollTo(int offset)
    {
        _offset = Math.Clamp(offset, 0, MaxOffset);
        Content.Top = -_offset;
        _bar.Invalidate();
    }

    public void ScrollToEnd() => ScrollTo(MaxOffset);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutParts();
        ScrollTo(_offset);
    }

    private void LayoutParts()
    {
        var scrolls = _contentHeight > Height;
        _bar.Visible = scrolls;
        _bar.Bounds = new Rectangle(Width - BarWidth, 0, BarWidth, Height);
        Content.Bounds = new Rectangle(0, -_offset, Width - (scrolls ? BarWidth + (int)(4 * Draw.Dpi(this)) : 0), Math.Max(_contentHeight, Height));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var before = _offset;
        ScrollTo(_offset - Math.Sign(e.Delta) * Step);
        // Used up here unless this list is already at its end, in which case the wheel
        // goes on to the list (or window) around it.
        if (_offset != before && e is HandledMouseEventArgs h) h.Handled = true;
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        Content.BackColor = BackColor;
        _bar.BackColor = BackColor;
    }
}

/// <summary>The scroll bar drawn beside a <see cref="ScrollList"/>.</summary>
internal sealed class ScrollBarStrip : Control
{
    private readonly ScrollList _list;
    private bool _hover;
    private int? _dragFrom;
    private int _dragOffset;
    private readonly System.Windows.Forms.Timer _repeat = new() { Interval = 80 };
    private int _repeatStep;

    public ScrollBarStrip(ScrollList list)
    {
        _list = list;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw, true);
        _repeat.Tick += (_, _) => _list.ScrollTo(_list.Offset + _repeatStep);
    }

    private float K => Draw.Dpi(this);
    private int Arrow => (int)(14 * K);

    private RectangleF Thumb()
    {
        var track = Height - Arrow * 2;
        var visible = (float)_list.Height / Math.Max(1, _list.ContentHeight);
        var h = Math.Max(24 * K, track * visible);
        var y = Arrow + (track - h) * (_list.MaxOffset == 0 ? 0 : (float)_list.Offset / _list.MaxOffset);
        return new RectangleF(0, y, Width, h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = Theme.Current;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var thumbColor = p.Dark ? (_hover || _dragFrom is not null ? Color.FromArgb(0xC8, 0xC8, 0xC8) : Color.FromArgb(0x9A, 0x9A, 0x9A))
                                : (_hover || _dragFrom is not null ? Color.FromArgb(0x60, 0x60, 0x60) : Color.FromArgb(0x8A, 0x8A, 0x8A));

        // Thin thumb, wider while you're over the bar.
        var t = Thumb();
        var w = (_hover || _dragFrom is not null ? 6 : 4) * K;
        Draw.Rounded(g, new RectangleF((Width - w) / 2, t.Y + 2 * K, w, t.Height - 4 * K), w / 2, thumbColor, Color.Transparent);

        // Arrows: small filled triangles.
        using var brush = new SolidBrush(thumbColor);
        var cx = Width / 2f;
        var a = 3.5f * K;
        var top = Arrow / 2f;
        g.FillPolygon(brush, [new PointF(cx - a, top + a / 2), new PointF(cx + a, top + a / 2), new PointF(cx, top - a / 2)]);
        var bottom = Height - Arrow / 2f;
        g.FillPolygon(brush, [new PointF(cx - a, bottom - a / 2), new PointF(cx + a, bottom - a / 2), new PointF(cx, bottom + a / 2)]);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var t = Thumb();
        if (e.Y < Arrow) StartRepeat(-_list.Step);
        else if (e.Y > Height - Arrow) StartRepeat(_list.Step);
        else if (e.Y >= t.Top && e.Y <= t.Bottom)
        {
            _dragFrom = e.Y;
            _dragOffset = _list.Offset;
            Capture = true;
        }
        else StartRepeat(e.Y < t.Top ? -_list.Height : _list.Height);  // page up / down
        Invalidate();
    }

    private void StartRepeat(int step)
    {
        _repeatStep = step;
        _list.ScrollTo(_list.Offset + step);
        _repeat.Interval = 400;  // first repeat after a pause, like a system scroll bar
        _repeat.Start();
        _repeat.Tick -= Faster;
        _repeat.Tick += Faster;
    }

    private void Faster(object? sender, EventArgs e)
    {
        _repeat.Interval = 60;
        _repeat.Tick -= Faster;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragFrom is not int from) return;
        var t = Thumb();
        var track = Height - Arrow * 2 - t.Height;
        if (track <= 0) return;
        _list.ScrollTo(_dragOffset + (int)((e.Y - from) / track * _list.MaxOffset));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _repeat.Stop();
        _dragFrom = null;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _repeat.Dispose();
        base.Dispose(disposing);
    }
}
