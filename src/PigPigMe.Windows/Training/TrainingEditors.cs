using System.Globalization;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.Training;

internal class TrainingEditor : PinnableForm
{
    protected readonly TableLayoutPanel Fields = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(0, 8, 0, 8) };
    protected readonly AppButton SaveButton = new() { Text = "保存", Primary = true };
    private readonly AppScrollPanel body = new() { Dock = DockStyle.Fill, Padding = new Padding(24, 0, 24, 0) };
    private readonly Panel footer = new() { Dock = DockStyle.Bottom, Height = 100, Padding = new Padding(24, 8, 24, 12) };
    private readonly Label error = new() { Dock = DockStyle.Top, Height = 38, Visible = false, Font = AppTheme.Small, ForeColor = AppTheme.Error, AccessibleName = "填写错误" };
    private int row;

    protected TrainingEditor(string title)
    {
        Text = title; AppTheme.Window(this); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(700, 680); MinimumSize = new Size(620, 580); StartPosition = FormStartPosition.CenterParent;
        var header = new Panel { Dock = DockStyle.Top, Height = 106, Padding = new Padding(24, 16, 24, 8) };
        header.Controls.Add(new Label { Text = "必填链接，其余信息可以稍后补充。", Dock = DockStyle.Bottom, Height = 28, Tag = "muted", Font = AppTheme.Small });
        header.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, Height = 44, Font = AppTheme.Heading });
        Fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120)); Fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.Content.Controls.Add(Fields);
        var content = new Panel { Dock = DockStyle.Fill };
        content.Controls.Add(body); content.Controls.Add(footer); content.Controls.Add(header);
        Controls.Add(content); content.BringToFront();
        AcceptButton = SaveButton;
    }
    protected void Field(string label, Control input, int height = 62)
    {
        Fields.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        Fields.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Tag = "muted", Margin = new Padding(0, 0, 12, 0) }, 0, row);
        input.AccessibleName = label;
        if (input is TextBox text)
        {
            var field = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(12, 12, 12, 8), Margin = new Padding(0, 8, 0, 8) };
            text.Dock = DockStyle.Fill; field.Controls.Add(text); Fields.Controls.Add(field, 1, row++);
        }
        else { input.Dock = DockStyle.Fill; input.Margin = new Padding(0, 8, 0, 8); Fields.Controls.Add(input, 1, row++); }
    }
    protected void OptionalFields(Action build)
    {
        var toggleRow = row++;
        Fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        var toggle = new AppButton { Text = "更多选项  +", Quiet = true, AutoSize = true, Dock = DockStyle.Left };
        Fields.Controls.Add(toggle, 1, toggleRow);
        var start = row; build(); var end = row;
        void Display(bool visible)
        {
            Fields.SuspendLayout();
            for (var i = start; i < end; i++)
            {
                Fields.RowStyles[i].Height = visible ? 62 : 0;
                foreach (Control c in Fields.Controls) if (Fields.GetRow(c) == i) c.Visible = visible;
            }
            Fields.ResumeLayout(true);
            toggle.Text = visible ? "收起选项  −" : "更多选项  +";
        }
        var expanded = false; Display(false);
        toggle.Click += (_, _) => { expanded = !expanded; Display(expanded); };
    }
    protected FlowLayoutPanel Finish(string hint)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var cancel = new AppButton { Text = "取消", Quiet = true, DialogResult = DialogResult.Cancel }; CancelButton = cancel;
        bar.Controls.Add(SaveButton); bar.Controls.Add(cancel);
        footer.Controls.Add(bar); footer.Controls.Add(new Label { Text = hint, Dock = DockStyle.Top, Height = 36, Font = AppTheme.Small, Tag = "muted" });
        footer.Controls.Add(error); error.BringToFront();
        AppTheme.Apply(this); error.ForeColor = AppTheme.Error;
        return bar;
    }
    protected void Error(Exception exception) { error.Text = exception.Message; error.AccessibleName = exception.Message; error.Visible = true; footer.Height = 140; }
    protected static TrainingDateField Date(DateTimeOffset? value) => new(value);
    protected static DateTimeOffset? Value(TrainingDateField date) => date.Value;
}

