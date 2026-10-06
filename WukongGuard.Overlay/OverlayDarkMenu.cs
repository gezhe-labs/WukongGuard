using System.Drawing.Drawing2D;

namespace WukongGuard.Overlay;

// Dark tray menu matching the launcher; ContextMenuStrip otherwise renders light.
internal sealed class OverlayDarkMenuColors : ProfessionalColorTable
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
    public override Color ToolStripBorder => MenuBorder;
}

internal sealed class OverlayDarkMenuRenderer : ToolStripProfessionalRenderer
{
    private static readonly Color Text = Color.FromArgb(241, 243, 247);
    private static readonly Color Muted = Color.FromArgb(174, 184, 199);
    private static readonly Color Dim = Color.FromArgb(138, 148, 163);

    internal OverlayDarkMenuRenderer() : base(new OverlayDarkMenuColors()) { }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = !e.Item.Enabled ? Dim : e.Item.Selected ? Text : Muted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) { base.OnRenderMenuItemBackground(e); return; }
        var bounds = new Rectangle(Point.Empty, e.Item.Size);
        bounds.Inflate(-2, -1);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(OverlayDarkMenuColors.Hover);
        e.Graphics.FillRectangle(brush, bounds);
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(OverlayDarkMenuColors.MenuBackground);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var bounds = new Rectangle(Point.Empty, e.Item.Size);
        using var pen = new Pen(OverlayDarkMenuColors.Border);
        int y = bounds.Height / 2;
        e.Graphics.DrawLine(pen, 12, y, bounds.Width - 12, y);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Enabled == false ? Dim : Muted;
        base.OnRenderArrow(e);
    }
}
