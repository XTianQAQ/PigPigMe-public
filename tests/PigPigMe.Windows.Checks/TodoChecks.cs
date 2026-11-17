using System.Reflection;
using PigPigMe.Core;
using PigPigMe.Windows.Todo;
using PigPigMe.Windows.UI;

internal static partial class Program
{
    private static void TodoUiChecks(string folder)
    {
        var store = new TodoStore(folder);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var time = TimeOnly.FromDateTime(DateTime.Now);
        store.Save([
            new TodoItem { Id = "first", Title = "实现待办清单与本地备份", Progress = "正在验证重启保存", Date = today.AddDays(3), Time = time, Priority = 0 },
            new TodoItem { Id = "long", Title = "长期学习计划", IsLongTerm = true, Priority = 2 },
            new TodoItem { Id = "daily", Title = "每日复习", Recurrence = "daily", Date = today.AddDays(1), Priority = 1 },
            new TodoItem { Id = "later", Title = "下周的普通任务", Date = today.AddDays(6), Time = time, Priority = 3 }
        ]);
        using var form = new TodoForm(store, Point.Empty);
        _ = form.Handle; form.PerformLayout();
        var grid = Field<DataGridView>(form, "grid");
        Require(grid.Rows.Count == 4 && grid.Columns.Count == 4 && grid.Columns.Cast<DataGridViewColumn>().All(c => c.HeaderText != "状态") &&
            Field<Label>(form, "summary").Text == "共 4 项待办", "Todo list displays all tasks with no status column or completion counters");
        DataGridViewCell Deadline(string id) => grid.Rows.Cast<DataGridViewRow>().Single(r => ((TodoItem)r.Tag!).Id == id).Cells[2];
        Require(Deadline("first").Style.ForeColor == AppTheme.Warning && Deadline("daily").Style.ForeColor == AppTheme.Error &&
            Deadline("later").Style.ForeColor == AppTheme.Accent && Deadline("long").Style.ForeColor == AppTheme.Text,
            "Only deadline cells receive red, yellow, green or neutral based on remaining time");
        var beforeRefresh = File.ReadAllBytes(store.Pathname);
        Call(form, "RefreshDeadlineColors");
        Require(beforeRefresh.SequenceEqual(File.ReadAllBytes(store.Pathname)), "Refreshing deadline colors never writes local task data");
        Call(form, "Delete");
        Require(store.Load().Count == 3, "Deleting a task saves the reduced list");
        var undo = Field<AppButton>(form, "undoButton");
        Require(undo.Enabled, "Deleting exposes an undo action");
        typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(undo, [EventArgs.Empty]);
        Require(store.Load().Count == 4, "Undo restores the deleted task to local storage");
        form.Size = form.MinimumSize; form.PerformLayout();
        Require(grid.Width > 650 && grid.Height > 150, "Todo list retains a usable viewport at minimum window size");
        foreach (var button in Descendants(form).OfType<AppButton>())
            Require(button.Parent!.ClientRectangle.Contains(button.Bounds), "Todo toolbar fits at minimum width: " + button.Text + " " + button.Bounds + " in " + button.Parent.ClientRectangle);
        using var editor = new TodoEditor(store.Load().Single(t => t.Id == "first"), false);
        _ = editor.Handle; editor.PerformLayout();
        Require(Field<TextBox>(editor, "title").Text.Length > 0 && Field<AppSelect>(editor, "priority").SelectedIndex == 0, "Editor restores saved title and priority");
        Require(!Descendants(editor).Any(c => c.AccessibleName == "状态" || c.Text == "状态"), "Todo editor has no task status field");
        var type = Field<AppSelect>(editor, "type"); type.SelectedIndex = 1;
        Require(!Field<TodoDateField>(editor, "date").Enabled && !Field<AppSelect>(editor, "recurrence").Enabled, "Long-term editor disables irrelevant deadline and recurrence controls");
        type.SelectedIndex = 2; Field<AppSelect>(editor, "recurrence").SelectedIndex = 2;
        Require(Field<AppSelect>(editor, "day").Items.Count == 31, "Monthly editor offers all 31 recurrence days");
        editor.Size = editor.MinimumSize; editor.PerformLayout();
        foreach (var button in Descendants(editor).OfType<AppButton>())
            Require(button.Parent!.ClientRectangle.Contains(button.Bounds), "Editor action fits at minimum size: " + button.Text);
        editor.ClientSize = new Size(660, 740);
        TodoDateSelectionChecks();
        var output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../.work/todo-preview"));
        Directory.CreateDirectory(output);
        SelectScrollChecks(output);
        form.Opacity = 0; form.Show(); editor.Opacity = 0; editor.Show(); Pump(TimeSpan.FromMilliseconds(100));
        form.ClientSize = new Size(1000, 700); form.PerformLayout();
        using (var bitmap = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, form.ClientRectangle); bitmap.Save(Path.Combine(output, "list.png")); }
        using (var bitmap = new Bitmap(editor.Width, editor.Height)) { editor.DrawToBitmap(bitmap, editor.ClientRectangle); bitmap.Save(Path.Combine(output, "editor.png")); }
        var timer = Field<System.Windows.Forms.Timer>(form, "deadlineTimer");
        Require(timer.Enabled, "An open todo window refreshes deadline colors automatically");
        form.Dispose(); Require(!timer.Enabled, "Closing the todo window stops its deadline timer");
    }
    private static void TodoDateSelectionChecks()
    {
        using var editor = new TodoEditor(new TodoItem { Title = "日期选择", Date = new DateOnly(2028, 1, 31), Time = new TimeOnly(23, 59) }, false);
        _ = editor.Handle;
        var date = Field<TodoDateField>(editor, "date"); var time = Field<TodoTimeField>(editor, "time");
        var year = Field<AppSelect>(date, "year"); var month = Field<AppSelect>(date, "month"); var day = Field<AppSelect>(date, "day");
        Require(month.Items.Count == 12 && day.Items.Count == 31 && date.Value == new DateOnly(2028, 1, 31) && time.Value == new TimeOnly(23, 59),
            "Date and time selectors restore an existing deadline and offer all months");
        month.SelectedIndex = 1;
        Require(day.Items.Count == 29 && date.Value == new DateOnly(2028, 2, 29), "Changing from January 31 to leap-year February clamps the day to 29");
        year.SelectedIndex = year.Items.IndexOf(2027);
        Require(day.Items.Count == 28 && date.Value == new DateOnly(2027, 2, 28), "Changing year removes February 29 when it is not a leap year");
        month.SelectedIndex = 3;
        Require(day.Items.Count == 30, "April offers exactly 30 valid days");
        Require(Field<AppSelect>(time, "hour").Items.Count == 24 && Field<AppSelect>(time, "minute").Items.Count == 60, "Time selectors offer hours 0 through 23 and minutes 0 through 59");
        Field<CheckBox>(date, "enabled").Checked = false;
        Require(date.Value == null && !time.Enabled, "Clearing the date leaves it optional and disables the time field");
        var save = Descendants(editor).OfType<AppButton>().Single(button => button.Text == "保存");
        typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(save, [EventArgs.Empty]);
        Require(editor.Result.Date == null && editor.Result.Time == null, "Saving a cleared date also removes its previously selected time");
        Field<CheckBox>(date, "enabled").Checked = true;
        Field<CheckBox>(time, "enabled").Checked = true;
        Field<AppSelect>(time, "hour").SelectedIndex = 0; Field<AppSelect>(time, "minute").SelectedIndex = 0;
        typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(save, [EventArgs.Empty]);
        Require(editor.Result.Date == new DateOnly(2027, 4, 28) && editor.Result.Time == TimeOnly.MinValue, "Dropdown selections save valid dates and midnight without manual text parsing");
        Field<CheckBox>(time, "enabled").Checked = false;
        typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(save, [EventArgs.Empty]);
        Require(editor.Result.Date.HasValue && editor.Result.Time == null, "A deadline date can be saved without a specific time");
        using var historical = new TodoDateField(new DateOnly(1800, 12, 31));
        Require(historical.Value == new DateOnly(1800, 12, 31), "An existing year outside the usual list is preserved");
    }
    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private static void SelectScrollChecks(string output)
    {
        using var host = new Form { ClientSize = new Size(300, 100), Opacity = 0 };
        var select = new AppSelect { MaxVisibleItems = 5, Width = 160, Font = AppTheme.Body, AccessibleName = "分钟" };
        select.Items.AddRange(Enumerable.Range(0, 60).Select(i => (object)$"{i:00}分")); select.SelectedIndex = 15; host.Controls.Add(select);
        host.Show(); Pump(TimeSpan.FromMilliseconds(30)); Call(select, "TogglePopup");
        var dropdown = Field<ToolStripDropDown>(select, "pixelPopup"); var list = Field<PixelSelectList>(select, "pixelList");
        var rowHeight = Field<int>(list, "rowHeight"); var inset = Field<int>(list, "inset"); var motion = Field<ScrollMotion>(list, "motion");
        Require(list.Height == rowHeight * 5 + inset * 2 && dropdown.Height == list.Height, "Long dropdowns retain exactly five rows of viewport height");
        Require(motion.Position <= 15 * rowHeight && motion.Position + rowHeight * 5 >= 16 * rowHeight, "Opening a long dropdown exposes the saved selection");
        motion.MoveTo(0, false); list.ScrollWheel(-120);
        Require(motion.Target > 0 && motion.Target < rowHeight && select.SelectedIndex == 15, "A wheel notch moves a fixed pixel distance without selecting another option");
        motion.Advance(TimeSpan.FromMilliseconds(20)); Call(list, "RefreshPosition");
        Require(motion.Position > 0 && motion.Position < motion.Target, "Dropdown scrolling interpolates through partial-row pixel offsets");
        motion.Advance(TimeSpan.FromSeconds(1)); list.StopScrolling(); Call(list, "RefreshPosition");
        using (var bitmap = new Bitmap(dropdown.Width, dropdown.Height)) { dropdown.DrawToBitmap(bitmap, dropdown.ClientRectangle); bitmap.Save(Path.Combine(output, "scrolling-options.png")); }
        var point = new Point(inset + 30, inset + (int)(rowHeight * .8));
        var expected = (int)((point.Y - inset + motion.Position) / rowHeight);
        Call(list, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0));
        Call(list, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0));
        Require(select.SelectedIndex == expected && !dropdown.Visible, "Clicking after a partial-row scroll commits the option under the pointer and closes the dropdown");
        Call(select, "TogglePopup"); list = Field<PixelSelectList>(select, "pixelList");
        Call(list, "OnKeyDown", new KeyEventArgs(Keys.End));
        Require(select.SelectedIndex == expected, "Keyboard browsing does not commit until confirmation");
        Call(list, "OnKeyDown", new KeyEventArgs(Keys.Enter));
        Require(select.SelectedIndex == 59 && !Field<ToolStripDropDown>(select, "pixelPopup").Visible, "End then Enter can select the last option in a long dropdown");
        Call(select, "TogglePopup"); list = Field<PixelSelectList>(select, "pixelList"); motion = Field<ScrollMotion>(list, "motion");
        motion.MoveTo(0, false); list.ScrollWheel(120);
        Require(motion.Target == 0, "Pixel scrolling clamps at the first option");
        motion.MoveTo(motion.Maximum, false); list.ScrollWheel(-120);
        Require(motion.Target == motion.Maximum, "Pixel scrolling clamps at the final option");
        motion.MoveTo(0, false); list.ScrollWheel(-30);
        Require(motion.Target > 0 && motion.Target < rowHeight / 2d, "High-resolution wheel input retains fractional scroll distances");
        Call(list, "OnKeyDown", new KeyEventArgs(Keys.Escape));
        Require(select.SelectedIndex == 59 && !Field<ToolStripDropDown>(select, "pixelPopup").Visible && !Field<System.Windows.Forms.Timer>(list, "timer").Enabled,
            "Escape cancels browsing without changing the value and stops the animation timer");
    }
}
