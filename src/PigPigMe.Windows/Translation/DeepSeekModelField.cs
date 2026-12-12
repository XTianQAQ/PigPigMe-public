using PigPigMe.Core;

namespace PigPigMe.Windows.Translation;

internal sealed class DeepSeekModelField : AppSurface
{
    private readonly TextBox input = new()
    {
        Anchor = AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.None, MaxLength = 128,
        Margin = Padding.Empty, AccessibleName = "模型",
        AccessibleDescription = "可选择 DeepSeek 官方模型或手动输入模型 ID"
    };
    private readonly ContextMenuStrip options = new();

    internal DeepSeekModelField()
    {
        Padding = new Padding(12, 4, 5, 4);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var arrow = new AppButton
        {
            Text = "⌄", AccessibleName = "选择模型", Quiet = true, AutoSize = false, Dock = DockStyle.Fill,
            MinimumSize = Size.Empty, Margin = Padding.Empty, TabIndex = 1
        };
        layout.Controls.Add(input, 0, 0);
        layout.Controls.Add(arrow, 1, 0);
        Controls.Add(layout);

        AddOption(TranslationOptions.DefaultModel, "文字和截图");
        AddOption("deepseek-v4-pro", "仅文字");
        AppTheme.Menu(options);
        arrow.Click += (_, _) => ToggleOptions();
        input.KeyDown += (_, eventArgs) =>
        {
            if (eventArgs.KeyCode is not (Keys.F4 or Keys.Down) && !(eventArgs.Alt && eventArgs.KeyCode == Keys.Up)) return;
            eventArgs.SuppressKeyPress = true;
            ToggleOptions();
        };
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Model { get => input.Text; set => input.Text = value; }

    private void AddOption(string id, string capability)
    {
        var item = new ToolStripMenuItem($"{id} · {capability}") { Tag = id };
        item.Click += (_, _) =>
        {
            Model = id;
            input.Focus();
        };
        options.Items.Add(item);
    }

    private void ToggleOptions()
    {
        if (options.Visible)
        {
            options.Close();
            return;
        }
        ToolStripMenuItem? current = null;
        foreach (ToolStripMenuItem item in options.Items)
        {
            item.Checked = string.Equals(Model, (string)item.Tag!, StringComparison.OrdinalIgnoreCase);
            if (item.Checked) current = item;
        }
        options.MinimumSize = new Size(Width, 0);
        options.Show(this, new Point(0, Height + 3));
        (current ?? options.Items[0]).Select();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) options.Dispose();
        base.Dispose(disposing);
    }
}
