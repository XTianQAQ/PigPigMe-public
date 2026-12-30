using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PigPigMe.Portable;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace PigPigMe.Desktop;

internal sealed partial class WorkspaceWindow
{
    private static readonly string? CurrentReleaseTag = typeof(WorkspaceWindow).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "PigPigMe.ReleaseTag")?.Value;
    private static readonly ReleaseUpdates Releases = new(CreateUpdateHttpClient());
    private static readonly Geometry DownloadIcon = Geometry.Parse("M12,3 V15 M7,10 L12,15 17,10 M4,16 V20 H20 V16");
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);
    private static DateTimeOffset lastReleaseCheck;
    private static ReleaseUpdate? availableRelease;
    private Task<ReleaseUpdate?>? updateCheck;
    private Button? updateButton;
    private Border? updateDot;
    private Window? updateWindow;
    private Task? updateDialogClosed;
    private static string UpdateFolder => Path.Combine(Program.DataFolder, "updates");
    private static string UpdateHistoryPath => Path.Combine(UpdateFolder, "history.json");

    private static HttpClient CreateUpdateHttpClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PigPigMe");
        return client;
    }

    private Button BuildUpdateButton()
    {
        var button = PracticeIcon(ActionButton("检查更新", () => _ = GuardAsync(ShowUpdateDialog)), DownloadIcon);
        button.Classes.Add("workspace-action");
        button.VerticalAlignment = VerticalAlignment.Center;
        updateDot = new Border
        {
            Classes = { "update-available-dot" }, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false
        };
        var glyph = (Control)button.Content!;
        button.Content = null;
        button.Content = new Grid { Children = { glyph, updateDot } };
        // The grid fills the button so the badge can sit at its top-right corner.
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.VerticalContentAlignment = VerticalAlignment.Stretch;
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        updateButton = button;
        UpdateIndicator();
        return button;
    }

    private void UpdateIndicator()
    {
        if (updateButton is null || updateDot is null) return;
        updateDot.IsVisible = availableRelease != null;
        var label = availableRelease is { } release ? $"可更新至 {release.Notes.Tag}" : "检查更新";
        ToolTip.SetTip(updateButton, label);
        AutomationProperties.SetName(updateButton, label);
    }

    private async Task InitializeUpdates()
    {
        if (!ReleaseUpdates.IsReleaseTag(CurrentReleaseTag) || Program.SmokeTest) return;
        try
        {
            var history = UpdateHistory.Load(UpdateHistoryPath);
            if (history is null) new UpdateHistory(CurrentReleaseTag!).Save(UpdateHistoryPath);
            else if (history.NeedsNotesFor(CurrentReleaseTag!))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                var notes = history.PendingNotes?.Tag == CurrentReleaseTag ? history.PendingNotes :
                    await Releases.FindNotesAsync(CurrentReleaseTag!, timeout.Token);
                if (updateDialogClosed is { } dialogClosed) await dialogClosed;
                if (lifetime.IsCancellationRequested) return;
                await ShowInstalledUpdate(notes ?? new UpdateNotes(CurrentReleaseTag!, "请查看 GitHub 上的完整发布说明。"));
                new UpdateHistory(CurrentReleaseTag!).Save(UpdateHistoryPath);
            }
        }
        catch (Exception e) when (IsUpdateError(e)) { }

        if (lifetime.IsCancellationRequested || DateTimeOffset.UtcNow - lastReleaseCheck < CheckInterval) return;
        try { await CheckForUpdate(); }
        catch (Exception e) when (IsUpdateError(e)) { }
    }

    private async Task<ReleaseUpdate?> CheckForUpdate()
    {
        var check = updateCheck ??= CheckCore();
        try { return await check; }
        finally { if (ReferenceEquals(updateCheck, check)) updateCheck = null; }

        async Task<ReleaseUpdate?> CheckCore()
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var release = await Releases.FindAsync(CurrentReleaseTag!, RuntimeInformation.OSArchitecture, timeout.Token);
            if (lifetime.IsCancellationRequested) return null;
            availableRelease = release;
            lastReleaseCheck = DateTimeOffset.UtcNow;
            UpdateIndicator();
            if (release != null)
            {
                try
                {
                    var history = UpdateHistory.Load(UpdateHistoryPath) ?? new UpdateHistory(CurrentReleaseTag!);
                    if (history.PendingNotes != release.Notes) (history with { PendingNotes = release.Notes }).Save(UpdateHistoryPath);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            return release;
        }
    }

    private async Task ShowUpdateDialog()
    {
        if (updateWindow != null)
        {
            MacWindow.Restore(updateWindow);
            return;
        }
        var message = Text("正在检查更新…", true);
        var details = Text("");
        var progress = new ProgressBar { Minimum = 0, Maximum = 1, IsVisible = false };
        var close = new Button { Content = "关闭", IsCancel = true };
        var download = new Button { Content = "更新并重启", Classes = { "primary" }, IsEnabled = false };
        var release = availableRelease;
        var github = ActionButton("查看 GitHub", () =>
            OpenUrl(release?.Notes.ReleaseUrl ?? "https://github.com/XTianQAQ/PigPigMe-public/releases"));
        var currentLabel = Text($"当前版本  {CurrentReleaseTag ?? "开发构建"}", true);
        var dialog = UpdateDialog("软件更新", Column(currentLabel, message, details, progress), Row(github, close, download));
        using var dialogLifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        dialog.Closed += (_, _) => dialogLifetime.Cancel();
        close.Click += (_, _) => dialog.Close();
        string? savedPackage = null;
        var preparing = false;

        void DisplayRelease()
        {
            message.Text = release == null ? "已是当前发布渠道的最新版本。" : $"可更新至 {release.Notes.Tag}";
            details.Text = release?.Notes.Summary;
            download.IsEnabled = release != null;
        }

        dialog.Opened += async (_, _) =>
        {
            if (!ReleaseUpdates.IsReleaseTag(CurrentReleaseTag))
            {
                message.Text = "此开发构建没有发布版本号。";
                return;
            }
            try
            {
                release = await CheckForUpdate();
                if (dialog.IsVisible) DisplayRelease();
            }
            catch (Exception e) when (IsUpdateError(e))
            {
                if (!dialog.IsVisible) return;
                DisplayRelease();
                message.Text = release == null ? "无法连接 GitHub 检查更新，请稍后重试。" : $"检查失败。可下载已找到的 {release.Notes.Tag}。";
            }
        };

        download.Click += async (_, _) =>
        {
            if (savedPackage != null) { Guard(() => ShowInFinder(savedPackage)); return; }
            if (release is not { } target) return;
            download.IsEnabled = false;
            preparing = false;
            progress.Value = 0;
            progress.IsVisible = true;
            close.Content = "取消下载";
            message.Text = "正在下载更新…";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(dialogLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            try
            {
                savedPackage = await Releases.DownloadAsync(target, Path.Combine(UpdateFolder, target.Notes.Tag),
                    new Progress<double>(value =>
                    {
                        if (preparing || !progress.IsVisible) return;
                        progress.Value = value;
                        message.Text = $"正在下载更新… {value:P0}";
                    }), timeout.Token);
                if (!dialog.IsVisible) return;
                preparing = true;
                progress.IsVisible = false;
                close.Content = "取消";
                message.Text = "正在解压并检查应用，完成后将自动重启…";
                if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
                    desktop.MainWindow is not { } mainWindow)
                    throw new InvalidDataException("无法自动重启。");
                await PrepareInstallation(savedPackage, target.Notes.Tag, timeout.Token);
                dialog.Close();
                mainWindow.Close();
            }
            catch (Exception e) when (IsUpdateError(e))
            {
                if (!dialog.IsVisible) return;
                if (savedPackage != null)
                {
                    message.Text = "无法自动安装，当前版本未更改。";
                    details.Text = "请检查安装目录写入权限、磁盘空间和更新包，或在 Finder 中手动安装已下载的 ZIP。";
                    download.Content = "在 Finder 中显示";
                }
                else message.Text = e is InvalidDataException ? e.Message : "下载未完成，请稍后重试。";
            }
            finally
            {
                progress.IsVisible = false;
                close.Content = "关闭";
                download.IsEnabled = true;
            }
        };

        await ShowUpdateWindow(dialog);
    }

    private async Task ShowInstalledUpdate(UpdateNotes notes)
    {
        var close = new Button { Content = "知道了", Classes = { "primary" }, IsDefault = true, IsCancel = true };
        var dialog = UpdateDialog("更新完成", Column(Text($"已更新至 {notes.Tag}", true), Text(notes.Summary)),
            Row(ActionButton("完整发布说明", () => OpenUrl(notes.ReleaseUrl)), close));
        close.Click += (_, _) => dialog.Close();
        await ShowUpdateWindow(dialog);
    }

    // Keep the workspace interactive even when macOS puts the update window on another Space.
    private Task ShowUpdateWindow(Window dialog)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.Closed += (_, _) =>
        {
            updateWindow = null;
            updateDialogClosed = null;
            closed.TrySetResult();
        };
        MacWindow.ConfigureSpaces(dialog, allSpaces: false);
        dialog.Show(this);
        updateWindow = dialog;
        updateDialogClosed = closed.Task;
        return closed.Task;
    }

    private static Window UpdateDialog(string title, Control content, StackPanel actions)
    {
        var panel = new DockPanel { Margin = new Thickness(24) };
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.Margin = new Thickness(0, 16, 0, 0);
        DockPanel.SetDock(actions, Dock.Bottom);
        panel.Children.Add(actions);
        panel.Children.Add(WorkspacePage(content));
        return new Window
        {
            Title = title, Width = 500, Height = 335, MinWidth = 440, MinHeight = 285,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel
        };
    }

    private static async Task PrepareInstallation(string package, string tag, CancellationToken cancellation)
    {
        var app = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))?.Parent;
        if (!OperatingSystem.IsMacOS() || app?.Extension != ".app" || app.FullName.Contains("/AppTranslocation/"))
            throw new InvalidDataException("请先将应用移到可写目录。");

        using var reader = new StreamReader(typeof(WorkspaceWindow).Assembly.GetManifestResourceStream("install-update.sh")!);
        var start = new ProcessStartInfo("/bin/sh")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            WorkingDirectory = "/",
            ArgumentList = { "-c", reader.ReadToEnd(), "install-update", app.FullName, package,
                tag[1..].Split('-')[0], Environment.ProcessId.ToString() }
        };
        using var installer = Process.Start(start) ?? throw new IOException();
        // EOF cancels the helper if the dialog closes before we approve the swap.
        using var input = installer.StandardInput;
        using var output = installer.StandardOutput;
        if (await output.ReadLineAsync(cancellation) != "ready")
            throw new InvalidDataException("更新包未通过安装检查。");
        cancellation.ThrowIfCancellationRequested();
        input.WriteLine("install");
        input.Flush();
    }

    private static void ShowInFinder(string file)
    {
        using var finder = Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-R", file } });
    }

    private static bool IsUpdateError(Exception error) => error is HttpRequestException or OperationCanceledException or
        IOException or InvalidDataException or UnauthorizedAccessException or JsonException or NotSupportedException or
        System.ComponentModel.Win32Exception;
}
