using System.Drawing;
using RegretPill.Shared;
using System.Drawing.Drawing2D;

namespace WukongGuard.Overlay;

internal sealed class DetailForm : Form
{
    private readonly string id;
    private readonly bool history;
    private readonly Label title = new(), inputHint = new();
    private readonly string[] levels;
    private readonly IntPtr returnWindow;
    private readonly bool restoreGameFocus;
    private readonly Label message = new();
    internal Label MessageLabel => message;
    private readonly Label levelLabel = new();
    private readonly Button more = new();
    private readonly Button dismiss = new();
    private readonly System.Windows.Forms.Timer gamepadTimer = new() { Interval = 60 };
    private readonly ushort[] previousButtons = new ushort[4];
    private int level;
    private bool foregroundOnClose;

    internal DetailForm(string id, string[] spoilerLevels, Rectangle screen,
        IntPtr gameWindow, bool restoreGameFocus, bool history)
    {
        levels = (string[])spoilerLevels.Clone();
        returnWindow = gameWindow;
        this.restoreGameFocus = restoreGameFocus;
        this.id = id;
        this.history = history;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        Width = 630;
        Height = 222;
        BackColor = Color.FromArgb(27, 24, 20);
        ForeColor = Color.FromArgb(245, 229, 199);
        Font = new Font("Microsoft YaHei UI", 10f);
        Opacity = 0.97;

        title.Font = new Font(Font.FontFamily, 10f, FontStyle.Bold);
        title.ForeColor = Color.FromArgb(225, 183, 104);
        title.SetBounds(20, 12, 585, 25);
        message.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
        message.SetBounds(20, 44, 588, 92);
        levelLabel.ForeColor = Color.FromArgb(173, 163, 145);
        levelLabel.SetBounds(20, 140, 575, 25);
        inputHint.ForeColor = Color.FromArgb(195, 174, 140);
        inputHint.Font = new Font(Font.FontFamily, 9f);
        inputHint.SetBounds(20, 178, 372, 26);
        ConfigureButton(more, new Rectangle(398, 174, 120, 33),
            Color.FromArgb(67, 51, 33), Color.FromArgb(185, 143, 77));
        ConfigureButton(dismiss, new Rectangle(528, 174, 80, 33),
            Color.FromArgb(49, 44, 37), Color.FromArgb(125, 111, 91));
        ApplyLanguage();
        more.Click += (_, _) => RevealNext();
        dismiss.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { title, message, levelLabel, inputHint, more, dismiss });
        ResumeLayout(true);
        Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Top + 80);
        Resize += (_, _) => SetRoundedRegion(this, 18);
        more.Resize += (_, _) => SetRoundedRegion(more, 10);
        dismiss.Resize += (_, _) => SetRoundedRegion(dismiss, 10);
        SetRoundedRegion(this, 18);
        SetRoundedRegion(more, 10);
        SetRoundedRegion(dismiss, 10);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                RevealNext();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.SuppressKeyPress = true;
            }
        };
        gamepadTimer.Tick += (_, _) => PollGamepad();
        Shown += (_, _) =>
        {
            for (uint index = 0; index < 4; index++)
                if (GamepadInput.TryGetButtons(index, out var buttons)) previousButtons[index] = buttons;
            Activate();
            bool activated = WindowFocus.SetForegroundWindow(Handle);
            OverlayLog.Write($"detail shown window={Handle} foreground={WindowFocus.GetForegroundWindow()} activated={activated}");
            gamepadTimer.Start();
        };
        FormClosing += (_, _) => foregroundOnClose = WindowFocus.IsForeground(Handle);
        FormClosed += (_, _) =>
        {
            gamepadTimer.Stop();
            gamepadTimer.Dispose();
            bool restored = restoreGameFocus && foregroundOnClose && WindowFocus.IsWindow(returnWindow)
                && WindowFocus.SetForegroundWindow(returnWindow);
            OverlayLog.Write($"detail closed foreground_on_close={foregroundOnClose} "
                + $"restored={restored} foreground={WindowFocus.GetForegroundWindow()}");
        };
    }

    private void PollGamepad()
    {
        bool foreground = WindowFocus.IsForeground(Handle);
        for (uint index = 0; index < 4; index++)
        {
            if (!GamepadInput.TryGetButtons(index, out var buttons))
            {
                previousButtons[index] = 0;
                continue;
            }
            var pressed = (ushort)(buttons & ~previousButtons[index]);
            previousButtons[index] = buttons;
            if (!foreground) continue;
            if ((pressed & GamepadInput.B) != 0) { Close(); return; }
            if ((pressed & GamepadInput.A) != 0) { RevealNext(); return; }
        }
    }

    private void RevealNext()
    {
        if (level >= 3) return;
        level++;
        ApplyLanguage();
    }

    internal void ApplyLanguage()
    {
        Text = T("后悔药 · 更多提示", "RegretPill · More hints");
        title.Text = AlertForm.Heading(id, history);
        message.Text = AlertText.Level(id, levels, level);
        levelLabel.Text = level == 0
            ? T("提示级别 0 · 点击“更多提示”逐步揭示", "Hint level 0 · Select More hints to reveal the next clue")
            : T($"提示级别 {level}", $"Hint level {level}");
        inputHint.Text = T("Enter / 手柄 A：更多提示     Esc / 手柄 B：返回游戏",
            "Enter / A · More hints     Esc / B · Back to game");
        more.Text = T("更多提示", "More hints");
        dismiss.Text = T("关闭", "Close");
        more.Enabled = level < 3;
    }

    private static void ConfigureButton(Button button, Rectangle bounds,
        Color background, Color border)
    {
        button.Bounds = bounds;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.BorderColor = border;
        button.BackColor = background;
        button.ForeColor = Color.FromArgb(245, 229, 199);
        button.UseVisualStyleBackColor = false;
        button.Paint += (_, e) => DrawRoundedButtonBorder(button, e, 10);
    }

    private static void SetRoundedRegion(Control control, int radius)
    {
        if (control.Width <= 0 || control.Height <= 0) return;
        int diameter = Math.Min(radius * 2, Math.Min(control.Width, control.Height));
        using var path = new GraphicsPath();
        var bounds = new Rectangle(0, 0, control.Width, control.Height);
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        var previous = control.Region;
        control.Region = new Region(path);
        previous?.Dispose();
    }

    private static void DrawRoundedButtonBorder(Button button, PaintEventArgs e, int radius)
    {
        if (button.Width <= 1 || button.Height <= 1) return;
        var bounds = new RectangleF(0.5f, 0.5f, button.Width - 1f, button.Height - 1f);
        float diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        using var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        using var pen = new Pen(button.FlatAppearance.BorderColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawPath(pen, path);
    }
}
