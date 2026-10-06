namespace WukongGuard.Installer;

internal sealed class ConfirmForm : Form
{
    private readonly Label heading;
    private readonly Label explanation;
    private readonly RoundedButton confirm, cancel;

    internal ConfirmForm(string headingText, string explanationText, string confirmText,
        bool confirmDanger = true)
    {
        heading = UiStyle.Label(headingText, 18, true);
        explanation = UiStyle.Label(explanationText, 10);
        confirm = UiStyle.Button(confirmText);
        confirm.Variant = confirmDanger ? ButtonVariant.Danger : ButtonVariant.Primary;
        cancel = UiStyle.Button("取消");
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Text = "后悔药";
        ClientSize = new Size((int)(520 * UiStyle.PreviewScale), (int)(260 * UiStyle.PreviewScale));
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = UiStyle.Canvas;
        ForeColor = UiStyle.Text;
        Font = new Font("Microsoft YaHei UI", 10f * UiStyle.PreviewScale);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        DoubleBuffered = true;
        explanation.AutoEllipsis = false;
        Controls.AddRange(new Control[] { heading, explanation, confirm, cancel });
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = confirm; CancelButton = cancel;
        confirm.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (heading == null || confirm == null) return;
        int P(int n) => UiStyle.Pixels(this, n);
        int width = ClientSize.Width - P(48);
        heading.SetBounds(P(24), P(24), width, P(38));
        explanation.SetBounds(P(24), P(78), width, P(100));
        confirm.SetBounds(ClientSize.Width - P(264), ClientSize.Height - P(62), P(150), P(40));
        cancel.SetBounds(ClientSize.Width - P(102), ClientSize.Height - P(62), P(78), P(40));
    }
}
