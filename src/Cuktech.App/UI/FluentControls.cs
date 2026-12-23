using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Cuktech.App.UI;

public static class FluentGraphics
{
    public static Color ResolveOpaqueBackdrop(Control control)
    {
        Control? p = control.Parent;
        while (p is not null)
        {
            if (p is FluentCard card)
                return card.FillColor;
            if (p.BackColor.A == 255)
                return p.BackColor;
            p = p.Parent;
        }
        return Color.FromArgb(22, 25, 32);
    }

    public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
    {
        float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f);
        if (r <= 0.5f)
        {
            var simple = new GraphicsPath();
            simple.AddRectangle(rect);
            return simple;
        }

        float d = r * 2f;
        var path = new GraphicsPath();
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>
/// Elevated rounded card container with seamless anti-aliased rounded corners (no black corner artifacts).
/// </summary>
public class FluentCard : Panel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 10;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get; set; } = Color.FromArgb(31, 35, 45);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get; set; } = Color.FromArgb(52, 59, 74);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? AccentStripeColor { get; set; }

    public FluentCard()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // 1. Fill full rect with true opaque parent backdrop (e.g. Form WindowBg) so rounded corners never turn black
        Color outerBg = FluentGraphics.ResolveOpaqueBackdrop(this);
        using (var outerBrush = new SolidBrush(outerBg))
            g.FillRectangle(outerBrush, ClientRectangle);

        // 2. Fill rounded card interior here so transparent child labels/layouts inherit FillColor seamlessly
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = FluentGraphics.CreateRoundedRect(rect, CornerRadius);
        using (var fill = new SolidBrush(FillColor))
            g.FillPath(fill, path);

        if (AccentStripeColor.HasValue)
        {
            var oldClip = g.Clip;
            g.SetClip(path);
            using var stripeBrush = new SolidBrush(AccentStripeColor.Value);
            g.FillRectangle(stripeBrush, 0, 0, 3.5f, Height);
            g.Clip = oldClip;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = FluentGraphics.CreateRoundedRect(rect, CornerRadius);
        using (var pen = new Pen(BorderColor, 1f))
            g.DrawPath(pen, path);

        base.OnPaint(e);
    }
}

/// <summary>
/// Modern Windows 11 pill toggle switch with smooth EaseOutCubic thumb glide and track color blend.
/// </summary>
public sealed class FluentToggleSwitch : Control
{
    private const float AnimDurationSec = 0.14f;

    private bool _checked;
    private bool _hovered;
    private float _thumbPos; // 0 = OFF, 1 = ON
    private float _animStartPos;
    private float _animElapsed = AnimDurationSec;
    private long _lastTicks;
    private readonly System.Windows.Forms.Timer _animTimer;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            if (IsHandleCreated && Visible)
            {
                _animStartPos = _thumbPos;
                _animElapsed = 0f;
                _lastTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                _animTimer.Start();
            }
            else
            {
                _thumbPos = value ? 1f : 0f;
                _animElapsed = AnimDurationSec;
            }
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color OnColor { get; set; } = Color.FromArgb(16, 185, 129);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color OffColor { get; set; } = Color.FromArgb(62, 70, 88);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color ThumbColor { get; set; } = Color.White;

    public event EventHandler? ToggledByUser;

    public FluentToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(38, 20);
        Cursor = Cursors.Hand;
        _animTimer = new System.Windows.Forms.Timer { Interval = 10 };
        _animTimer.Tick += (_, _) => StepToggleAnimation();
    }

    public void SetCheckedImmediate(bool value)
    {
        _checked = value;
        _thumbPos = value ? 1f : 0f;
        _animElapsed = AnimDurationSec;
        _animTimer.Stop();
        Invalidate();
    }

    private void StepToggleAnimation()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        float dt = Math.Clamp((float)(now - _lastTicks) / System.Diagnostics.Stopwatch.Frequency, 0.001f, 0.05f);
        _lastTicks = now;

        _animElapsed = Math.Min(AnimDurationSec, _animElapsed + dt);
        float t = _animElapsed / AnimDurationSec;
        float inv = 1f - t;
        float eased = 1f - inv * inv * inv;
        float target = _checked ? 1f : 0f;
        _thumbPos = _animStartPos + (target - _animStartPos) * eased;

        if (_animElapsed >= AnimDurationSec)
        {
            _thumbPos = target;
            _animTimer.Stop();
        }
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnClick(EventArgs e)
    {
        if (!Enabled) return;
        Checked = !Checked;
        ToggledByUser?.Invoke(this, EventArgs.Empty);
        base.OnClick(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var b = new SolidBrush(FluentGraphics.ResolveOpaqueBackdrop(this));
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    private static Color LerpColor(Color a, Color b, float t) => Color.FromArgb(
        (int)Math.Round(a.A + (b.A - a.A) * t),
        (int)Math.Round(a.R + (b.R - a.R) * t),
        (int)Math.Round(a.G + (b.G - a.G) * t),
        (int)Math.Round(a.B + (b.B - a.B) * t));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var trackRect = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
        float radius = trackRect.Height / 2f;

        Color trackColor = LerpColor(OffColor, OnColor, _thumbPos);
        if (!Enabled)
            trackColor = Color.FromArgb(110, trackColor);
        else if (_hovered)
            trackColor = ControlPaint.Light(trackColor, 0.12f);

        using (var path = FluentGraphics.CreateRoundedRect(trackRect, radius))
        using (var brush = new SolidBrush(trackColor))
            g.FillPath(brush, path);

        float pad = Math.Max(2.5f, trackRect.Height * 0.16f);
        float thumbDia = trackRect.Height - pad * 2f;
        float minX = trackRect.Left + pad;
        float maxX = trackRect.Right - pad - thumbDia;
        float thumbX = minX + (maxX - minX) * _thumbPos;
        float thumbY = trackRect.Top + pad;

        Color thumb = Enabled ? ThumbColor : Color.FromArgb(180, ThumbColor);
        using (var tb = new SolidBrush(thumb))
            g.FillEllipse(tb, thumbX, thumbY, thumbDia, thumbDia);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTimer.Dispose();
        base.Dispose(disposing);
    }
}

