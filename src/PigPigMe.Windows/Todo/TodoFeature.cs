using PigPigMe.Core;

namespace PigPigMe.Windows.Todo;

internal sealed class TodoFeature(Func<Point> anchor) : IPetFeature
{
    private TodoForm? form;
    public string Id => "todo";
    public bool HasActiveUi => form is { IsDisposed: false, Visible: true };
    public void Activate(FeatureContext context) { }
    public void Open()
    {
        try
        {
            if (form is not { IsDisposed: false }) form = new TodoForm(new TodoStore(TodoStore.UserFolder), anchor());
            form.Show();
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            NativeWindow.ShowWithoutFocus(form); form.Activate();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or FormatException)
        { AppDialog.Show("待办清单无法读取，原文件已保留。\n" + error.Message, "待办清单"); }
    }
    public void Dispose() => form?.Dispose();
}
