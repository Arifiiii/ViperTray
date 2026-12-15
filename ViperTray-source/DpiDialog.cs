namespace ViperTray;

internal static class DpiDialog
{
    public static int? Prompt(int current)
    {
        using var dialog = new Form
        {
            Text = "自定义 DPI",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen,
            AutoScaleMode = AutoScaleMode.Font,
            ClientSize = new Size(310, 135),
            MaximizeBox = false,
            MinimizeBox = false
        };

        var label = new Label { Text = "DPI（100–20,000，X / Y 同步）", AutoSize = true, Location = new Point(16, 16) };
        var input = new NumericUpDown
        {
            AccessibleName = "DPI",
            Minimum = Dpi.Minimum,
            Maximum = Dpi.Maximum,
            Value = current,
            Increment = 50,
            Location = new Point(16, 45),
            Width = 278,
            TabIndex = 0
        };
        var apply = new Button { Text = "应用", DialogResult = DialogResult.OK, Location = new Point(128, 92), Size = new Size(80, 28) };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Location = new Point(214, 92), Size = new Size(80, 28) };

        dialog.Controls.AddRange([label, input, apply, cancel]);
        dialog.AcceptButton = apply;
        dialog.CancelButton = cancel;
        dialog.Shown += (_, _) =>
        {
            input.Focus();
            input.Select(0, input.Text.Length);
        };
        return dialog.ShowDialog() == DialogResult.OK ? (int)input.Value : null;
    }
}