internal sealed class TrainingDateField : AppSurface
{
    private readonly CheckBox enabled = new() { Dock = DockStyle.Left, Width = 28, Text = "", AccessibleName = "设置日期时间" };
    private readonly TextBox input = new() { Dock = DockStyle.Fill, MaxLength = 16, PlaceholderText = "yyyy-MM-dd HH:mm" };
    public TrainingDateField(DateTimeOffset? time)
    {
        Padding = new Padding(12, 10, 12, 6);
        input.Text = (time ?? DateTimeOffset.UtcNow).ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm");
        enabled.Checked = time.HasValue; input.Enabled = time.HasValue;
        enabled.CheckedChanged += (_, _) => input.Enabled = enabled.Checked;
        Controls.Add(input); Controls.Add(enabled);
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public DateTimeOffset? Value
    {
        get
        {
            if (!enabled.Checked) return null;
            if (!DateTime.TryParseExact(input.Text.Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            { input.Focus(); throw new ArgumentException(AccessibleName + "请按 yyyy-MM-dd HH:mm 填写，例如 2026-10-31 20:00。"); }
            return new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Unspecified), TimeSpan.FromHours(8));
        }
    }
}

internal sealed class ContestEditor : TrainingEditor
{
    public TrainingContest? Result { get; private set; }
    public bool ImportRequested { get; private set; }
    public ContestEditor(TrainingContest? original) : base(original == null ? "添加比赛" : "编辑比赛计划")
    {
        var title = new TextBox { Text = original?.Title ?? "", PlaceholderText = "比赛名称，例如 ICPC 区域赛", MaxLength = 250 };
        var url = new TextBox { Text = original?.Url ?? "", PlaceholderText = "https://…", MaxLength = 2000 };
        var start = Date(original?.Start); var end = Date(original?.End); var vpAt = Date(original?.VpAt);
        var wantVp = new CheckBox { Text = "加入补题清单（待 VP）", Checked = original?.WantVp ?? true };
        var teammates = new TextBox { Text = original?.Teammates ?? "", PlaceholderText = "选填，多个队友用逗号分隔", MaxLength = 250 };
        var notes = new TextBox { Text = original?.Notes ?? "", MaxLength = 2000, PlaceholderText = "选填，记录训练安排" };
        Field("比赛名称 *", title); Field("比赛链接 *", url);
        Field("VP 计划", wantVp); Field("约定时间", vpAt); Field("队友", teammates);
        OptionalFields(() => { Field("原比赛开始", start); Field("原比赛结束", end); Field("备注", notes); });
        var actions = Finish("时间为北京时间。日期左侧不勾选则留空；可添加区域赛、邀请赛或其他训练。");
        if (original != null && (original.Start == null || original.Start <= DateTimeOffset.UtcNow))
        {
            var import = new AppButton { Text = "导入题目", Quiet = true }; actions.Controls.Add(import);
            import.Click += (_, _) => { ImportRequested = true; DialogResult = DialogResult.Retry; Close(); };
        }
        if (original is { Custom: false }) { title.ReadOnly = true; url.ReadOnly = true; start.Enabled = end.Enabled = false; }
        SaveButton.Click += (_, _) =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(title.Text)) { title.Focus(); throw new ArgumentException("请填写比赛名称。"); }
                var link = TrainingIdentity.SafeUrl(url.Text);
                if (Value(end) != null && Value(start) != null && Value(end) <= Value(start)) throw new ArgumentException("比赛结束时间必须晚于开始时间。");
                Result = new TrainingContest { Id = original?.Id ?? Guid.NewGuid().ToString("N"), Custom = original?.Custom ?? true,
                    Platform = TrainingIdentity.ContestPlatform(link, original?.Platform ?? JudgePlatform.Qoj), Title = title.Text.Trim(), Url = link, Start = Value(start), End = Value(end), Problems = original?.Problems ?? [], PinOrder = original?.PinOrder ?? 0,
                    WantVp = wantVp.Checked, VpDone = wantVp.Checked && original?.VpDone == true, VpAt = Value(vpAt), Teammates = teammates.Text.Trim(), Notes = notes.Text.Trim() };
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception exception) { Error(exception); }
        };
    }
}

internal sealed class ProblemEditor : TrainingEditor
{
    public UpsolveItem? Result { get; private set; }
    public ProblemEditor(UpsolveItem? original) : base(original == null ? "添加补题" : "编辑补题")
    {
        ClientSize = new Size(700, 560); MinimumSize = new Size(620, 520);
        var url = new TextBox { Text = original?.Url ?? "", PlaceholderText = "粘贴 CF / AtCoder / 牛客 / QOJ / 洛谷 题目链接", MaxLength = 2000 };
        var title = new TextBox { Text = original?.Title ?? "", PlaceholderText = "选填，留空时显示题号", MaxLength = 250 };
        var contest = new TextBox { Text = original?.Contest ?? "", PlaceholderText = "选填", MaxLength = 250 };
        var notes = new TextBox { Text = original?.Notes ?? "", PlaceholderText = "选填，例如：VP 时没有写完", MaxLength = 2000 };
        Field("题目链接 *", url); Field("题目名称", title); Field("来源比赛", contest); Field("备注", notes);
        Finish("自动识别平台和题号；同步到当前账号的 AC 后，自动标为已完成。");
        SaveButton.Click += (_, _) =>
        {
            try
            {
                var link = TrainingIdentity.SafeUrl(url.Text); var identity = TrainingIdentity.Problem(link);
                var same = original?.Platform == identity.Platform && original.ProblemKey == identity.Key;
                Result = new UpsolveItem { Id = original?.Id ?? Guid.NewGuid().ToString("N"), Platform = identity.Platform, ProblemKey = identity.Key,
                    Title = string.IsNullOrWhiteSpace(title.Text) ? identity.Key : title.Text.Trim(), Url = link, Contest = contest.Text.Trim(), Notes = notes.Text.Trim(),
                    State = same ? original!.State : PracticeState.Pending, AcceptedAt = same ? original!.AcceptedAt : null, AcceptedBy = same ? original!.AcceptedBy : "",
                    SourceContestId = same ? original!.SourceContestId : "", AutomaticFor = same ? original!.AutomaticFor : "", PinOrder = original?.PinOrder ?? 0 };
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception exception) { Error(exception); }
        };
    }
}
