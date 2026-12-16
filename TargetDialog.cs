namespace FanRpmControl;

internal sealed class TargetDialog : Form
{
    readonly NumericUpDown _num;
    public int Value => (int)_num.Value;

    public TargetDialog(int current, int min, int max, int step)
    {
        Text = "목표 RPM";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = MinimizeBox = false;
        TopMost = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true };
        layout.Controls.Add(new Label { Text = $"목표 RPM ({min} ~ {max}, {step} 단위)", AutoSize = true });
        _num = new NumericUpDown
        {
            Minimum = min, Maximum = max, Increment = step,
            Value = Math.Clamp(current, min, max), Width = 160,
        };
        layout.Controls.Add(_num);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true };
        var ok = new Button { Text = "확인", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([ok, cancel]);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