public enum FluentGlyph
{
    None = 0,
    ThemeAuto,
    ThemeDark,
    ThemeLight,
    Refresh,
    Pin,
    Settings,
    Bolt,
    Timer
}

/// <summary>
/// Sleek rounded pill button with hover and selected highlight states, crisp GDI+ vector glyphs,
/// and seamless opaque corner blending.
/// </summary>
public sealed class FluentPillButton : Control
{
    private bool _hovered;
    private bool _pressed;
    private bool _selected;
    private FluentGlyph _glyph;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public FluentGlyph Glyph
    {
        get => _glyph;
        set
        {
            if (_glyph == value) return;
            _glyph = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 7;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color NormalBg { get; set; } = Color.FromArgb(31, 35, 45);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color HoverBg { get; set; } = Color.FromArgb(44, 50, 64);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SelectedBg { get; set; } = Color.FromArgb(37, 99, 235);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get; set; } = Color.FromArgb(52, 59, 74);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SelectedBorderColor { get; set; } = Color.Transparent;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color NormalForeColor { get; set; } = Color.FromArgb(241, 245, 249);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SelectedForeColor { get; set; } = Color.White;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? NotificationDotColor
    {
        get => _notificationDotColor;
        set
        {
            if (_notificationDotColor == value) return;
            _notificationDotColor = value;
            Invalidate();
        }
    }
    private Color? _notificationDotColor;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Invalidate();
        }
    }

    public FluentPillButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Size = new Size(80, 28);
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var b = new SolidBrush(FluentGraphics.ResolveOpaqueBackdrop(this));
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Color bg = _selected ? SelectedBg : (_hovered ? HoverBg : NormalBg);
        if (_pressed && Enabled)
            bg = ControlPaint.Dark(bg, 0.08f);
        if (!Enabled)
            bg = Color.FromArgb(140, NormalBg);

        Color border = _selected
            ? (SelectedBorderColor == Color.Transparent ? SelectedBg : SelectedBorderColor)
            : BorderColor;

        using (var path = FluentGraphics.CreateRoundedRect(rect, CornerRadius))
        {
            using (var br = new SolidBrush(bg))
                g.FillPath(br, path);
            if (border.A > 0)
            {
                using var pen = new Pen(Enabled ? border : Color.FromArgb(90, border), 1f);
                g.DrawPath(pen, path);
            }
        }

        Color fg = _selected ? SelectedForeColor : NormalForeColor;
        if (!Enabled) fg = Color.FromArgb(120, fg);

        if (_glyph != FluentGlyph.None && string.IsNullOrEmpty(Text))
        {
            DrawVectorGlyph(g, _glyph, rect, fg);
        }
        else
        {
            using var textBrush = new SolidBrush(fg);
            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            };
            g.DrawString(Text, Font, textBrush, rect, sf);
        }

        if (_notificationDotColor.HasValue)
        {
            float dotSz = 6.5f;
            float dx = Width - dotSz - 2.5f;
            float dy = 2.5f;
            using var ringBr = new SolidBrush(bg);
            g.FillEllipse(ringBr, dx - 1.2f, dy - 1.2f, dotSz + 2.4f, dotSz + 2.4f);
            using var dotBr = new SolidBrush(_notificationDotColor.Value);
            g.FillEllipse(dotBr, dx, dy, dotSz, dotSz);
        }
    }

    private static void DrawVectorGlyph(Graphics g, FluentGlyph glyph, RectangleF bounds, Color color)
    {
        float cx = bounds.Left + bounds.Width / 2f;
        float cy = bounds.Top + bounds.Height / 2f;
        float minDim = Math.Min(bounds.Width, bounds.Height);
        float factor = glyph is FluentGlyph.Bolt or FluentGlyph.Timer ? 0.34f : 0.28f;
        float s = minDim * factor;
        float stroke = Math.Clamp(minDim * 0.055f, 1.35f, 1.65f);

        using var pen = new Pen(color, stroke)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var brush = new SolidBrush(color);

        switch (glyph)
        {
            case FluentGlyph.ThemeAuto:
            {
                float r = s * 0.88f;
                var circle = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(pen, circle);
                using var half = new GraphicsPath();
                half.AddPie(circle.X, circle.Y, circle.Width, circle.Height, 90, 180);
                g.FillPath(brush, half);
                break;
            }
            case FluentGlyph.ThemeDark:
            {
                // Exact anti-aliased crescent moon using two intersecting circles (zero Region stair-stepping)
                float R = s * 0.92f;
                float r = s * 0.72f;
                float dx = s * 0.42f;
                float dy = -s * 0.38f;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                // Angle from outer center to cutout center
                float baseAng = MathF.Atan2(dy, dx);
                float alpha = MathF.Acos(Math.Clamp((d * d + R * R - r * r) / (2f * d * R), -1f, 1f));
                float beta = MathF.Acos(Math.Clamp((d * d + r * r - R * R) / (2f * d * r), -1f, 1f));

                float outerStartDeg = (baseAng + alpha) * (180f / MathF.PI);
                float outerSweepDeg = 360f - 2f * alpha * (180f / MathF.PI);
                float innerStartDeg = (baseAng + MathF.PI + beta) * (180f / MathF.PI);
                float innerSweepDeg = -2f * beta * (180f / MathF.PI);

                using var path = new GraphicsPath();
                path.AddArc(cx - R, cy - R, R * 2f, R * 2f, outerStartDeg, outerSweepDeg);
                path.AddArc(cx + dx - r, cy + dy - r, r * 2f, r * 2f, innerStartDeg, innerSweepDeg);
                path.CloseFigure();
                g.DrawPath(pen, path);
                break;
            }
            case FluentGlyph.ThemeLight:
            {
                float r = s * 0.42f;
                g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                float r1 = s * 0.70f, r2 = s * 0.98f;
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4.0;
                    float cos = (float)Math.Cos(ang), sin = (float)Math.Sin(ang);
                    g.DrawLine(pen, cx + cos * r1, cy + sin * r1, cx + cos * r2, cy + sin * r2);
                }
                break;
            }
            case FluentGlyph.Refresh:
            {
                // Clean Windows 11 clockwise circular arrow ending at -45° (1:30 o'clock) with symmetric 90° arrowhead
                float r = s * 0.84f;
                g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, 25f, 290f); // Ends at 315° (-45°)
                const float endRad = -45f * MathF.PI / 180f;
                float ax = cx + MathF.Cos(endRad) * r;
                float ay = cy + MathF.Sin(endRad) * r;
                float wing = s * 0.46f;
                g.DrawLines(pen, [
                    new PointF(ax - wing, ay),
                    new PointF(ax, ay),
                    new PointF(ax, ay - wing)
                ]);
                break;
            }
            case FluentGlyph.Pin:
            {
                var st = g.Save();
                g.TranslateTransform(cx, cy);
                g.RotateTransform(42f);
                using var body = new GraphicsPath();
                body.AddLine(-s * 0.36f, -s * 0.72f, s * 0.36f, -s * 0.72f);
                body.AddLine(s * 0.28f, -s * 0.66f, s * 0.46f, s * 0.08f);
                body.AddLine(s * 0.56f, s * 0.08f, -s * 0.56f, s * 0.08f);
                body.AddLine(-s * 0.46f, s * 0.08f, -s * 0.28f, -s * 0.66f);
                body.CloseFigure();
                g.DrawPath(pen, body);
                g.DrawLine(pen, 0f, s * 0.12f, 0f, s * 0.86f);
                g.Restore(st);
                break;
            }
            case FluentGlyph.Settings:
            {
                // Crisp 8-tooth modern gear silhouette (closed path) + centered axle hole
                const int teeth = 8;
                float rValley = s * 0.66f;
                float rTip = s * 0.95f;
                float rHole = s * 0.32f;

                var pts = new PointF[teeth * 4];
                float step = (2f * MathF.PI) / teeth;
                for (int i = 0; i < teeth; i++)
                {
                    float a0 = i * step;
                    float a1 = a0 + step * 0.18f;
                    float a2 = a0 + step * 0.42f;
                    float a3 = a0 + step * 0.60f;
                    pts[i * 4 + 0] = new PointF(cx + MathF.Cos(a0) * rValley, cy + MathF.Sin(a0) * rValley);
                    pts[i * 4 + 1] = new PointF(cx + MathF.Cos(a1) * rTip, cy + MathF.Sin(a1) * rTip);
                    pts[i * 4 + 2] = new PointF(cx + MathF.Cos(a2) * rTip, cy + MathF.Sin(a2) * rTip);
                    pts[i * 4 + 3] = new PointF(cx + MathF.Cos(a3) * rValley, cy + MathF.Sin(a3) * rValley);
                }

                g.DrawPolygon(pen, pts);
                g.DrawEllipse(pen, cx - rHole, cy - rHole, rHole * 2f, rHole * 2f);
                break;
            }
            case FluentGlyph.Bolt:
            {
                float h = s * 1.06f;
                float w = s * 0.68f;
                PointF[] pts =
                [
                    new(cx + w * 0.14f, cy - h),
                    new(cx - w * 0.82f, cy + h * 0.08f),
                    new(cx - w * 0.04f, cy + h * 0.08f),
                    new(cx - w * 0.22f, cy + h),
                    new(cx + w * 0.82f, cy - h * 0.10f),
                    new(cx + w * 0.04f, cy - h * 0.10f)
                ];
                g.FillPolygon(brush, pts);
                break;
            }
            case FluentGlyph.Timer:
            {
                float r = s * 0.80f;
                float oy = cy + s * 0.12f;
                g.DrawEllipse(pen, cx - r, oy - r, r * 2f, r * 2f);
                g.DrawLine(pen, cx - s * 0.28f, oy - r - s * 0.28f, cx + s * 0.28f, oy - r - s * 0.28f);
                g.DrawLine(pen, cx, oy, cx, oy - r * 0.54f);
                g.DrawLine(pen, cx, oy, cx + r * 0.42f, oy + r * 0.20f);
                break;
            }
        }
    }
}

