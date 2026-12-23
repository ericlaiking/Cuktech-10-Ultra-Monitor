using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Cuktech.App.UI;

/// <summary>
/// Sleek Windows 11 Fluent ToolStripRenderer so every ContextMenuStrip (Tray, Protocol, Timer, Screen Timeout)
/// matches our Dark/Light theme seamlessly with rounded hover pills and crisp vector checkmarks.
/// </summary>
public sealed class FluentMenuRenderer : ToolStripProfessionalRenderer
{
    private UiTheme _theme;

    public FluentMenuRenderer(UiTheme theme)
    {
        _theme = theme;
        RoundedEdges = false;
    }

    public static void Apply(ToolStrip menu, UiTheme theme)
    {
        menu.BackColor = theme.SurfaceBg;
        menu.ForeColor = theme.TextPrimary;
        menu.Font = new Font("Segoe UI", 9f);
        menu.Renderer = new FluentMenuRenderer(theme);
        if (menu is ToolStripDropDown dropDown)
        {
            dropDown.DropShadowEnabled = true;
            if (dropDown.IsHandleCreated)
                TaskbarHelper.ApplyWin11RoundedCorners(dropDown.Handle, darkMode: !theme.IsLight, borderColor: theme.Border);
            dropDown.HandleCreated -= OnDropDownHandleCreated;
            dropDown.HandleCreated += OnDropDownHandleCreated;
        }

        foreach (ToolStripItem item in menu.Items)
        {
            item.ForeColor = item.Enabled ? theme.TextPrimary : theme.TextMuted;
            if (item is ToolStripMenuItem mi && mi.HasDropDownItems)
            {
                Apply(mi.DropDown, theme);
            }
        }
    }

    private static void OnDropDownHandleCreated(object? sender, EventArgs e)
    {
        if (sender is ToolStripDropDown dd && dd.Renderer is FluentMenuRenderer r)
        {
            TaskbarHelper.ApplyWin11RoundedCorners(dd.Handle, darkMode: !r._theme.IsLight, borderColor: r._theme.Border);
        }
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var bg = new SolidBrush(_theme.SurfaceBg);
        e.Graphics.FillRectangle(bg, e.AffectedBounds);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
        using var bg = new SolidBrush(_theme.SurfaceBg);
        e.Graphics.FillRectangle(bg, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(_theme.Border, 1f);
        var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        e.Graphics.DrawRectangle(pen, r);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (!e.Item.Enabled) return;

        if (e.Item.Selected)
        {
            var rect = new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            using var path = FluentGraphics.CreateRoundedRect(rect, 5f);
            using var br = new SolidBrush(_theme.SurfaceHoverBg);
            g.FillPath(br, path);
        }
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        e.TextColor = e.Item.Enabled ? _theme.TextPrimary : _theme.TextMuted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int y = e.Item.Height / 2;
        using var pen = new Pen(_theme.BorderSubtle, 1f);
        e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = e.ImageRectangle;
        var box = new RectangleF(r.Left + 1, r.Top + 1, r.Width - 2, r.Height - 2);
        using (var path = FluentGraphics.CreateRoundedRect(box, 4f))
        using (var br = new SolidBrush(Color.FromArgb(_theme.IsLight ? 28 : 42, _theme.Accent)))
            g.FillPath(br, path);

        float cx = box.Left + box.Width * 0.5f;
        float cy = box.Top + box.Height * 0.5f;
        using var pen = new Pen(_theme.Accent, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, [
            new PointF(cx - 3.6f, cy + 0.2f),
            new PointF(cx - 1.0f, cy + 2.8f),
            new PointF(cx + 3.8f, cy - 2.6f)
        ]);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Enabled == true ? _theme.TextSecondary : _theme.TextMuted;
        base.OnRenderArrow(e);
    }
}
