using PigPigMe.Core;

namespace PigPigMe.Windows.Training;

internal sealed class TrainingFeature(string folder, Func<Point> anchor, Action openAccounts) : IPetFeature
{
    private TrainingForm? form;
    private Panel? accountHost;
    public string Id => "training";
    public bool HasActiveUi => form is { IsDisposed: false, Visible: true };
    public void Activate(FeatureContext context) { }
    public void Open()
    {
        try
        {
            var window = Window();
            window.Show(); if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
            NativeWindow.ShowWithoutFocus(window);
            window.Activate();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { AppDialog.Show("训练清单无法读取，原文件已保留。\n" + error.Message, "比赛与补题"); }
    }
    internal Control CreateAccountsPage()
    {
        var host = new Panel { Padding = new Padding(18, 4, 18, 8) };
        try
        {
            Window().MoveAccountEditor(host);
            accountHost = host;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            host.Controls.Add(new Label { Text = "训练清单无法读取，原文件已保留。", AutoSize = true });
        }
        return host;
    }

    internal void RestoreAccounts()
    {
        if (accountHost == null) return;
        form?.MoveAccountEditor(null);
        accountHost = null;
    }

    private TrainingForm Window()
    {
        if (form is { IsDisposed: false }) return form;
        var window = new TrainingForm(new TrainingStore(folder), anchor());
        window.AccountsRequested += openAccounts;
        window.FormClosing += (_, e) =>
        {
            if (accountHost == null || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            window.Hide();
        };
        return form = window;
    }

    public void Dispose()
    {
        RestoreAccounts();
        form?.Dispose();
    }
}
