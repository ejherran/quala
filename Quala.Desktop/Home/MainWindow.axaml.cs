// SPDX-License-Identifier: GPL-3.0-or-later
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Quala.Core;

namespace Quala.Desktop;

public partial class MainWindow : Window
{
    readonly DesktopPlatform platform;
    readonly Pipeline pipeline;
    readonly DispatcherTimer meterTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    readonly HashSet<Engine> readingUsage = [];
    long usageRevision;
    readonly CancellationToken lifetime;
    internal Task Shutdown { get; private set; } = Task.CompletedTask;
    readonly ProviderSession session;
    Preferences preferences => session.Current;
    readonly CaptureCoordinator capture;
    readonly ProfileSession profileSession;
    AppearanceProfiles profiles => profileSession.Saved;
    int shortcut;
    internal int RegisteredShortcut => shortcut;

    public MainWindow(DesktopPlatform platform, string? settingsFile = null, Pipeline? service = null,
                      GitHubUpdates? updates = null)
    {
        InitializeComponent();
        if (platform.IsMicrosoftStore)
        {
            settingsFile ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Quala.Store", "settings.json");
            GitHubSettings.IsVisible = false;
            StoreUpdates.IsVisible = true;
        }
        else this.updates = updates ?? new GitHubUpdates();
        var assembly = typeof(MainWindow).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? assembly.GetName().Version!.ToString(3);
        VersionLabel.Text = "v" + version.Split('+')[0];
        this.platform = platform;
        lifetime = this.UntilClosed();
        string folder = settingsFile == null ? Preferences.Folder : Path.GetDirectoryName(Path.GetFullPath(settingsFile))!;
        pipeline = service ?? new Pipeline(folder);
        var file = new PreferenceFile(settingsFile, platform.IsMicrosoftStore ? platform : null);
        session = new ProviderSession(file, platform, ProviderPolicy.Unavailable);
        capture = new CaptureCoordinator(
            () => Screens.All.Select(s => new CaptureDisplay(s.Bounds, s.Scaling)).ToArray(),
            platform, pipeline, CreateResult,
            message => { Open(); Hint.Text = message; }, lifetime);
        profileSession = new ProfileSession(Path.Combine(folder, "appearance.json"));
        FillPicker(QuickProfile, profiles);
        QuickProfile.SelectionChanged += SwitchProfile;
        ProfilePicker.SelectionChanged += PreviewProfile;
        KeyChoice.ItemsSource = Enumerable.Range(2, 10).Select(i => $"F{i}").ToArray();
        ConfigureProviders();
        ConfigureNavigation();
        meterTimer.Tick += (_, _) =>
        {
            // A slow disk read must not be invalidated by every timer tick.
            if (IsVisible && !readingUsage.Contains(session.Target.Mode)) RefreshUsage();
        };
        Activated += (_, _) => RefreshUsage();
        SizeChanged += (_, e) =>
        {
            if (!IsVisible || WindowState == WindowState.Minimized || Screens.ScreenFromWindow(this) is not { } screen) return;
            var work = screen.WorkingArea;
            int bottom = work.Bottom - (int)Math.Ceiling(e.NewSize.Height * DesktopScaling) - 8;
            int y = Math.Clamp(Position.Y, work.Y, Math.Max(work.Y, bottom));
            if (y != Position.Y) Position = new(Position.X, y);
        };
        Opened += OnOpened;
        Closed += OnClosed;
    }

    void OnOpened(object? sender, EventArgs e)
    {
        Opened -= OnOpened;
        if (Screens.ScreenFromWindow(this) is { } display)
            HomeScroll.MaxHeight = Math.Max(120, display.WorkingArea.Height / DesktopScaling - 78);
        platform.Prepare(this);
        platform.Attach(this, Capture);
        foreach (int n in new[] { preferences.Key, 7, 8, 9, 6, 5, 4, 3, 2, 10, 11 }.Distinct())
            if (platform.SetHotkey(n)) { shortcut = n; break; }
        Refresh();
        _ = PrepareModelsAsync(startup: true);
        if (updates != null && preferences.CheckUpdatesOnStartup) _ = CheckUpdatesAsync();
    }

    void AfterProviderChange(Engine? previous)
    {
        capture.Cancel();
        if (previous != session.Selected) _ = PrepareModelsAsync(startup: false);
    }

