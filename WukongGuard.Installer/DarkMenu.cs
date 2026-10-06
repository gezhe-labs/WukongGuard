using System.Drawing.Drawing2D;

namespace WukongGuard.Installer;

// Dark context menus that match the app instead of the light system default.
internal sealed class DarkMenuColors : ProfessionalColorTable
{
    internal static readonly Color MenuBackground = Color.FromArgb(30, 35, 43);
    internal static readonly Color Border = Color.FromArgb(65, 74, 87);
    internal static readonly Color Hover = Color.FromArgb(41, 47, 57);

    public override Color MenuStripGradientBegin => MenuBackground;
    public override Color MenuStripGradientEnd => MenuBackground;
    public override Color ToolStripDropDownBackground => MenuBackground;
    public override Color MenuBorder => Border;
    public override Color MenuItemBorder => Border;
    public override Color MenuItemSelected => Hover;
    public override Color MenuItemSelectedGradientBegin => Hover;
    public override Color MenuItemSelectedGradientEnd => Hover;
    public override Color MenuItemPressedGradientBegin => Hover;
    public override Color MenuItemPressedGradientEnd => Hover;
    public override Color ImageMarginGradientBegin => MenuBackground;
    public override Color ImageMarginGradientMiddle => MenuBackground;
    public override Color ImageMarginGradientEnd => MenuBackground;
    public override Color SeparatorDark => Border;
    public override Color SeparatorLight => Border;
    public override Color ToolStripBorder => Border;
    public override Color StatusStripGradientBegin => MenuBackground;
    public override Color StatusStripGradientEnd => MenuBackground;
}

internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    internal DarkMenuRenderer() : base(new DarkMenuColors()) { }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = !e.Item.Enabled ? UiStyle.Dim
            : e.Item.Selected ? UiStyle.Text : UiStyle.Muted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) { base.OnRenderMenuItemBackground(e); return; }
        var bounds = new Rectangle(Point.Empty, e.Item.Size);
        bounds.Inflate(-2, -1);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = UiStyle.Path(bounds, 6);
        using var brush = new SolidBrush(DarkMenuColors.Hover);
        e.Graphics.FillPath(brush, path);
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(DarkMenuColors.MenuBackground);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var bounds = new Rectangle(Point.Empty, e.Item.Size);
        using var pen = new Pen(DarkMenuColors.Border);
        int y = bounds.Height / 2;
        e.Graphics.DrawLine(pen, 12, y, bounds.Width - 12, y);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Enabled == false ? UiStyle.Dim : UiStyle.Muted;
        base.OnRenderArrow(e);
    }
}

internal static class DarkMenu
{
    internal static ContextMenuStrip Create()
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            BackColor = DarkMenuColors.MenuBackground,
            ForeColor = UiStyle.Text,
            ShowImageMargin = false,
            Font = new Font("Microsoft YaHei UI", 9.5f)
        };
        return menu;
    }
}
