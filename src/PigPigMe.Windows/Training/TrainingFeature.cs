using PigPigMe.Core;

namespace PigPigMe.Windows.Training;

internal sealed class TrainingFeature(string folder, Func<Point> anchor) : IPetFeature
{
    private TrainingForm? form;
    public string Id => "training";
    public bool HasActiveUi => form is { IsDisposed: false, Visible: true };
    public void Activate(FeatureContext context) { }
    public void Open()
    {
        try
        {
            if (form is not { IsDisposed: false }) form = new TrainingForm(new TrainingStore(folder), anchor());
            form.Show(); if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            NativeWindow.ShowWithoutFocus(form);
            form.Activate();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { AppDialog.Show("训练清单无法读取，原文件已保留。\n" + error.Message, "比赛与补题"); }
    }
    public void Dispose() => form?.Dispose();
}