    async Task PrepareModelsAsync(bool startup)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            await pipeline.PrepareAsync(session.Selected, startup, lifetime).ConfigureAwait(false);
            platform.Diagnostics.Record(Stage.Preload, Outcome.Ok, start);
        }
        catch (OperationCanceledException) { }
        catch
        {
            // A capture retries the model and reports persistent errors.
            platform.Diagnostics.Record(Stage.Preload, Outcome.Failed, start);
        }
    }

    void OnClosed(object? sender, EventArgs e)
    {
        Shutdown = ShutdownAsync();
        OllamaFields.CloseEditor();
        StudioFields.CloseEditor();
        meterTimer.Stop();
        foreach (var fields in aiFields.Values) fields.ClearKey();
        capture.Cancel();
        if (!platform.SetHotkey(0)) platform.Diagnostics.Record(Stage.Native);
    }

    async Task ShutdownAsync()
    {
        try { await pipeline.DisposeAsync().ConfigureAwait(false); }
        catch { platform.Diagnostics.Record(Stage.Shutdown); }
    }

    internal void Open()
    {
        capture.Cancel();
        if (!IsVisible) Show();
        WindowState = WindowState.Normal;
        Activate();
        platform.Focus(this.TryGetPlatformHandle()?.Handle ?? 0);
    }
    void Minimize(object? sender, RoutedEventArgs e)
    {
        ShowDashboard();
        if (platform.MinimizeToTray) Hide();
        else WindowState = WindowState.Minimized;
    }
    void Exit(object? sender, RoutedEventArgs e) => Close();
    void SelectArea(object? sender, RoutedEventArgs e) => Capture(false);
    void Repeat(object? sender, RoutedEventArgs e) => Capture(true);
    void DragHeader(object? sender, PointerPressedEventArgs e)
    {
        if (!e.Handled && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape) return;
        if (capture.Busy) capture.Cancel(restore: true);
        else if (!Settings.IsVisible) return;
        else if (Legal.IsVisible) ShowSettings();
        else if (AppearancePage.IsVisible && ProfilePrompt.IsVisible) EndProfileAction();
        else if (AppearancePage.IsVisible) LeaveAppearance();
        else if (RemovalConfirmation.IsVisible) CloseRemoval();
        else if (Settings.IsVisible) ShowDashboard();
    }

    void Refresh()
    {
        RefreshQuickProviders();
        if (preferences.Engine.IsOnline()) meterTimer.Start(); else meterTimer.Stop();
        ShowUsageTarget();
        Hotkey.Text = shortcut > 0 ? $"F{shortcut}" : "Clic";
        RepeatKey.Text = shortcut > 0 ? $"Mayús + F{shortcut}" : "Clic";
        Hint.Text = shortcut == 0 ? platform.ShortcutHelp
            : shortcut != preferences.Key ? $"F{preferences.Key} no está disponible. Usa F{shortcut} para capturar."
            : $"Pulsa F{shortcut} y arrastra sobre la frase para probar.";
        Hint.Text = session.ActivationHint ?? (session.State switch
        {
            PreferenceState.RepairedShortcut => $"Se recuperaron los ajustes con el atajo {Hotkey.Text}. Puedes cambiarlo en General.",
            PreferenceState.Damaged => "Ajustes dañados. Se inició en modo local. Al guardar se conservará una copia del archivo original.",
            PreferenceState.Unavailable => "No se pudieron leer los ajustes. Cierra y vuelve a abrir Quala cuando el archivo esté disponible.",
            _ => Hint.Text
        });
    }

    void ShowUsageTarget()
    {
        var target = session.Target;
        ActiveModel.IsVisible = target.Mode.IsLocalServer();
        ActiveModel.Text = target.Model == null ? "" : $"Modelo local · {target.Model}";
        ToolTip.SetTip(ActiveModel, ActiveModel.Text);
        QuotaNotice.IsVisible = GoogleAction.IsVisible = UsageAlert.IsVisible = Meter.IsVisible = false;
        UsagePanel.IsVisible = target.Mode.IsOnline();
        UsageTitle.Text = UsagePanel.IsVisible ? UsageDisplay.TitleFor(target.Mode) : "";
        UsageText.Text = UsagePanel.IsVisible ? "Consultando consumo…" : "";
        QuotaText.Text = UsagePercent.Text = UsageAlert.Text = "";
        RefreshUsage();
    }

    void RefreshUsage()
    {
        if (lifetime.IsCancellationRequested) return;
        usageRevision++;
        var mode = session.Target.Mode;
        if (mode.IsOnline() && readingUsage.Add(mode))
            _ = ReadUsageAsync(mode, lifetime);
    }

    // Coalesce timer, activation and translation events per provider. Never queue
    // the new provider behind a slow read or publish a previous limit/credential.
    async Task ReadUsageAsync(Engine mode, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested && session.Target.Mode == mode)
            {
                long revision = usageRevision;
                var usage = await pipeline.ReadUsageAsync(mode, session.Target.Limit, token);
                if (token.IsCancellationRequested) return;
                if (revision != usageRevision) continue;
                if (usage == null) platform.Diagnostics.Record(Stage.Storage);
                ApplyUsage(new UsageDisplay(mode, usage, pipeline.GetPause(session.Target)));
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { readingUsage.Remove(mode); }
    }

    void ApplyUsage(UsageDisplay display)
    {
        meterTimer.Interval = display.RefreshAfter;
        QuotaNotice.IsVisible = display.Pause != null;
        QuotaText.Text = display.Pause ?? "";
        GoogleAction.IsVisible = display.ShowGoogle;
        if (display.ShowGoogle) GoogleAction.Source = ProviderPolicy.GoogleBadge;
        UsagePercent.Foreground = Meter.Foreground = Brush.Parse(display.Warning ? "#FFD38A" : "#70F1C2");
        Meter.IsVisible = display.Progress.HasValue;
        UsagePercent.Text = display.Percent;
        Meter.Value = display.Progress ?? 0;
        UsageText.Text = display.Summary;
        UsageAlert.Text = display.Alert;
        UsageAlert.IsVisible = display.Pause == null && display.Alert.Length > 0;
    }

    async void ClearCache(object? sender, RoutedEventArgs e)
    {
        ClearCacheButton.IsEnabled = false;
        try
        {
            await pipeline.ClearCacheAsync(lifetime);
            CacheInfo.Text = "Caché vacía. Se conserva el consumo.";
        }
        catch (OperationCanceledException) { }
        catch
        {
            platform.Diagnostics.Record(Stage.Storage);
            CacheInfo.Text = "No se pudo vaciar la caché.";
        }
        finally { ClearCacheButton.IsEnabled = true; }
    }

    void ToggleDiagnostics(object? sender, RoutedEventArgs e)
    {
        SetDiagnosticsVisible(!DiagnosticsText.IsVisible);
    }

    void SetDiagnosticsVisible(bool show)
    {
        DiagnosticsText.Text = show ? platform.Diagnostics.Report() : "";
        DiagnosticsText.IsVisible = show;
        ShowDiagnostics.Content = show ? "Ocultar" : "Ver registro";
        if (show)
            Dispatcher.UIThread.Post(() =>
            {
                if (DiagnosticsText.IsEffectivelyVisible) GeneralScroll.ScrollToEnd();
            }, DispatcherPriority.Loaded);
    }

    void ShowDocument(object? sender, RoutedEventArgs e)
    {
        string name = sender is Button { Tag: "LICENSE" } ? "LICENSE" : "PRIVACY.md";
        using var reader = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream(name)!);
        DocumentTitle.Text = name == "LICENSE" ? "GPL-3.0-or-later" : "Privacidad";
        string body = reader.ReadToEnd();
        DocumentText.Text = name == "LICENSE" ? body :
            string.Join("\n", body.Split('\n').Skip(2).Select(line =>
                line.StartsWith("## ", StringComparison.Ordinal) ? line[3..].ToUpperInvariant() : line));
        DocumentScroll.Offset = default;
        SettingsPages.IsVisible = false;
        Legal.IsVisible = true;
    }

    void HideDocument(object? sender, RoutedEventArgs e) => ShowSettings();
    void ShowSettings()
    {
        Legal.IsVisible = false;
        SettingsPages.IsVisible = true;
    }

    public async void Capture(bool repeat)
    {
        if (Settings.IsVisible || Legal.IsVisible) return;
        await capture.CaptureAsync(repeat);
    }

    ResultWindow CreateResult(PixelRect area)
    {
        RepeatButton.IsEnabled = true;
        var capturedProfiles = profiles;
        var card = new ResultWindow(area, session.Target, platform, pipeline, capturedProfiles.Current);
        card.MovedByUser += point =>
        {
            if (!profileSession.RememberPosition(capturedProfiles, point))
                Hint.Text = "La posición se conservará solo durante esta sesión.";
        };
        card.UsageChanged += RefreshUsage;
        return card;
    }
}
