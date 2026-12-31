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
