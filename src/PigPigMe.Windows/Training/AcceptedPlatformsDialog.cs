using System.Drawing.Drawing2D;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.Training;

internal sealed class AcceptedPlatformsDialog : PinnableForm
{
    private static readonly (JudgePlatform Platform, int Rgb)[] Palette =
    [
        (JudgePlatform.Nowcoder, 0x6563EF), (JudgePlatform.Codeforces, 0x22C55E),
        (JudgePlatform.Luogu, 0xF59E0B), (JudgePlatform.AtCoder, 0xEC4899), (JudgePlatform.Qoj, 0x06B6D4)
    ];

    public AcceptedPlatformsDialog(IReadOnlyDictionary<JudgePlatform, int> counts)
    {
        var slices = Palette.Select(entry => new Slice(TrainingIdentity.Name(entry.Platform), AppTheme.Rgb(entry.Rgb),
                counts.GetValueOrDefault(entry.Platform)))
            .Where(slice => slice.Count > 0).OrderByDescending(slice => slice.Count).ToArray();
        var total = slices.Sum(slice => slice.Count);
        Text = "AC 题目来源";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(568, 340);
        MinimumSize = new Size(520, 396);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 4, 16, 8), ColumnCount = 2, RowCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        var card = new AppSurface { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(16, 8, 16, 12) };
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var heading = new Label { Text = $"共 {total:N0} 题", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Margin = Padding.Empty };
        body.Controls.Add(heading, 0, 0);
        body.SetColumnSpan(heading, 2);

        if (total == 0)
        {
            var empty = new Label { Text = "暂无已同步的 AC 题目", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
            body.Controls.Add(empty, 0, 1);
            body.SetColumnSpan(empty, 2);
        }
        else
        {
            body.Controls.Add(new Donut(slices, total) { Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 1);
            var legend = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 3,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(12, 0, 4, 0), AccessibleName = "各平台过题数"
            };
            legend.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 20));
            legend.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            legend.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foreach (var slice in slices)
            {
                var row = legend.RowCount++;
                legend.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var dot = new Panel { Size = new Size(16, 16), Anchor = AnchorStyles.None, Margin = Padding.Empty };
                dot.Paint += (_, e) =>
                {
                    var diameter = 10f * dot.DeviceDpi / 96;
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using var brush = new SolidBrush(slice.Color);
                    e.Graphics.FillEllipse(brush, (dot.Width - diameter) / 2, (dot.Height - diameter) / 2, diameter, diameter);
                };
                legend.Controls.Add(dot, 0, row);
                legend.Controls.Add(new Label { Text = slice.Name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 8, 3) }, 1, row);
                legend.Controls.Add(new Label { Text = $"{slice.Count:N0}", AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 3, 0, 3) }, 2, row);
            }
            body.Controls.Add(legend, 1, 1);
        }

        card.Controls.Add(body);
        layout.Controls.Add(card, 0, 0);
        layout.SetColumnSpan(card, 2);
        layout.Controls.Add(new Label { Text = "按当前绑定账号的已同步题目去重", Tag = "muted", Font = AppTheme.Small,
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 1);
        var close = new AppButton { Text = "关闭", DialogResult = DialogResult.OK, Anchor = AnchorStyles.Right, Margin = new Padding(8, 0, 0, 0) };
        layout.Controls.Add(close, 1, 1);
        Controls.Add(layout);
        layout.BringToFront();
        AppTheme.Apply(this);
        AcceptButton = CancelButton = close;
    }

    private sealed record Slice(string Name, Color Color, int Count);

    private sealed class Donut : Control
    {
        private readonly Slice[] slices;
        private readonly int total;

        public Donut(Slice[] slices, int total)
        {
            this.slices = slices;
            this.total = total;
            AccessibleName = "各平台过题占比环形图";
            AccessibleRole = AccessibleRole.Graphic;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var diameter = Math.Min(176f * DeviceDpi / 96, Math.Min(Width, Height) - 8);
            if (diameter <= 0) return;
            var ring = new RectangleF((Width - diameter) / 2, (Height - diameter) / 2, diameter, diameter);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var angle = -90f;
            foreach (var slice in slices)
            {
                var sweep = 360f * slice.Count / total;
                using var brush = new SolidBrush(slice.Color);
                if (slices.Length == 1) e.Graphics.FillEllipse(brush, ring);
                else
                {
                    var gap = Math.Min(2f, sweep * .2f);
                    e.Graphics.FillPie(brush, ring.X, ring.Y, ring.Width, ring.Height, angle + gap / 2, sweep - gap);
                }
                angle += sweep;
            }
            ring.Inflate(-diameter * .215f, -diameter * .215f);
            using var center = new SolidBrush(BackColor);
            e.Graphics.FillEllipse(center, ring);
        }
    }
}
