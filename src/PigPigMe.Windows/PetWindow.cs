using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
using Microsoft.Win32;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;
using PigPigMe.Windows.Training;
using PigPigMe.Windows.Todo;

namespace PigPigMe.Windows;

internal sealed class PetWindow : Form
{
    private readonly string packFolder, dataFolder, settingsPath;
    private readonly PetSettings settings;
    private readonly PetEngine engine;
    private readonly PetEventBus events = new();
    private readonly FeatureHost features;
    private readonly AnimationCache cache = new();
    private readonly InteractionImages interactionImages;
    private readonly PointerIdleTrigger pointerIdle = new();
    private readonly IdleAppearanceSchedule idleAppearances = new();
    private readonly System.Windows.Forms.Timer animationTimer = new();
    private readonly System.Windows.Forms.Timer heartbeat = new() { Interval = 1000 };
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip menu = new() { AutoClose = true };
    private readonly Font captionFont = new("Microsoft YaHei UI", 9, FontStyle.Regular, GraphicsUnit.Point);
    private readonly Font markFont = new("Microsoft YaHei UI", 15, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Stopwatch lifetime = Stopwatch.StartNew();
    private readonly bool smokeTest;
    private readonly bool inspection;
    private readonly bool configure;
    private readonly bool openTranslation;
    private TranslationFeature? translation;
    private TrainingFeature? training;
    private TodoFeature? todo;
    private bool captureHidden;
    private bool textHotkeyReady, screenshotHotkeyReady;
    private readonly List<object> smokeSamples = [];
    private readonly Random random = new();
    private AnimationAsset? asset;
    private bool customAsset;
    private string? interactionLoadError;
    private bool mouseIdleEnabled;
    private int mouseIdleTriggers;
    private int idleAnimationFramesPlayed, idleAnimationExpectedFrames, idleAnimationsCompleted;
    private Bitmap? surface;
    private int frame;
    private DateTimeOffset nextFrame, bubbleUntil;
    private string? bubble;
    private DateTimeOffset actionStarted = DateTimeOffset.UtcNow;
    private Point downCursor, downWindow;
    private bool pointerDown, dragStarted, hiddenByUser, suspended, sessionLocked, disposed;
    private int direction = -1, smokeStep = -1, pulseCount, presentationCount;
    private long lastMetricsSecond = -1;
    private double lastPulse;

    public PetWindow(PetPack pack, string packFolder, string dataFolder, bool smokeTest, bool inspection, bool configure = false, bool openTranslation = false, bool readingPreview = false)
    {
        this.packFolder = packFolder;
        this.dataFolder = dataFolder;
        this.smokeTest = smokeTest;
        this.inspection = inspection;
        this.configure = configure;
        this.openTranslation = openTranslation;
        settingsPath = Path.Combine(dataFolder, "settings.json");
        settings = PetSettings.Load(settingsPath);
        // Start in place on every launch, including when an older mode was saved.
        settings.Mode = PetMode.Stay;
        interactionImages = new InteractionImages(Path.Combine(AppContext.BaseDirectory, "互动素材"));
        try { interactionImages.Reload(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { interactionLoadError = "互动素材暂时无法读取，先使用原有动作。"; }
        idleAppearances.Configure(interactionImages.IdleImages(), lifetime.Elapsed);
        Text = "猪猪 · PigPigMe";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = inspection;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        ResizeSurface();
        var work = Screen.PrimaryScreen!.WorkingArea;
        Location = settings.X.HasValue && settings.Y.HasValue
            ? new Point(settings.X.Value, settings.Y.Value)
            : new Point(work.Right - Width - 48, work.Bottom - Height - 24);
        ClampToScreen();

        engine = new PetEngine(pack, DateTimeOffset.UtcNow);
        features = new FeatureHost(new FeatureContext(events, engine, () => DateTimeOffset.UtcNow));
        features.Register("interaction", () => new InteractionFeature());
        features.Register("judge-reactions", () => new JudgeReactionFeature());
        features.Register("todo", () => todo = new TodoFeature(() => new Point(Left, Top)));
        features.Register("training", () => training = new TrainingFeature(dataFolder, () => new Point(Left, Top)));
        features.Register("translation", () => translation = new TranslationFeature(dataFolder,
            () => new Point(Left, Top), hidden => { captureHidden = hidden; RefreshSuspension(); },
            () => settings.TranslationPinned, pinned => { settings.TranslationPinned = pinned; SaveSettings(); }));
        features.Enable("interaction");
        engine.Changed += ApplyAction;
        engine.SetMode(settings.Mode, DateTimeOffset.UtcNow);

        tray = new NotifyIcon { Text = "猪猪 · 右键打开菜单", Icon = MakeTrayIcon(), Visible = true };
        BuildMenu();
        TranslationTheme.ApplyMenu(menu);
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => { hiddenByUser = false; RefreshSuspension(); };
        animationTimer.Tick += (_, _) => Pulse();
        heartbeat.Tick += (_, _) => Heartbeat();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        Shown += (_, _) =>
        {
            ApplyAction(engine.Current);
            ShowBubble("你好呀，我是你的猪猪。\n右键我，就能找到菜单。", 6500);
            if (interactionLoadError != null) ShowBubble(interactionLoadError, 6500);
            heartbeat.Start();
            // Show explicitly after startup; launchers may request a hidden startup window.
            BeginInvoke(() => NativeWindow.ShowWithoutFocus(this));
            if (!textHotkeyReady || !screenshotHotkeyReady)
                ShowBubble("翻译快捷键被占用，\n可以从右键菜单打开。", 6000);
            if (configure) BeginInvoke(() => Translation().OpenSettings());
            if (Environment.GetCommandLineArgs().Contains("--training")) BeginInvoke(OpenTraining);
            if (Environment.GetCommandLineArgs().Contains("--todo")) BeginInvoke(OpenTodo);
            if (readingPreview) BeginInvoke(() => Translation().OpenReadingPreview());
            else if (openTranslation) BeginInvoke(() => Translation().OpenText());
            var idlePreviewPath = Path.Combine(AppContext.BaseDirectory, "idle-preview.flag");
            if (inspection && File.Exists(idlePreviewPath))
            {
                var name = File.ReadAllText(idlePreviewPath).Trim();
                var preview = interactionImages.IdleImages().Variations.FirstOrDefault(file => Path.GetFileName(file) == name);
                if (preview != null) BeginInvoke(() =>
                {
                    if (engine.Current.Id == "idle" && idleAppearances.StartVariation(preview, lifetime.Elapsed)) ApplyAction(engine.Current);
                });
            }
        };
    }

    protected override bool ShowWithoutActivation => !inspection;
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        (textHotkeyReady, screenshotHotkeyReady) = NativeWindow.RegisterTranslationHotkeys(Handle);
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        NativeWindow.UnregisterTranslationHotkeys(Handle);
        textHotkeyReady = screenshotHotkeyReady = false;
        base.OnHandleDestroyed(e);
    }
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000; if (!inspection) cp.ExStyle |= 0x80 | 0x08000000; return cp; }
    }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    private TranslationFeature Translation()
    {
        features.Enable("translation");
        return translation!;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && !disposed)
        {
            if (m.WParam.ToInt32() == NativeWindow.TranslateTextHotkey)
                BeginInvoke(async () => await Translation().TranslateSelectionAsync());
            if (m.WParam.ToInt32() == NativeWindow.TranslateScreenshotHotkey)
                BeginInvoke(async () => await Translation().CaptureAsync());
            return;
        }
        base.WndProc(ref m);
    }

    private void BuildMenu()
    {
        var title = menu.Items.Add("猪猪 · PigPigMe");
        title.Enabled = false;
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("比赛与补题…", null, (_, _) => OpenTraining());
        menu.Items.Add("待办清单…", null, (_, _) => OpenTodo());
        menu.Items.Add(new ToolStripMenuItem("文字翻译…", null, (_, _) => Translation().OpenText()) { ShortcutKeyDisplayString = "Ctrl+Alt+Shift+T" });
        menu.Items.Add(new ToolStripMenuItem("截图翻译…", null, async (_, _) => await Translation().CaptureAsync()) { ShortcutKeyDisplayString = "Ctrl+Shift+Alt+A" });
        menu.Items.Add(new ToolStripSeparator());
        // Deferred controls are retained below for a future release.
        var tools = new ToolStripMenuItem("设置与工具");
        tools.DropDownItems.Add("DeepSeek 设置…", null, (_, _) => Translation().OpenSettings());
        var materials = new ToolStripMenuItem("互动素材");
        materials.DropDownItems.Add("打开素材文件夹", null, (_, _) =>
        {
            try { Directory.CreateDirectory(interactionImages.Root); Process.Start(new ProcessStartInfo(interactionImages.Root) { UseShellExecute = true }); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            { ShowBubble("素材文件夹没有打开，请稍后重试。", 4500); }
        });
        materials.DropDownItems.Add("重新加载", null, (_, _) => ReloadInteractionImages()); tools.DropDownItems.Add(materials);
        var fullscreen = new ToolStripMenuItem("全屏时自动躲起来") { CheckOnClick = true, Checked = settings.HideInFullscreen };
        fullscreen.CheckedChanged += (_, _) => { settings.HideInFullscreen = fullscreen.Checked; SaveSettings(); RefreshSuspension(); };
        tools.DropDownItems.Add(fullscreen);
        tools.DropDownItems.Add(new ToolStripSeparator()); tools.DropDownItems.Add("运行状态", null, (_, _) => ShowStatus());
        menu.Items.Add(tools);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("暂时隐藏", null, (_, _) => { hiddenByUser = true; RefreshSuspension(); });
        menu.Items.Add("退出猪猪", null, (_, _) => Close());
        menu.Closed += (_, _) => NativeWindow.CompleteContextMenu(this);
    }

    // To restore activity controls, add this menu in BuildMenu.
    private ToolStripMenuItem CreateDeferredActivityMenu()
    {
        var modes = new ToolStripMenuItem("活动模式");
        AddMode("自己玩一会儿", PetMode.Automatic, modes.DropDownItems);
        AddMode("乖乖待在这里", PetMode.Stay, modes.DropDownItems);
        AddMode("睡一觉", PetMode.Sleep, modes.DropDownItems);
        AddMode("看会儿书", PetMode.Read, modes.DropDownItems);
        modes.DropDownOpening += (_, _) =>
        {
            foreach (ToolStripItem item in modes.DropDownItems)
                if (item is ToolStripMenuItem modeItem && modeItem.Tag is PetMode mode) modeItem.Checked = engine.Mode == mode;
        };
        return modes;
    }

    // Retained for a future release; currently not called by BuildMenu.
    private void AddDeferredToolMenus(ToolStripMenuItem tools)
    {
        var previews = new ToolStripMenuItem("测评反应预览");
        foreach (var (code, label) in new[] { ("AC", "AC · 给你点赞"), ("WA", "WA · 猪猪疑惑"), ("TLE", "TLE · 急急急"), ("RE", "RE · 猪猪晕倒") })
            previews.DropDownItems.Add(label, null, (_, _) =>
            {
                features.Enable("judge-reactions");
                events.Publish(new PetEvent("judge.result", code));
            });
        tools.DropDownItems.Add(previews);
        var sizeMenu = new ToolStripMenuItem("小猪大小");
        foreach (var (value, label) in new[] { (128, "小小猪"), (168, "普通猪"), (224, "大猪猪") })
            sizeMenu.DropDownItems.Add(label, null, (_, _) => SetPetSize(value));
        tools.DropDownItems.Add(sizeMenu);
        var lowPower = new ToolStripMenuItem("省电模式") { CheckOnClick = true, Checked = settings.LowPower };
        lowPower.CheckedChanged += (_, _) => { settings.LowPower = lowPower.Checked; SaveSettings(); WakeAnimation(); };
        tools.DropDownItems.Add(lowPower);
    }

    private void AddMode(string label, PetMode mode, ToolStripItemCollection items)
    {
        var item = new ToolStripMenuItem(label) { Tag = mode };
        item.Click += (_, _) =>
        {
            engine.SetMode(mode, DateTimeOffset.UtcNow);
            settings.Mode = mode;
            SaveSettings();
        };
        items.Add(item);
    }

    private void OpenTodo()
    {
        features.Enable("todo");
        todo!.Open();
    }

    private void OpenTraining()
    {
        features.Enable("training");
        training!.Open();
    }

    private void ApplyAction(PetAction action)
    {
        if (action.Id != "idle") idleAppearances.Interrupt(lifetime.Elapsed);
        actionStarted = DateTimeOffset.UtcNow;
        frame = 0;
        if (action.Motion == "walk") direction = random.Next(2) == 0 ? -1 : 1;
        if (suspended) return;
        asset = null; customAsset = false;
        while ((action.Id == "idle" ? idleAppearances.File : interactionImages.Choose(action.Id)) is { } customFile)
        {
            try { asset = cache.Get(customFile); customAsset = true; break; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException)
            {
                interactionImages.Reject(customFile);
                if (action.Id == "idle") idleAppearances.Configure(interactionImages.IdleImages(), lifetime.Elapsed);
            }
        }
        asset ??= cache.Get(PetPack.ResolveAsset(packFolder, action.File));
        asset.Select(0);
        nextFrame = DateTimeOffset.UtcNow.AddMilliseconds(asset.Delay(0, settings.LowPower));
        if (action.Id == "idle")
        {
            idleAppearances.Decoded(asset.FrameCount > 1);
            if (idleAppearances.IsVariation && idleAppearances.IsAnimation)
            { idleAnimationFramesPlayed = 1; idleAnimationExpectedFrames = asset.FrameCount; }
        }
        if (customAsset && asset.FrameCount > 1) engine.ExtendReaction(DateTimeOffset.UtcNow, asset.CycleDuration(settings.LowPower));
        if (!customAsset && !string.IsNullOrEmpty(action.Caption)) ShowBubble(action.Caption, Math.Min(action.DurationMs, 5500));
        else { bubble = null; bubbleUntil = DateTimeOffset.MinValue; }
        WakeAnimation();
        if (inspection) WriteMetrics("appearance-preview.json");
    }

    private void ReloadInteractionImages()
    {
        try
        {
            interactionImages.Reload();
            idleAppearances.Configure(interactionImages.IdleImages(), lifetime.Elapsed);
            asset = null; cache.Trim();
            ApplyAction(engine.Current);
            ShowBubble($"已加载 {interactionImages.Count} 张互动素材。\n空文件夹继续使用原有动作。", 5500);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { ShowBubble("互动素材未能加载，请检查文件夹是否可读。", 5000); }
    }

    private void ShowBubble(string text, int duration)
    {
        bubble = text;
        bubbleUntil = DateTimeOffset.UtcNow.AddMilliseconds(duration);
        WakeAnimation();
    }

    private void WakeAnimation()
    {
        if (suspended || disposed) return;
        lastPulse = lifetime.Elapsed.TotalSeconds;
        animationTimer.Interval = settings.LowPower ? 80 : 40;
        animationTimer.Start();
        if (IsHandleCreated) Render();
    }

    private void Pulse()
    {
        if (suspended || asset == null) return;
        pulseCount++;
        var now = DateTimeOffset.UtcNow;
        var dt = Math.Clamp(lifetime.Elapsed.TotalSeconds - lastPulse, 0, 0.12);
        lastPulse = lifetime.Elapsed.TotalSeconds;
        var changed = false;
        var animate = customAsset || engine.Current.Animate;
        if (animate && asset.FrameCount > 1 && now >= nextFrame)
        {
            if (engine.Current.Id == "idle" && idleAppearances.IsVariation && idleAppearances.IsAnimation)
            {
                if (frame == asset.FrameCount - 1)
                {
                    idleAppearances.CompleteAnimation(lifetime.Elapsed); idleAnimationsCompleted++;
                    ApplyAction(engine.Current); return;
                }
                idleAnimationFramesPlayed++;
            }
            frame = (frame + 1) % asset.FrameCount;
            changed = asset.Select(frame);
            nextFrame = now.AddMilliseconds(asset.Delay(frame, settings.LowPower));
        }
        if (engine.CanWalk && !pointerDown && !menu.Visible && (translation?.HasActiveUi != true && training?.HasActiveUi != true && todo?.HasActiveUi != true))
        {
            var work = Screen.FromControl(this).WorkingArea;
            var x = Left + direction * Math.Max(1, (int)Math.Round(36 * dt));
            if (x < work.Left || x + Width > work.Right) direction *= -1;
            else Left = x;
            changed = true;
        }
        if (bubble != null && now >= bubbleUntil) { bubble = null; changed = true; }
        var motion = customAsset ? "none" : engine.Current.Motion;
        bool continuous = motion is "breathe" or "walk" or "shake" or "drag" or "bounce" or "sleep";
        if (changed || continuous) Render();

        var interval = engine.CanWalk ? (settings.LowPower ? 40 : 25) :
            animate && asset.FrameCount > 1 ? Math.Max(20, (int)(nextFrame - now).TotalMilliseconds) :
            motion == "sleep" ? 1000 : continuous ? 200 : 1000;
        animationTimer.Interval = Math.Clamp(interval, 20, 1000);
        if (!continuous && (!animate || asset.FrameCount == 1) && bubble == null) animationTimer.Stop();
    }

    private void Heartbeat()
    {
        RefreshSuspension();
        var now = DateTimeOffset.UtcNow;
        if (!suspended) engine.Tick(now, (translation?.HasActiveUi != true && training?.HasActiveUi != true && todo?.HasActiveUi != true) && !idleAppearances.IsVariation);
        var canChangeIdle = !suspended && !pointerDown && !menu.Visible && (translation?.HasActiveUi != true && training?.HasActiveUi != true && todo?.HasActiveUi != true) &&
            engine.Current.Id == "idle" && (engine.Mode is PetMode.Automatic or PetMode.Stay);
        if (idleAppearances.Update(lifetime.Elapsed, canChangeIdle) && !suspended && engine.Current.Id == "idle")
            ApplyAction(engine.Current);
        var pointer = Cursor.Position;
        mouseIdleEnabled = !suspended && !pointerDown && !menu.Visible && !idleAppearances.IsVariation && (translation?.HasActiveUi != true && training?.HasActiveUi != true && todo?.HasActiveUi != true) &&
            (engine.Mode is PetMode.Automatic or PetMode.Stay) && interactionImages.HasImages("mouse-idle");
        if (pointerIdle.Update(pointer.X, pointer.Y, lifetime.Elapsed, mouseIdleEnabled))
        {
            mouseIdleTriggers++;
            events.Publish(new PetEvent("interaction.mouse.idle"));
        }
        var second = (long)lifetime.Elapsed.TotalSeconds;
        if (second == 10 || second / 60 != lastMetricsSecond / 60)
        {
            WriteMetrics("runtime.json");
            lastMetricsSecond = second;
        }
        if (smokeTest && !suspended)
        {
            var step = (int)(second / 3);
            if (step != smokeStep)
            {
                smokeStep = step;
                var actions = new[] { "idle", "happy", "spin", "walk", "ac", "wa", "tle", "re", "sleep", "read", "grumpy" };
                engine.SetMode(PetMode.Stay, DateTimeOffset.UtcNow);
                engine.React(actions[step % actions.Length], DateTimeOffset.UtcNow);
                smokeSamples.Add(Metrics());
            }
            if (second >= 75)
            {
                File.WriteAllText(Path.Combine(dataFolder, "smoke-test.json"), JsonSerializer.Serialize(new { samples = smokeSamples, final = Metrics() }, PetPack.JsonOptions));
                Close();
            }
        }
    }

    private void RefreshSuspension()
    {
        if (disposed || (!captureHidden && (pointerDown || menu.Visible))) return;
        var shouldSuspend = captureHidden || hiddenByUser || sessionLocked || (settings.HideInFullscreen && (translation?.HasActiveUi != true && training?.HasActiveUi != true && todo?.HasActiveUi != true) && NativeWindow.IsFullscreen(this));
        if (shouldSuspend == suspended) return;
        suspended = shouldSuspend;
        if (suspended)
        {
            idleAppearances.Interrupt(lifetime.Elapsed);
            animationTimer.Stop();
            Hide();
            asset = null;
            cache.Trim();
            surface?.Dispose(); surface = null;
        }
        else
        {
            ResizeSurface();
            engine.Resume(DateTimeOffset.UtcNow);
            ClampToScreen();
            Show();
            Render();
        }
    }

    private void Render()
    {
        if (disposed || suspended || asset == null || !IsHandleCreated) return;
        surface ??= new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(surface))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var action = engine.Current;
            var motion = customAsset ? "none" : action.Motion;
            var elapsed = (DateTimeOffset.UtcNow - actionStarted).TotalSeconds;
            var size = settings.Size;
            var ratio = Math.Min((float)size / asset.Image.Width, (float)size / asset.Image.Height);
            var w = asset.Image.Width * ratio;
            var h = asset.Image.Height * ratio;
            var x = (Width - w) / 2;
            var y = Height - h - 14;
            if (motion == "sleep") y -= 4;
            if (motion == "walk") y -= (float)Math.Abs(Math.Sin(elapsed * 10)) * 3;
            if (motion == "bounce") y -= (float)Math.Abs(Math.Sin(elapsed * 4)) * 9;
            if (motion == "shake") x += (float)Math.Sin(elapsed * 25) * 5;
            if (motion == "breathe") h *= 1 + (float)Math.Sin(elapsed * 1.5) * 0.008f;
            using (var shadow = new SolidBrush(Color.FromArgb(20, 55, 35, 45)))
                g.FillEllipse(shadow, Width / 2 - size * .3f, Height - 16, size * .6f, 8);
            var save = g.Save();
            if (action.FaceDirection && direction > 0)
            {
                g.TranslateTransform(Width, 0); g.ScaleTransform(-1, 1);
            }
            if (motion is "drag" or "flip")
            {
                var cx = x + w / 2; var cy = y + h / 2;
                g.TranslateTransform(cx, cy);
                g.RotateTransform(motion == "flip" ? 180 : (float)Math.Sin(elapsed * 8) * 7);
                g.TranslateTransform(-cx, -cy);
            }
            if (!customAsset && action.Card)
            {
                using var clip = RoundRect(new RectangleF(x, y, w, h), 14);
                g.SetClip(clip);
            }
            g.DrawImage(asset.Image, new RectangleF(x, y, w, h));
            g.Restore(save);
            if (motion is "sleep" or "think")
            {
                using var brush = new SolidBrush(Color.FromArgb(230, AppTheme.Accent));
                g.DrawString(motion == "sleep" ? "Z z" : "?", markFont, brush, Width / 2 + size * .24f, Math.Max(80, y - 6));
            }
            if (bubble != null && DateTimeOffset.UtcNow < bubbleUntil)
            {
                var rect = new RectangleF(8, 7, Width - 16, 58);
                using var path = RoundRect(rect, 13);
                using var fill = new SolidBrush(Color.FromArgb(246, AppTheme.Surface));
                using var border = new Pen(AppTheme.Border, 1);
                using var ink = new SolidBrush(AppTheme.Text);
                using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
                g.FillPath(fill, path); g.DrawPath(border, path);
                g.DrawString(bubble, captionFont, ink, new RectangleF(16, 10, Width - 32, 52), format);
            }
        }
        NativeWindow.Present(this, surface);
        presentationCount++;
    }

    private static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        pointerDown = true;
        dragStarted = false;
        downCursor = Cursor.Position;
        downWindow = Location;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!pointerDown) return;
        var p = Cursor.Position;
        var dx = p.X - downCursor.X; var dy = p.Y - downCursor.Y;
        if (!dragStarted && dx * dx + dy * dy >= 36)
        {
            dragStarted = true;
            events.Publish(new PetEvent("interaction.drag.start"));
        }
        if (dragStarted) { Location = new Point(downWindow.X + dx, downWindow.Y + dy); ClampToScreen(); Render(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right)
        {
            NativeWindow.PrepareContextMenu(this);
            menu.Show(this, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left || !pointerDown) return;
        pointerDown = false;
        Capture = false;
        if (dragStarted)
        {
            dragStarted = false;
            events.Publish(new PetEvent("interaction.drag.end"));
            SaveSettings();
        }
        else events.Publish(new PetEvent("interaction.click"));
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Capture || !pointerDown) return;
        pointerDown = false;
        if (dragStarted) { dragStarted = false; events.Publish(new PetEvent("interaction.drag.end")); SaveSettings(); }
    }

    private void SetPetSize(int value)
    {
        var foot = new Point(Left + Width / 2, Bottom);
        settings.Size = value;
        ResizeSurface();
        Location = new Point(foot.X - Width / 2, foot.Y - Height);
        ClampToScreen(); SaveSettings(); WakeAnimation();
    }

    private void ResizeSurface()
    {
        surface?.Dispose(); surface = null;
        ClientSize = new Size((int)(settings.Size * 1.55), settings.Size + 100);
    }

    private void ClampToScreen()
    {
        var work = Screen.FromPoint(new Point(Left + Width / 2, Top + Height / 2)).WorkingArea;
        Location = new Point(Math.Clamp(Left, work.Left, Math.Max(work.Left, work.Right - Width)),
            Math.Clamp(Top, work.Top, Math.Max(work.Top, work.Bottom - Height)));
    }

    private void SaveSettings()
    {
        if (smokeTest) return;
        settings.X = Left; settings.Y = Top;
        settings.Save(settingsPath);
    }

    private object Metrics()
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        return new
        {
            elapsedSeconds = Math.Round(lifetime.Elapsed.TotalSeconds, 1),
            workingSetMiB = Math.Round(process.WorkingSet64 / 1048576.0, 2),
            privateMiB = Math.Round(process.PrivateMemorySize64 / 1048576.0, 2),
            cpuSeconds = Math.Round(process.TotalProcessorTime.TotalSeconds, 2),
            gdiHandles = NativeWindow.GetGuiResources(process.Handle, 0),
            userHandles = NativeWindow.GetGuiResources(process.Handle, 1),
            action = engine.Current.Id, suspended, activeFeatures = features.ActiveCount,
            customAsset, customImageCount = interactionImages.Count,
            mouseIdleEnabled, mouseIdleSeconds = Math.Round(pointerIdle.IdleFor.TotalSeconds, 1), mouseIdleTriggers,
            idleAppearance = idleAppearances.IsVariation ? "variation" : "primary",
            idleVariationAnimated = idleAppearances.IsAnimation,
            idleStaticSecondsRemaining = idleAppearances.IsVariation && !idleAppearances.IsAnimation
                ? Math.Max(0, Math.Round((idleAppearances.Expires - lifetime.Elapsed).TotalSeconds, 1)) : 0,
            idleAnimationFramesPlayed, idleAnimationExpectedFrames, idleAnimationsCompleted,
            textHotkeyReady, screenshotHotkeyReady,
            cachedDecoders = cache.Count, estimatedImageMiB = Math.Round(cache.EstimatedBytes / 1048576.0, 2),
            pulseCount, presentationCount
        };
    }

    private void WriteMetrics(string file) => File.WriteAllText(Path.Combine(dataFolder, file), JsonSerializer.Serialize(Metrics(), PetPack.JsonOptions));

    private void ShowStatus()
    {
        using var process = Process.GetCurrentProcess();
        AppDialog.Show($"猪猪正在{engine.Current.Name}。\n\n当前物理内存：{process.WorkingSet64 / 1048576.0:F1} MB\n图片缓存：{cache.Count} 个\n\nCtrl+Alt+Shift+T：划词翻译（{(textHotkeyReady ? "可用" : "被占用")}）\nCtrl+Shift+Alt+A：截图翻译（{(screenshotHotkeyReady ? "可用" : "被占用")}）", "运行状态", this);
    }

    private static Icon MakeTrayIcon()
    {
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pink = new SolidBrush(Color.FromArgb(255, 211, 185));
            using var snout = new SolidBrush(Color.FromArgb(255, 139, 160));
            g.FillEllipse(pink, 3, 6, 26, 23);
            g.FillPolygon(pink, [new Point(5, 11), new Point(4, 1), new Point(15, 8)]);
            g.FillPolygon(pink, [new Point(19, 8), new Point(29, 2), new Point(28, 14)]);
            g.FillEllipse(snout, 9, 17, 15, 9);
            g.FillEllipse(Brushes.Black, 9, 12, 3, 4); g.FillEllipse(Brushes.Black, 22, 12, 3, 4);
            g.FillEllipse(Brushes.Black, 13, 20, 2, 3); g.FillEllipse(Brushes.Black, 19, 20, 2, 3);
        }
        var handle = bitmap.GetHicon();
        try { using var original = Icon.FromHandle(handle); return (Icon)original.Clone(); }
        finally { NativeWindow.DestroyIcon(handle); }
    }

    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        if (IsHandleCreated && !disposed) BeginInvoke(() => { ClampToScreen(); Render(); });
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (IsHandleCreated && !disposed) BeginInvoke(() =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock) sessionLocked = true;
            if (e.Reason == SessionSwitchReason.SessionUnlock) sessionLocked = false;
            RefreshSuspension();
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            SaveSettings();
            WriteMetrics("last-session.json");
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            animationTimer.Stop(); animationTimer.Dispose();
            heartbeat.Stop(); heartbeat.Dispose();
            if (IsHandleCreated) NativeWindow.UnregisterTranslationHotkeys(Handle);
            features.Dispose(); cache.Dispose(); surface?.Dispose();
            tray.Visible = false; tray.Icon?.Dispose(); tray.Dispose();
            menu.Dispose(); captionFont.Dispose(); markFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