/// <summary>
/// Compact rounded status pill badge (e.g., "PD 15W", "PPS 33W", "待機", "已斷電").
/// </summary>
public sealed class FluentBadge : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color PillBgColor { get; set; } = Color.FromArgb(36, 56, 189, 248);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color PillTextColor { get; set; } = Color.FromArgb(56, 189, 248);

    public FluentBadge()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = new Font("Segoe UI Semibold", 7.6f, FontStyle.Bold);
        Size = new Size(54, 20);
    }

    public void SetBadge(string text, Color textColor, Color bgColor)
    {
        if (string.Equals(Text, text, StringComparison.Ordinal) &&
            PillTextColor == textColor &&
            PillBgColor == bgColor)
        {
            return;
        }
        Text = text;
        PillTextColor = textColor;
        PillBgColor = bgColor;
        ResizeToFit();
        Invalidate();
    }

    private void ResizeToFit()
    {
        var measured = TextRenderer.MeasureText(Text, Font, new Size(200, 30), TextFormatFlags.NoPadding);
        int w = Math.Max(34, measured.Width + 14);
        int h = Math.Max(19, measured.Height + 6);
        if (Width != w || Height != h)
            Size = new Size(w, h);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var b = new SolidBrush(FluentGraphics.ResolveOpaqueBackdrop(this));
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = FluentGraphics.CreateRoundedRect(rect, rect.Height / 2f))
        using (var br = new SolidBrush(PillBgColor))
            g.FillPath(br, path);

        using var tb = new SolidBrush(PillTextColor);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(Text, Font, tb, rect, sf);
    }
}

/// <summary>
/// Clean Windows 11 Fluent rounded progress bar for OTA downloads.
/// </summary>
public sealed class FluentProgressBar : Control
{
    private int _value;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, 0, 100);
            if (_value == clamped) return;
            _value = clamped;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TrackColor { get; set; } = Color.FromArgb(42, 48, 62);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get; set; } = Color.FromArgb(2, 132, 199);

    public FluentProgressBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 8;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var b = new SolidBrush(FluentGraphics.ResolveOpaqueBackdrop(this));
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var trackRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = trackRect.Height / 2f;
        using var trackPath = FluentGraphics.CreateRoundedRect(trackRect, radius);
        using (var tb = new SolidBrush(TrackColor))
            g.FillPath(tb, trackPath);

        if (_value > 0)
        {
            float fillW = Math.Max(trackRect.Height, trackRect.Width * (_value / 100f));
            var fillRect = new RectangleF(trackRect.Left, trackRect.Top, Math.Min(trackRect.Width, fillW), trackRect.Height);
            using var fillPath = FluentGraphics.CreateRoundedRect(fillRect, radius);
            using var fb = new SolidBrush(FillColor);
            g.FillPath(fb, fillPath);
        }
    }
}
