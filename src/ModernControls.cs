using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NBA2K23ShotTrainer;

internal static class GdiHelpers
{
    public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float r = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f);
        if (r <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        float d = r * 2f;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Blend(Color baseColor, Color overlay, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        int r = (int)Math.Round(baseColor.R + (overlay.R - baseColor.R) * amount);
        int g = (int)Math.Round(baseColor.G + (overlay.G - baseColor.G) * amount);
        int b = (int)Math.Round(baseColor.B + (overlay.B - baseColor.B) * amount);
        return Color.FromArgb(255, Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void EnableDarkTitleBar(IntPtr handle)
    {
        try
        {
            int useDark = 1;
            // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (Win 10 2004+ & Win 11), 19 = older Win 10 builds
            if (DwmSetWindowAttribute(handle, 20, ref useDark, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, 19, ref useDark, sizeof(int));
        }
        catch
        {
            // Ignore on unsupported OS versions.
        }
    }
}

internal sealed class RoundedPanel : Panel
{
    private int _radius = 12;
    private Color _surfaceColor = Color.FromArgb(23, 28, 38);
    private Color _borderColor = Color.FromArgb(37, 45, 61);
    private float _borderThickness = 1f;
    private Color _topAccentColor = Color.Empty;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get => _radius; set { _radius = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SurfaceColor { get => _surfaceColor; set { _surfaceColor = value; BackColor = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get => _borderColor; set { _borderColor = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float BorderThickness { get => _borderThickness; set { _borderThickness = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TopAccentColor { get => _topAccentColor; set { _topAccentColor = value; Invalidate(); } }

    public RoundedPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = _surfaceColor;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color parentBg = Parent?.BackColor ?? Color.FromArgb(16, 19, 26);
        using var parentBrush = new SolidBrush(parentBg);
        e.Graphics.FillRectangle(parentBrush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 1 || rect.Height <= 1) return;

        using var path = GdiHelpers.CreateRoundedRect(rect, _radius);
        using (var fill = new SolidBrush(_surfaceColor))
            g.FillPath(fill, path);

        if (_topAccentColor != Color.Empty)
        {
            var prevClip = g.Clip;
            g.SetClip(path);
            using var accentBrush = new SolidBrush(_topAccentColor);
            g.FillRectangle(accentBrush, 0, 0, Width, 3.5f);
            g.Clip = prevClip;
        }

        if (_borderThickness > 0f && _borderColor.A > 0)
        {
            using var pen = new Pen(_borderColor, _borderThickness);
            g.DrawPath(pen, path);
        }
    }
}

internal sealed class ModernButton : Control
{
    private int _radius = 8;
    private Color _fillColor = Color.FromArgb(38, 46, 61);
    private Color _hoverColor = Color.Empty;
    private Color _borderColor = Color.Transparent;
    private bool _hovered;
    private bool _pressed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get => _radius; set { _radius = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get => _fillColor; set { _fillColor = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color HoverColor { get => _hoverColor; set { _hoverColor = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get => _borderColor; set { _borderColor = value; Invalidate(); } }

    public ModernButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        ForeColor = Color.FromArgb(243, 245, 248);
        Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        Size = new Size(110, 34);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color parentBg = Parent is RoundedPanel rp ? rp.SurfaceColor : (Parent?.BackColor ?? Color.FromArgb(16, 19, 26));
        using var b = new SolidBrush(parentBg);
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        Color bg = _fillColor;
        if (!Enabled)
            bg = GdiHelpers.Blend(_fillColor, Color.FromArgb(16, 19, 26), 0.55f);
        else if (_pressed)
            bg = GdiHelpers.Blend(_fillColor, Color.Black, 0.18f);
        else if (_hovered)
            bg = _hoverColor != Color.Empty ? _hoverColor : GdiHelpers.Blend(_fillColor, Color.White, 0.12f);

        var rect = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
        using var path = GdiHelpers.CreateRoundedRect(rect, _radius);
        using (var fill = new SolidBrush(bg))
            g.FillPath(fill, path);

        if (_borderColor.A > 0)
        {
            using var pen = new Pen(_hovered ? GdiHelpers.Blend(_borderColor, Color.White, 0.25f) : _borderColor, 1f);
            g.DrawPath(pen, path);
        }

        if (Focused && ShowFocusCues)
        {
            var focusRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var focusPath = GdiHelpers.CreateRoundedRect(focusRect, _radius + 1);
            using var focusPen = new Pen(Color.FromArgb(240, 106, 40), 1.5f);
            g.DrawPath(focusPen, focusPath);
        }

        Color textCol = Enabled ? ForeColor : Color.FromArgb(115, 125, 142);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, textCol,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (_pressed) { _pressed = false; Invalidate(); } base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }
        base.OnKeyDown(e);
    }
}

internal sealed class ModernToggle : Control
{
    private bool _checked;
    private bool _hovered;
    private Color _onColor = Color.FromArgb(240, 106, 40);
    private Color _offColor = Color.FromArgb(46, 55, 72);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color OnColor { get => _onColor; set { _onColor = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color OffColor { get => _offColor; set { _offColor = value; Invalidate(); } }

    public event EventHandler? CheckedChanged;

    public ModernToggle()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        Size = new Size(44, 24);
    }

    public void SetCheckedSilent(bool value)
    {
        if (_checked == value) return;
        _checked = value;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color parentBg = Parent is RoundedPanel rp ? rp.SurfaceColor : (Parent?.BackColor ?? Color.FromArgb(16, 19, 26));
        using var b = new SolidBrush(parentBg);
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var trackRect = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
        float radius = trackRect.Height / 2f;

        Color track = _checked ? _onColor : _offColor;
        if (_hovered) track = GdiHelpers.Blend(track, Color.White, 0.12f);

        using var path = GdiHelpers.CreateRoundedRect(trackRect, radius);
        using (var fill = new SolidBrush(track))
            g.FillPath(fill, path);

        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(Color.FromArgb(243, 245, 248), 1.4f);
            g.DrawPath(focusPen, path);
        }

        float thumbSize = trackRect.Height - 6f;
        float thumbX = _checked ? (trackRect.Right - thumbSize - 3f) : (trackRect.Left + 3f);
        float thumbY = trackRect.Top + 3f;
        using var thumbBrush = new SolidBrush(Color.FromArgb(248, 250, 252));
        g.FillEllipse(thumbBrush, thumbX, thumbY, thumbSize, thumbSize);
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e)
    {
        Focus();
        Checked = !Checked;
        base.OnClick(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            Checked = !Checked;
        }
        base.OnKeyDown(e);
    }
}

internal sealed class ModernSlider : Control
{
    private int _minimum;
    private int _maximum = 100;
    private int _value = 50;
    private bool _dragging;
    private bool _hovered;
    private Color _activeColor = Color.FromArgb(240, 106, 40);
    private Color _trackColor = Color.FromArgb(35, 43, 58);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum { get => _minimum; set { _minimum = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum { get => _maximum; set { _maximum = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color ActiveColor { get => _activeColor; set { _activeColor = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TrackColor { get => _trackColor; set { _trackColor = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, _minimum, _maximum);
            if (_value == clamped) return;
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ValueChanged;

    public ModernSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        Size = new Size(220, 28);
    }

    public void SetValueSilent(int value)
    {
        int clamped = Math.Clamp(value, _minimum, _maximum);
        if (_value == clamped) return;
        _value = clamped;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color parentBg = Parent is RoundedPanel rp ? rp.SurfaceColor : (Parent?.BackColor ?? Color.FromArgb(23, 28, 38));
        using var b = new SolidBrush(parentBg);
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        const float padX = 10f;
        const float trackH = 6f;
        float trackW = Math.Max(10f, Width - padX * 2f);
        float cy = Height / 2f;
        float frac = _maximum > _minimum ? (float)(_value - _minimum) / (_maximum - _minimum) : 0f;
        float thumbX = padX + frac * trackW;

        var bgRect = new RectangleF(padX, cy - trackH / 2f, trackW, trackH);
        using (var bgPath = GdiHelpers.CreateRoundedRect(bgRect, trackH / 2f))
        using (var bgBrush = new SolidBrush(_trackColor))
            g.FillPath(bgBrush, bgPath);

        if (frac > 0.001f)
        {
            var fgRect = new RectangleF(padX, cy - trackH / 2f, Math.Max(trackH, frac * trackW), trackH);
            using var fgPath = GdiHelpers.CreateRoundedRect(fgRect, trackH / 2f);
            using var fgBrush = new SolidBrush(_activeColor);
            g.FillPath(fgBrush, fgPath);
        }

        // Subtle hover/focus halo around thumb
        if (_hovered || _dragging || (Focused && ShowFocusCues))
        {
            float haloR = _dragging ? 12.5f : 11f;
            using var haloBrush = new SolidBrush(Color.FromArgb(52, _activeColor.R, _activeColor.G, _activeColor.B));
            g.FillEllipse(haloBrush, thumbX - haloR, cy - haloR, haloR * 2f, haloR * 2f);
        }

        float thumbR = _dragging ? 8f : 7.2f;
        using (var outerBrush = new SolidBrush(Color.FromArgb(248, 250, 252)))
            g.FillEllipse(outerBrush, thumbX - thumbR, cy - thumbR, thumbR * 2f, thumbR * 2f);

        using (var innerPen = new Pen(_activeColor, 2.2f))
            g.DrawEllipse(innerPen, thumbX - thumbR + 1f, cy - thumbR + 1f, (thumbR - 1f) * 2f, (thumbR - 1f) * 2f);
    }

    private void UpdateFromMouseX(int x)
    {
        const float padX = 10f;
        float trackW = Math.Max(1f, Width - padX * 2f);
        float frac = Math.Clamp((x - padX) / trackW, 0f, 1f);
        Value = _minimum + (int)Math.Round(frac * (_maximum - _minimum));
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            _dragging = true;
            UpdateFromMouseX(e.X);
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging) UpdateFromMouseX(e.X);
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragging) { _dragging = false; Invalidate(); }
        base.OnMouseUp(e);
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Value += e.Delta > 0 ? 1 : -1;
        base.OnMouseWheel(e);
    }
    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = e.Shift ? 5 : 1;
        if (e.KeyCode is Keys.Right or Keys.Up) { Value += step; e.Handled = true; }
        else if (e.KeyCode is Keys.Left or Keys.Down) { Value -= step; e.Handled = true; }
        else if (e.KeyCode == Keys.Home) { Value = _minimum; e.Handled = true; }
        else if (e.KeyCode == Keys.End) { Value = _maximum; e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

internal sealed class ModernProgressBar : Control
{
    private double _value;
    private Color _fillColor = Color.FromArgb(240, 106, 40);
    private Color _trackColor = Color.FromArgb(30, 37, 50);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Value { get => _value; set { _value = Math.Clamp(value, 0.0, 100.0); Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get => _fillColor; set { _fillColor = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TrackColor { get => _trackColor; set { _trackColor = value; Invalidate(); } }

    public ModernProgressBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(200, 6);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color parentBg = Parent is RoundedPanel rp ? rp.SurfaceColor : (Parent?.BackColor ?? Color.FromArgb(13, 16, 23));
        using var b = new SolidBrush(parentBg);
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new RectangleF(0, 0, Width - 0.5f, Height - 0.5f);
        float r = rect.Height / 2f;

        using (var bgPath = GdiHelpers.CreateRoundedRect(rect, r))
        using (var bgBrush = new SolidBrush(_trackColor))
            g.FillPath(bgBrush, bgPath);

        if (_value > 0.2)
        {
            float w = Math.Max(rect.Height, (float)(rect.Width * (_value / 100.0)));
            var fgRect = new RectangleF(0, 0, Math.Min(rect.Width, w), rect.Height);
            using var fgPath = GdiHelpers.CreateRoundedRect(fgRect, r);
            using var fgBrush = new SolidBrush(_fillColor);
            g.FillPath(fgBrush, fgPath);
        }
    }
}

internal sealed class SegmentedControl : Control
{
    private string[] _items = { "Option A", "Option B" };
    private int _selectedIndex;
    private int _hoverIndex = -1;
    private Color _trackColor = Color.FromArgb(13, 16, 23);
    private Color _activeFill = Color.FromArgb(37, 46, 63);
    private Color _activeText = Color.FromArgb(243, 245, 248);
    private Color _inactiveText = Color.FromArgb(148, 160, 180);
    private Color _borderColor = Color.FromArgb(37, 45, 61);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] Items { get => _items; set { _items = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TrackColor { get => _trackColor; set { _trackColor = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color ActiveFill { get => _activeFill; set { _activeFill = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color ActiveText { get => _activeText; set { _activeText = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color InactiveText { get => _inactiveText; set { _inactiveText = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get => _borderColor; set { _borderColor = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = Math.Clamp(value, 0, Math.Max(0, _items.Length - 1));
            if (_selectedIndex == clamped) return;
            _selectedIndex = clamped;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? SelectedIndexChanged;

    public SegmentedControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 8.6f, FontStyle.Bold);
        Size = new Size(210, 32);
    }

    public void SetIndexSilent(int idx)
    {
        int clamped = Math.Clamp(idx, 0, Math.Max(0, _items.Length - 1));
        if (_selectedIndex == clamped) return;
        _selectedIndex = clamped;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color parentBg = Parent is RoundedPanel rp ? rp.SurfaceColor : (Parent?.BackColor ?? Color.FromArgb(16, 19, 26));
        using var b = new SolidBrush(parentBg);
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_items.Length == 0) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var outerPath = GdiHelpers.CreateRoundedRect(outer, 9f))
        {
            using var bg = new SolidBrush(_trackColor);
            g.FillPath(bg, outerPath);
            using var pen = new Pen(_borderColor, 1f);
            g.DrawPath(pen, outerPath);
        }

        float pad = 3f;
        float segW = (Width - pad * 2f) / _items.Length;
        for (int i = 0; i < _items.Length; i++)
        {
            var segRect = new RectangleF(pad + i * segW, pad, segW, Height - pad * 2f);
            if (i == _selectedIndex)
            {
                using var activePath = GdiHelpers.CreateRoundedRect(segRect, 6.5f);
                using var activeBrush = new SolidBrush(_activeFill);
                g.FillPath(activeBrush, activePath);
            }
            else if (i == _hoverIndex)
            {
                using var hovPath = GdiHelpers.CreateRoundedRect(segRect, 6.5f);
                using var hovBrush = new SolidBrush(Color.FromArgb(26, 255, 255, 255));
                g.FillPath(hovBrush, hovPath);
            }

            Color fg = i == _selectedIndex ? _activeText : (_hoverIndex == i ? _activeText : _inactiveText);
            TextRenderer.DrawText(g, _items[i], Font, Rectangle.Round(segRect), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        if (Focused && ShowFocusCues)
        {
            using var focusPath = GdiHelpers.CreateRoundedRect(outer, 9f);
            using var focusPen = new Pen(Color.FromArgb(240, 106, 40), 1.4f);
            g.DrawPath(focusPen, focusPath);
        }
    }

    private int IndexAtX(int x)
    {
        if (_items.Length == 0) return -1;
        float segW = (float)Width / _items.Length;
        return Math.Clamp((int)(x / segW), 0, _items.Length - 1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int idx = IndexAtX(e.X);
        if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { _hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            int idx = IndexAtX(e.X);
            if (idx >= 0) SelectedIndex = idx;
        }
        base.OnMouseDown(e);
    }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left) { SelectedIndex = Math.Max(0, _selectedIndex - 1); e.Handled = true; }
        else if (e.KeyCode == Keys.Right) { SelectedIndex = Math.Min(_items.Length - 1, _selectedIndex + 1); e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

internal sealed class StatusDot : Control
{
    private Color _dotColor = Color.FromArgb(239, 68, 68);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color DotColor { get => _dotColor; set { _dotColor = value; Invalidate(); } }

    public StatusDot()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(12, 12);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color parentBg = Parent is RoundedPanel rp ? rp.SurfaceColor : (Parent?.BackColor ?? Color.FromArgb(23, 28, 38));
        using var b = new SolidBrush(parentBg);
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(_dotColor);
        e.Graphics.FillEllipse(b, 1.5f, 1.5f, Width - 3f, Height - 3f);
    }
}

internal sealed class SidebarNavItem : Control
{
    private bool _selected;
    private bool _hover;
    private string _iconKind = "target";
    private Color _accentColor = Color.FromArgb(240, 106, 40);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsSelected { get => _selected; set { if (_selected != value) { _selected = value; Invalidate(); } } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconKind { get => _iconKind; set { _iconKind = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color AccentColor { get => _accentColor; set { _accentColor = value; Invalidate(); } }

    public SidebarNavItem()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        Size = new Size(162, 42);
        Font = new Font("Segoe UI", 9.4f, FontStyle.Bold);
        ForeColor = Color.FromArgb(243, 245, 248);
        BackColor = Color.FromArgb(20, 24, 33);
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        Color parentBg = Parent?.BackColor ?? Color.FromArgb(20, 24, 33);
        using (var bg = new SolidBrush(parentBg))
            g.FillRectangle(bg, ClientRectangle);

        var pill = new RectangleF(4f, 2f, Width - 8f, Height - 4f);
        if (_selected || _hover)
        {
            Color fill = _selected ? Color.FromArgb(35, 43, 58) : Color.FromArgb(27, 33, 45);
            using var path = GdiHelpers.CreateRoundedRect(pill, 9f);
            using var b = new SolidBrush(fill);
            g.FillPath(b, path);

            if (_selected)
            {
                using var barPath = GdiHelpers.CreateRoundedRect(new RectangleF(4f, 9f, 3.5f, Height - 18f), 2f);
                using var ab = new SolidBrush(_accentColor);
                g.FillPath(ab, barPath);
            }
        }

        if (Focused && ShowFocusCues)
        {
            using var fPath = GdiHelpers.CreateRoundedRect(pill, 9f);
            using var fp = new Pen(Color.FromArgb(140, 240, 106, 40), 1.2f);
            g.DrawPath(fp, fPath);
        }

        Color iconCol = _selected ? _accentColor : (_hover ? Color.FromArgb(203, 213, 225) : Color.FromArgb(136, 148, 168));
        Color textCol = _selected ? Color.FromArgb(243, 245, 248) : (_hover ? Color.FromArgb(226, 232, 240) : Color.FromArgb(164, 176, 196));
        DrawIcon(g, iconCol, new RectangleF(18f, (Height - 16f) / 2f, 16f, 16f));

        var textRect = new Rectangle(42, 0, Width - 48, Height);
        TextRenderer.DrawText(g, Text, Font, textRect, textCol,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void DrawIcon(Graphics g, Color col, RectangleF r)
    {
        using var pen = new Pen(col, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        switch (_iconKind)
        {
            case "roster":
                g.DrawEllipse(pen, cx - 3.2f, r.Y + 1.5f, 6.4f, 6.4f);
                g.DrawArc(pen, r.X + 1.5f, r.Y + 9.2f, r.Width - 3f, 8.5f, 190, 160);
                break;
            case "teams":
                g.DrawRectangle(pen, r.X + 1.5f, r.Y + 2f, r.Width - 3f, r.Height - 4f);
                g.DrawLine(pen, r.X + 1.5f, r.Y + 6.5f, r.Right - 1.5f, r.Y + 6.5f);
                g.DrawLine(pen, r.X + 1.5f, r.Y + 11f, r.Right - 1.5f, r.Y + 11f);
                g.DrawLine(pen, r.X + 6.5f, r.Y + 6.5f, r.X + 6.5f, r.Bottom - 2f);
                break;
            case "trophy":
                g.DrawArc(pen, r.X + 3.2f, r.Y + 1.5f, r.Width - 6.4f, 9f, 0, 180);
                g.DrawLine(pen, r.X + 3.2f, r.Y + 2f, r.X + 3.2f, r.Y + 6f);
                g.DrawLine(pen, r.Right - 3.2f, r.Y + 2f, r.Right - 3.2f, r.Y + 6f);
                g.DrawLine(pen, r.X + 3.2f, r.Y + 2f, r.Right - 3.2f, r.Y + 2f);
                g.DrawLine(pen, cx, r.Y + 10.5f, cx, r.Bottom - 2.2f);
                g.DrawLine(pen, cx - 3.5f, r.Bottom - 1.8f, cx + 3.5f, r.Bottom - 1.8f);
                break;
            case "radar":
                g.DrawEllipse(pen, r.X + 1.5f, r.Y + 1.5f, 10.5f, 10.5f);
                g.DrawLine(pen, r.X + 10.5f, r.Y + 10.5f, r.Right - 1.5f, r.Bottom - 1.5f);
                break;
            default: // target crosshair
                g.DrawEllipse(pen, r.X + 1.5f, r.Y + 1.5f, r.Width - 3f, r.Height - 3f);
                g.DrawEllipse(pen, cx - 2.2f, cy - 2.2f, 4.4f, 4.4f);
                g.DrawLine(pen, cx, r.Y, cx, r.Y + 3f);
                g.DrawLine(pen, cx, r.Bottom - 3f, cx, r.Bottom);
                g.DrawLine(pen, r.X, cy, r.X + 3f, cy);
                g.DrawLine(pen, r.Right - 3f, cy, r.Right, cy);
                break;
        }
    }
}

/// <summary>
/// High-performance single-HWND categorized 3-column slider + numeric grid
/// (matching the 2K Tools categorized slider layout in dark theme).
/// </summary>
internal sealed class CategorizedSliderGrid : Control
{
    private sealed record SectionLayout(string Title, int[] Indices, int HeaderY, int RowsTopY, int RowCount);
    private sealed record CellRects(int FieldIndex, int VisualOrder, Rectangle BoxRect, Rectangle TrackRect, int TrackY);

    private static readonly Color BgCanvas     = Color.FromArgb(13, 16, 23);
    private static readonly Color BgBox        = Color.FromArgb(20, 25, 36);
    private static readonly Color BorderBox    = Color.FromArgb(46, 56, 74);
    private static readonly Color TrackBg      = Color.FromArgb(46, 56, 74);
    private static readonly Color AccentBlue   = Color.FromArgb(59, 130, 246);
    private static readonly Color AccentHover  = Color.FromArgb(96, 165, 250);
    private static readonly Color TextHeader   = Color.FromArgb(243, 245, 248);
    private static readonly Color TextLabel    = Color.FromArgb(164, 176, 196);
    private static readonly Color TextVal      = Color.FromArgb(243, 245, 248);
    private static readonly Color DividerCol   = Color.FromArgb(30, 37, 52);

    private const int PadX = 14;
    private const int PadTop = 6;
    private const int PadBottom = 18;
    private const int ColGap = 24;
    private const int HeaderHeight = 36;
    private const int SectionGap = 14;
    private const int CellHeight = 62;
    private const int BoxW = 44;
    private const int BoxH = 26;

    private readonly FieldDef[] _fields;
    private readonly string[] _categoryOrder;
    private readonly int _minValue;
    private readonly int _maxValue;
    private readonly int[] _values;
    private readonly List<SectionLayout> _sections = new();
    private readonly List<CellRects> _cells = new();
    private readonly VScrollBar _vScroll;
    private readonly TextBox _editBox;

    private readonly Font _fontSection = new("Segoe UI", 12.2f, FontStyle.Bold);
    private readonly Font _fontLabel   = new("Segoe UI", 8.8f, FontStyle.Regular);
    private readonly Font _fontValue   = new("Consolas", 9.2f, FontStyle.Bold);

    private int _contentHeight;
    private int _hoverField = -1;
    private bool _hoverOnBox;
    private int _dragField = -1;
    private int _editingField = -1;
    private bool _committingEdit;

    public CategorizedSliderGrid(FieldDef[] fields, string[] categoryOrder, int minValue, int maxValue)
    {
        _fields = fields;
        _categoryOrder = categoryOrder;
        _minValue = minValue;
        _maxValue = maxValue;
        _values = new int[fields.Length];
        Array.Fill(_values, minValue);

        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = BgCanvas;

        _vScroll = new VScrollBar
        {
            Dock = DockStyle.Right,
            SmallChange = 32,
            LargeChange = 160
        };
        _vScroll.Scroll += (_, _) => { CommitActiveEdit(); Invalidate(); };
        _vScroll.ValueChanged += (_, _) => Invalidate();
        Controls.Add(_vScroll);

        _editBox = new TextBox
        {
            Visible = false,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(24, 32, 48),
            ForeColor = TextVal,
            Font = _fontValue,
            TextAlign = HorizontalAlignment.Center,
            MaxLength = 3
        };
        _editBox.KeyDown += OnEditKeyDown;
        _editBox.LostFocus += (_, _) => CommitActiveEdit();
        Controls.Add(_editBox);

        RebuildLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fontSection.Dispose();
            _fontLabel.Dispose();
            _fontValue.Dispose();
        }
        base.Dispose(disposing);
    }

    public int GetValue(int fieldIndex) => _values[fieldIndex];

    public void SetValue(int fieldIndex, int value)
    {
        _values[fieldIndex] = Math.Clamp(value, _minValue, _maxValue);
        Invalidate();
    }

    public void SetValues(ReadOnlySpan<int> vals)
    {
        CommitActiveEdit();
        int n = Math.Min(vals.Length, _values.Length);
        for (int i = 0; i < n; i++)
            _values[i] = Math.Clamp(vals[i], _minValue, _maxValue);
        Invalidate();
    }

    public void SetAllValues(int value)
    {
        CommitActiveEdit();
        int clamped = Math.Clamp(value, _minValue, _maxValue);
        Array.Fill(_values, clamped);
        Invalidate();
    }

    public void CommitActiveEdit()
    {
        if (_committingEdit || _editingField < 0) return;
        _committingEdit = true;
        int idx = _editingField;
        _editingField = -1;
        if (int.TryParse(_editBox.Text.Trim(), out int parsed))
            _values[idx] = Math.Clamp(parsed, _minValue, _maxValue);
        _editBox.Visible = false;
        _committingEdit = false;
        Invalidate();
    }

    public void ScrollBy(int deltaPixels)
    {
        if (!_vScroll.Visible) return;
        int maxTop = Math.Max(0, _contentHeight - ClientSize.Height);
        int next = Math.Clamp(_vScroll.Value + deltaPixels, 0, maxTop);
        if (next != _vScroll.Value)
        {
            CommitActiveEdit();
            _vScroll.Value = next;
            Invalidate();
        }
    }

    protected override void OnResize(EventArgs e)
    {
        CommitActiveEdit();
        RebuildLayout();
        base.OnResize(e);
    }

    private void RebuildLayout()
    {
        _sections.Clear();
        _cells.Clear();

        int viewW = Math.Max(260, ClientSize.Width - _vScroll.Width - (PadX * 2));
        int cols = viewW >= 540 ? 3 : (viewW >= 360 ? 2 : 1);
        int colW = (viewW - (ColGap * (cols - 1))) / cols;

        var grouped = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _fields.Length; i++)
        {
            string g = _fields[i].Group;
            if (!grouped.TryGetValue(g, out var list))
            {
                list = new List<int>();
                grouped[g] = list;
            }
            list.Add(i);
        }

        var orderedGroups = new List<string>();
        foreach (var g in _categoryOrder)
            if (grouped.ContainsKey(g)) orderedGroups.Add(g);
        foreach (var g in grouped.Keys)
            if (!orderedGroups.Contains(g, StringComparer.OrdinalIgnoreCase)) orderedGroups.Add(g);

        int y = PadTop;
        int visualOrder = 0;
        for (int s = 0; s < orderedGroups.Count; s++)
        {
            string title = orderedGroups[s];
            int[] indices = grouped[title].ToArray();
            int rows = (indices.Length + cols - 1) / cols;
            int headerY = y;
            int rowsTopY = y + HeaderHeight;
            _sections.Add(new SectionLayout(title, indices, headerY, rowsTopY, rows));

            for (int k = 0; k < indices.Length; k++)
            {
                int r = k / cols;
                int c = k % cols;
                int cx = PadX + c * (colW + ColGap);
                int cy = rowsTopY + r * CellHeight;
                var boxRect = new Rectangle(cx, cy + 24, BoxW, BoxH);
                int tx1 = cx + BoxW + 12;
                int tx2 = cx + colW - 8;
                int ty = cy + 24 + (BoxH / 2);
                var trackRect = new Rectangle(tx1, ty - 11, Math.Max(36, tx2 - tx1), 22);
                _cells.Add(new CellRects(indices[k], visualOrder++, boxRect, trackRect, ty));
            }

            y = rowsTopY + rows * CellHeight + SectionGap;
        }

        _contentHeight = y + PadBottom;
        int viewH = Math.Max(1, ClientSize.Height);
        if (_contentHeight > viewH)
        {
            _vScroll.Visible = true;
            _vScroll.Minimum = 0;
            _vScroll.LargeChange = Math.Max(32, viewH);
            _vScroll.Maximum = _contentHeight;
            int maxTop = Math.Max(0, _contentHeight - viewH);
            if (_vScroll.Value > maxTop) _vScroll.Value = maxTop;
        }
        else
        {
            _vScroll.Visible = false;
            _vScroll.Value = 0;
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using (var bg = new SolidBrush(BgCanvas))
            g.FillRectangle(bg, ClientRectangle);

        int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
        int viewH = ClientSize.Height;
        int contentRight = ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0) - PadX;

        // Draw section headers
        using var divPen = new Pen(DividerCol, 1f);
        foreach (var sec in _sections)
        {
            int hy = sec.HeaderY - scrollY;
            if (hy + HeaderHeight < 0 || hy > viewH) continue;
            TextRenderer.DrawText(g, sec.Title, _fontSection,
                new Rectangle(PadX, hy + 2, contentRight - PadX, HeaderHeight - 4),
                TextHeader, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            g.DrawLine(divPen, PadX, hy + HeaderHeight - 2, contentRight, hy + HeaderHeight - 2);
        }

        // Draw visible cells
        using var boxBrush = new SolidBrush(BgBox);
        using var boxPenNorm = new Pen(BorderBox, 1f);
        using var boxPenHov = new Pen(AccentBlue, 1.3f);
        using var railBrush = new SolidBrush(TrackBg);
        using var fillBrush = new SolidBrush(AccentBlue);
        using var fillHovBrush = new SolidBrush(AccentHover);
        using var thumbInner = new SolidBrush(BgBox);

        float range = Math.Max(1, _maxValue - _minValue);

        foreach (var cell in _cells)
        {
            int topY = cell.BoxRect.Y - 24 - scrollY;
            if (topY + CellHeight < 0 || topY > viewH) continue;

            int fi = cell.FieldIndex;
            int val = _values[fi];
            bool isHov = fi == _hoverField || fi == _dragField;
            bool isEdit = fi == _editingField;

            // Label
            int cellW = cell.TrackRect.Right - cell.BoxRect.X + 8;
            TextRenderer.DrawText(g, _fields[fi].Name, _fontLabel,
                new Rectangle(cell.BoxRect.X, topY + 2, cellW, 20),
                TextLabel, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Numeric Box
            var bRect = new Rectangle(cell.BoxRect.X, cell.BoxRect.Y - scrollY, cell.BoxRect.Width, cell.BoxRect.Height);
            using (var bp = GdiHelpers.CreateRoundedRect(new RectangleF(bRect.X + 0.5f, bRect.Y + 0.5f, bRect.Width - 1f, bRect.Height - 1f), 5f))
            {
                g.FillPath(boxBrush, bp);
                g.DrawPath((isEdit || (isHov && _hoverOnBox)) ? boxPenHov : boxPenNorm, bp);
            }
            if (!isEdit)
            {
                TextRenderer.DrawText(g, val.ToString(), _fontValue, bRect, TextVal,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            // Slider rail
            float tx1 = cell.TrackRect.X;
            float tw = cell.TrackRect.Width;
            float ty = cell.TrackY - scrollY;
            float frac = Math.Clamp((val - _minValue) / range, 0f, 1f);
            float thumbX = tx1 + frac * tw;

            using (var railPath = GdiHelpers.CreateRoundedRect(new RectangleF(tx1, ty - 1.5f, tw, 3f), 1.5f))
                g.FillPath(railBrush, railPath);

            float fillW = Math.Max(0f, thumbX - tx1);
            if (fillW > 0.5f)
            {
                using var fp = GdiHelpers.CreateRoundedRect(new RectangleF(tx1, ty - 1.5f, fillW, 3f), 1.5f);
                g.FillPath(isHov && !_hoverOnBox ? fillHovBrush : fillBrush, fp);
            }

            // Circular thumb (matches user's clean ring thumb)
            float rad = (isHov && !_hoverOnBox) || fi == _dragField ? 6.5f : 5.5f;
            var thumbRect = new RectangleF(thumbX - rad, ty - rad, rad * 2f, rad * 2f);
            g.FillEllipse(thumbInner, thumbRect);
            using var ringPen = new Pen(isHov && !_hoverOnBox ? AccentHover : AccentBlue, 2f);
            g.DrawEllipse(ringPen, thumbRect);
        }
    }

    private (CellRects? cell, bool onBox) HitTest(Point pt)
    {
        int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
        var logical = new Point(pt.X, pt.Y + scrollY);
        foreach (var c in _cells)
        {
            if (c.BoxRect.Contains(logical)) return (c, true);
            if (c.TrackRect.Contains(logical)) return (c, false);
        }
        return (null, false);
    }

    private void UpdateValueFromTrackX(CellRects cell, int clientX)
    {
        float frac = Math.Clamp((clientX - cell.TrackRect.X) / (float)Math.Max(1, cell.TrackRect.Width), 0f, 1f);
        int next = _minValue + (int)Math.Round(frac * (_maxValue - _minValue));
        if (_values[cell.FieldIndex] != next)
        {
            _values[cell.FieldIndex] = next;
            Invalidate();
        }
    }

    private void BeginInlineEdit(CellRects cell)
    {
        CommitActiveEdit();
        int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
        int boxTop = cell.BoxRect.Y - scrollY;
        if (boxTop < 4)
            ScrollBy(boxTop - 24);
        else if (boxTop + cell.BoxRect.Height > ClientSize.Height - 4)
            ScrollBy((boxTop + cell.BoxRect.Height) - ClientSize.Height + 24);

        scrollY = _vScroll.Visible ? _vScroll.Value : 0;
        _editingField = cell.FieldIndex;
        _editBox.SetBounds(cell.BoxRect.X + 3, cell.BoxRect.Y - scrollY + 5, cell.BoxRect.Width - 6, cell.BoxRect.Height - 8);
        _editBox.Text = _values[cell.FieldIndex].ToString();
        _editBox.Visible = true;
        _editBox.Focus();
        _editBox.SelectAll();
        Invalidate();
    }

    private void OnEditKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            CommitActiveEdit();
            e.SuppressKeyPress = true;
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Escape)
        {
            _committingEdit = true;
            _editingField = -1;
            _editBox.Visible = false;
            _committingEdit = false;
            Invalidate();
            e.SuppressKeyPress = true;
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Tab)
        {
            int curField = _editingField;
            CommitActiveEdit();
            int curIdx = _cells.FindIndex(c => c.FieldIndex == curField);
            int nextIdx = e.Shift ? curIdx - 1 : curIdx + 1;
            if (nextIdx >= 0 && nextIdx < _cells.Count)
                BeginInlineEdit(_cells[nextIdx]);
            e.SuppressKeyPress = true;
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragField >= 0)
        {
            var c = _cells.Find(x => x.FieldIndex == _dragField);
            if (c != null) UpdateValueFromTrackX(c, e.X);
            return;
        }

        var (hit, onBox) = HitTest(e.Location);
        int hf = hit?.FieldIndex ?? -1;
        Cursor = hit != null ? (onBox ? Cursors.IBeam : Cursors.Hand) : Cursors.Default;
        if (hf != _hoverField || onBox != _hoverOnBox)
        {
            _hoverField = hf;
            _hoverOnBox = onBox;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_dragField < 0 && _hoverField >= 0)
        {
            _hoverField = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
        var (hit, onBox) = HitTest(e.Location);
        if (hit == null)
        {
            CommitActiveEdit();
            Focus();
            return;
        }

        if (onBox)
        {
            BeginInlineEdit(hit);
        }
        else
        {
            CommitActiveEdit();
            Focus();
            _dragField = hit.FieldIndex;
            Capture = true;
            UpdateValueFromTrackX(hit, e.X);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragField >= 0)
        {
            _dragField = -1;
            Capture = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        ScrollBy(-(e.Delta / 120) * 56);
        base.OnMouseWheel(e);
    }
}

/// <summary>
/// High-performance single-HWND categorized 3-column badge tier grid
/// (Finishing, Shooting, Playmaking, Defense & Rebounding).
/// Left-click cycles level up; right-click cycles level down.
/// </summary>
internal sealed class CategorizedBadgeGrid : Control
{
    private sealed record SectionLayout(string Title, int HeaderY, int RowsTopY, int RowCount);
    private sealed record BadgeCell(int BadgeIndex, Rectangle CardRect, Rectangle InfoRect, Rectangle PillRect);

    private static readonly Color BgCanvas    = Color.FromArgb(13, 16, 23);
    private static readonly Color BgCard      = Color.FromArgb(22, 27, 38);
    private static readonly Color BgCardHover = Color.FromArgb(29, 36, 50);
    private static readonly Color BorderCard  = Color.FromArgb(39, 48, 66);
    private static readonly Color DividerCol  = Color.FromArgb(30, 37, 52);
    private static readonly Color TextHeader  = Color.FromArgb(243, 245, 248);
    private static readonly Color TextName    = Color.FromArgb(224, 230, 240);
    private static readonly Color TextMuted   = Color.FromArgb(136, 148, 168);
    private static readonly Color InfoBorder  = Color.FromArgb(62, 76, 102);
    private static readonly Color InfoHoverBg = Color.FromArgb(52, 78, 122);
    private static readonly Color InfoHoverBd = Color.FromArgb(96, 165, 250);

    private const int PadX = 14;
    private const int PadTop = 6;
    private const int PadBottom = 18;
    private const int ColGap = 12;
    private const int RowGap = 8;
    private const int HeaderHeight = 36;
    private const int SectionGap = 14;
    private const int CardHeight = 40;
    private const int InfoSize = 18;
    private const int PillW = 68;
    private const int PillH = 24;

    private readonly FieldDef[] _badges;
    private readonly string[] _categoryOrder;
    private readonly int[] _levels;
    private readonly List<SectionLayout> _sections = new();
    private readonly List<BadgeCell> _cells = new();
    private readonly VScrollBar _vScroll;
    private readonly ToolTip _toolTip;

    private readonly Font _fontSection = new("Segoe UI", 12.2f, FontStyle.Bold);
    private readonly Font _fontName    = new("Segoe UI", 8.6f, FontStyle.Regular);
    private readonly Font _fontInfo    = new("Segoe UI", 7.8f, FontStyle.Bold);
    private readonly Font _fontPill    = new("Segoe UI", 7.9f, FontStyle.Bold);
    private readonly Font _fontTipBody = new("Segoe UI", 8.5f, FontStyle.Regular);

    private int _contentHeight;
    private int _hoverBadge = -1;
    private bool _hoverOnInfo;
    private int _activeTipBadge = -1;

    public CategorizedBadgeGrid(FieldDef[] badges, string[] categoryOrder)
    {
        _badges = badges;
        _categoryOrder = categoryOrder;
        _levels = new int[badges.Length];

        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = BgCanvas;

        _vScroll = new VScrollBar
        {
            Dock = DockStyle.Right,
            SmallChange = 32,
            LargeChange = 160
        };
        _vScroll.Scroll += (_, _) => { HideBadgeTip(); Invalidate(); };
        _vScroll.ValueChanged += (_, _) => Invalidate();
        Controls.Add(_vScroll);

        _toolTip = new ToolTip
        {
            OwnerDraw = true,
            InitialDelay = 120,
            ReshowDelay = 50,
            AutoPopDelay = 12000,
            ShowAlways = true
        };
        _toolTip.Popup += OnToolTipPopup;
        _toolTip.Draw += OnToolTipDraw;

        RebuildLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            _fontSection.Dispose();
            _fontName.Dispose();
            _fontInfo.Dispose();
            _fontPill.Dispose();
            _fontTipBody.Dispose();
        }
        base.Dispose(disposing);
    }

    private string GetBadgeDescription(int index) =>
        index >= 0 && index < RosterSchema.BadgeDescriptions.Length
            ? RosterSchema.BadgeDescriptions[index]
            : string.Empty;

    private void HideBadgeTip()
    {
        if (_activeTipBadge >= 0)
        {
            _activeTipBadge = -1;
            _toolTip.Hide(this);
        }
    }

    private void ShowBadgeTipFor(BadgeCell cell)
    {
        string desc = GetBadgeDescription(cell.BadgeIndex);
        if (string.IsNullOrEmpty(desc)) return;

        int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
        _activeTipBadge = cell.BadgeIndex;
        // Anchor just below the "?" icon so the tooltip doesn't flicker under the cursor
        var anchor = new Point(cell.InfoRect.Left - 8, cell.InfoRect.Bottom - scrollY + 6);
        _toolTip.Show(desc, this, anchor, 12000);
    }

    private void OnToolTipPopup(object? sender, PopupEventArgs e)
    {
        int maxW = 264;
        string title = _activeTipBadge >= 0 && _activeTipBadge < _badges.Length ? _badges[_activeTipBadge].Name : "Badge";
        string body = GetBadgeDescription(_activeTipBadge);

        var bodySize = TextRenderer.MeasureText(body, _fontTipBody, new Size(maxW - 20, 0),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        var titleSize = TextRenderer.MeasureText(title, _fontName, new Size(maxW - 20, 0),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        int w = Math.Clamp(Math.Max(bodySize.Width, titleSize.Width) + 22, 160, maxW);
        int h = titleSize.Height + bodySize.Height + 22;
        e.ToolTipSize = new Size(w, h);
    }

    private void OnToolTipDraw(object? sender, DrawToolTipEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using (var bg = new SolidBrush(Color.FromArgb(19, 24, 34)))
            g.FillRectangle(bg, e.Bounds);
        using (var border = new Pen(Color.FromArgb(72, 92, 124), 1f))
            g.DrawRectangle(border, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);

        string title = _activeTipBadge >= 0 && _activeTipBadge < _badges.Length ? _badges[_activeTipBadge].Name : "Badge";
        var titleRect = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + 8, e.Bounds.Width - 20, 18);
        TextRenderer.DrawText(g, title, _fontPill, titleRect, Color.FromArgb(96, 165, 250),
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        var bodyRect = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + 26, e.Bounds.Width - 20, e.Bounds.Height - 32);
        TextRenderer.DrawText(g, e.ToolTipText, _fontTipBody, bodyRect, Color.FromArgb(224, 230, 240),
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }

    public int GetLevel(int badgeIndex) => _levels[badgeIndex];

    public void SetLevels(ReadOnlySpan<int> levels)
    {
        int n = Math.Min(levels.Length, _levels.Length);
        for (int i = 0; i < n; i++)
            _levels[i] = Math.Clamp(levels[i], 0, 4);
        Invalidate();
    }

    public void SetAllLevels(int level)
    {
        Array.Fill(_levels, Math.Clamp(level, 0, 4));
        Invalidate();
    }

    public void ScrollBy(int deltaPixels)
    {
        if (!_vScroll.Visible) return;
        int maxTop = Math.Max(0, _contentHeight - ClientSize.Height);
        int next = Math.Clamp(_vScroll.Value + deltaPixels, 0, maxTop);
        if (next != _vScroll.Value)
        {
            HideBadgeTip();
            _vScroll.Value = next;
            Invalidate();
        }
    }

    protected override void OnResize(EventArgs e)
    {
        HideBadgeTip();
        RebuildLayout();
        base.OnResize(e);
    }

    private void RebuildLayout()
    {
        _sections.Clear();
        _cells.Clear();

        int viewW = Math.Max(260, ClientSize.Width - _vScroll.Width - (PadX * 2));
        int cols = viewW >= 600 ? 3 : (viewW >= 380 ? 2 : 1);
        int colW = (viewW - (ColGap * (cols - 1))) / cols;

        var grouped = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _badges.Length; i++)
        {
            string g = _badges[i].Group;
            if (!grouped.TryGetValue(g, out var list))
            {
                list = new List<int>();
                grouped[g] = list;
            }
            list.Add(i);
        }

        var orderedGroups = new List<string>();
        foreach (var g in _categoryOrder)
            if (grouped.ContainsKey(g)) orderedGroups.Add(g);
        foreach (var g in grouped.Keys)
            if (!orderedGroups.Contains(g, StringComparer.OrdinalIgnoreCase)) orderedGroups.Add(g);

        int y = PadTop;
        foreach (var title in orderedGroups)
        {
            int[] indices = grouped[title].ToArray();
            int rows = (indices.Length + cols - 1) / cols;
            int headerY = y;
            int rowsTopY = y + HeaderHeight + 4;
            _sections.Add(new SectionLayout(title, headerY, rowsTopY, rows));

            for (int k = 0; k < indices.Length; k++)
            {
                int r = k / cols;
                int c = k % cols;
                int cx = PadX + c * (colW + ColGap);
                int cy = rowsTopY + r * (CardHeight + RowGap);
                var cardRect = new Rectangle(cx, cy, colW, CardHeight);
                var pillRect = new Rectangle(cx + colW - PillW - 8, cy + (CardHeight - PillH) / 2, PillW, PillH);
                var infoRect = new Rectangle(pillRect.X - InfoSize - 6, cy + (CardHeight - InfoSize) / 2, InfoSize, InfoSize);
                _cells.Add(new BadgeCell(indices[k], cardRect, infoRect, pillRect));
            }

            y = rowsTopY + rows * (CardHeight + RowGap) + SectionGap;
        }

        _contentHeight = y + PadBottom;
        int viewH = Math.Max(1, ClientSize.Height);
        if (_contentHeight > viewH)
        {
            _vScroll.Visible = true;
            _vScroll.Minimum = 0;
            _vScroll.LargeChange = Math.Max(32, viewH);
            _vScroll.Maximum = _contentHeight;
            int maxTop = Math.Max(0, _contentHeight - viewH);
            if (_vScroll.Value > maxTop) _vScroll.Value = maxTop;
        }
        else
        {
            _vScroll.Visible = false;
            _vScroll.Value = 0;
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using (var bg = new SolidBrush(BgCanvas))
            g.FillRectangle(bg, ClientRectangle);

        int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
        int viewH = ClientSize.Height;
        int contentRight = ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0) - PadX;

        using var divPen = new Pen(DividerCol, 1f);
        foreach (var sec in _sections)
        {
            int hy = sec.HeaderY - scrollY;
            if (hy + HeaderHeight < 0 || hy > viewH) continue;
            TextRenderer.DrawText(g, sec.Title, _fontSection,
                new Rectangle(PadX, hy + 2, contentRight - PadX, HeaderHeight - 4),
                TextHeader, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            g.DrawLine(divPen, PadX, hy + HeaderHeight - 2, contentRight, hy + HeaderHeight - 2);
        }

        using var cardBrush = new SolidBrush(BgCard);
        using var cardHovBrush = new SolidBrush(BgCardHover);
        using var cardPen = new Pen(BorderCard, 1f);
        using var infoBg = new SolidBrush(BgCanvas);
        using var infoHovBg = new SolidBrush(InfoHoverBg);
        using var infoPen = new Pen(InfoBorder, 1f);
        using var infoHovPen = new Pen(InfoHoverBd, 1.2f);

        foreach (var cell in _cells)
        {
            int cy = cell.CardRect.Y - scrollY;
            if (cy + CardHeight < 0 || cy > viewH) continue;

            int bi = cell.BadgeIndex;
            int lv = _levels[bi];
            bool isHov = bi == _hoverBadge;
            bool isInfoHov = isHov && _hoverOnInfo;

            var cRect = new Rectangle(cell.CardRect.X, cy, cell.CardRect.Width, cell.CardRect.Height);
            var iRect = new Rectangle(cell.InfoRect.X, cell.InfoRect.Y - scrollY, cell.InfoRect.Width, cell.InfoRect.Height);
            var pRect = new Rectangle(cell.PillRect.X, cell.PillRect.Y - scrollY, cell.PillRect.Width, cell.PillRect.Height);

            using (var cp = GdiHelpers.CreateRoundedRect(new RectangleF(cRect.X + 0.5f, cRect.Y + 0.5f, cRect.Width - 1f, cRect.Height - 1f), 8f))
            {
                g.FillPath(isHov && !isInfoHov ? cardHovBrush : cardBrush, cp);
                g.DrawPath(cardPen, cp);
            }

            var nameRect = new Rectangle(cRect.X + 10, cRect.Y, Math.Max(40, iRect.X - cRect.X - 14), cRect.Height);
            TextRenderer.DrawText(g, _badges[bi].Name, _fontName, nameRect,
                lv > 0 ? TextName : Color.FromArgb(164, 176, 196),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // "?" info icon
            g.FillEllipse(isInfoHov ? infoHovBg : infoBg, iRect);
            g.DrawEllipse(isInfoHov ? infoHovPen : infoPen, iRect.X + 0.5f, iRect.Y + 0.5f, iRect.Width - 1f, iRect.Height - 1f);
            TextRenderer.DrawText(g, "?", _fontInfo, iRect, isInfoHov ? Color.White : TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            (Color pFill, Color pBorder, Color pText) = lv switch
            {
                4 => (Color.FromArgb(109, 40, 217), Color.FromArgb(139, 92, 246), Color.White),
                3 => (Color.FromArgb(146, 98, 10),  Color.FromArgb(245, 158, 11), Color.White),
                2 => (Color.FromArgb(71, 85, 105),  Color.FromArgb(148, 163, 184), Color.White),
                1 => (Color.FromArgb(124, 58, 22),  Color.FromArgb(180, 95, 48),  Color.White),
                _ => (BgCanvas,                     BorderCard,                   TextMuted)
            };

            using (var pp = GdiHelpers.CreateRoundedRect(new RectangleF(pRect.X + 0.5f, pRect.Y + 0.5f, pRect.Width - 1f, pRect.Height - 1f), 6f))
            using (var pb = new SolidBrush(pFill))
            using (var ppen = new Pen(pBorder, 1f))
            {
                g.FillPath(pb, pp);
                g.DrawPath(ppen, pp);
            }

            TextRenderer.DrawText(g, RosterSchema.BadgeLevelNames[lv], _fontPill, pRect, pText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    private (BadgeCell? cell, bool onInfo) HitTestCell(Point pt)
    {
        int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
        var logical = new Point(pt.X, pt.Y + scrollY);
        foreach (var c in _cells)
        {
            if (c.CardRect.Contains(logical))
                return (c, c.InfoRect.Contains(logical));
        }
        return (null, false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var (hit, onInfo) = HitTestCell(e.Location);
        int hb = hit?.BadgeIndex ?? -1;
        Cursor = hit != null ? (onInfo ? Cursors.Help : Cursors.Hand) : Cursors.Default;

        if (hb != _hoverBadge || onInfo != _hoverOnInfo)
        {
            _hoverBadge = hb;
            _hoverOnInfo = onInfo;
            Invalidate();

            if (onInfo && hit != null)
                ShowBadgeTipFor(hit);
            else
                HideBadgeTip();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        HideBadgeTip();
        if (_hoverBadge >= 0 || _hoverOnInfo)
        {
            _hoverBadge = -1;
            _hoverOnInfo = false;
            Cursor = Cursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var (hit, onInfo) = HitTestCell(e.Location);
        if (hit != null)
        {
            if (onInfo)
            {
                ShowBadgeTipFor(hit);
            }
            else if (e.Button == MouseButtons.Left)
            {
                _levels[hit.BadgeIndex] = (_levels[hit.BadgeIndex] + 1) % 5;
                Invalidate();
            }
            else if (e.Button == MouseButtons.Right)
            {
                _levels[hit.BadgeIndex] = (_levels[hit.BadgeIndex] + 4) % 5;
                Invalidate();
            }
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        ScrollBy(-(e.Delta / 120) * 56);
        base.OnMouseWheel(e);
    }
}
