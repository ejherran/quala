// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Quala.Core;

namespace Quala.Desktop;

public partial class MainWindow
{
    const double HomeWidth = 496;
    static readonly Engine[] ProviderOrder = [Engine.Local, Engine.Ollama, Engine.LmStudio, Engine.GoogleCloud,
        Engine.MyMemory, Engine.Gemini, Engine.Groq, Engine.OpenRouter, Engine.OpenAI];
    PixelPoint homePosition;
    bool providersReady;
    Button? section, previousSection;

    void ConfigureNavigation()
    {
        KeyChoice.SelectionChanged += (_, _) =>
        {
            RepeatChoice.Text = $"Mayús + {KeyChoice.SelectedItem}";
            GeneralError.Text = "";
        };
        ProviderPicker.ItemTemplate = new FuncDataTemplate<Engine>((mode, _) =>
        {
            var detail = mode switch
            {
                Engine.Local => "Sin conexión",
                Engine.Ollama or Engine.LmStudio => "Servidor local",
                Engine.OpenAI => "API de pago",
                Engine.GoogleCloud => "Google Cloud",
                Engine.MyMemory => "Sin clave",
                _ => "IA en línea"
            };
            return new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 14,
                Children =
                {
                    new TextBlock { Text = mode.Name(), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = detail, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
                        Foreground = Brush.Parse(mode == Engine.OpenAI ? "#FFDA9A" : "#A6B7D0") }
                }
            };
        });
        ProviderPicker.ItemsSource = ProviderOrder;
        ProviderPicker.SelectionChanged += (_, _) =>
        {
            if (ProviderPicker.SelectedItem is Engine mode) ShowProvider(mode);
        };
        QuickProvider.ItemTemplate = new FuncDataTemplate<Engine>((mode, _) => new TextBlock
        {
            Text = mode == Engine.OpenAI ? "OpenAI · API de pago" : mode.Name(),
            FontWeight = FontWeight.SemiBold
        });
    }

    void RefreshQuickProviders()
    {
        var available = ProviderOrder.Where(session.CanActivate).ToArray();
        QuickProvider.SelectionChanged -= SwitchProvider;
        if (QuickProvider.ItemsSource is not Engine[] current || !current.SequenceEqual(available))
            QuickProvider.ItemsSource = available;
        QuickProvider.SelectedItem = preferences.Engine;
        QuickProvider.SelectionChanged += SwitchProvider;
        QuickProviderError.Text = "";
    }

    void SwitchProvider(object? sender, SelectionChangedEventArgs e)
    {
        if (QuickProvider.SelectedItem is not Engine mode || mode == preferences.Engine) return;
        var previous = session.Selected;
        try
        {
            if (!session.Switch(mode)) { RefreshQuickProviders(); return; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            QuickProvider.SelectedItem = preferences.Engine;
            QuickProviderError.Text = "No se pudo guardar el cambio. Sigue activo el traductor anterior.";
            platform.Diagnostics.Record(Stage.Storage);
            return;
        }
        AfterProviderChange(previous);
        Refresh();
    }

    void EditSettings(object? sender, RoutedEventArgs e)
    {
        OpenSettingsPanel();
        ShowSection(sender == ModePicker ? ProviderButton : GeneralButton);
    }

    void OpenSettingsPanel()
    {
        if (Settings.IsVisible) return;
        capture.Cancel();
        homePosition = Position;
        var area = Screens.ScreenFromWindow(this)?.WorkingArea;
        double availableWidth = Math.Max(1, (area?.Width ?? 1024) / DesktopScaling - 20);
        double availableHeight = Math.Max(1, (area?.Height ?? 768) / DesktopScaling - 80);
        SettingsBody.Width = Math.Clamp(availableWidth, 740, 840);
        SettingsBody.Height = Math.Clamp(availableHeight, 540, 686);
        var scale = Math.Min(1, Math.Min(availableHeight / SettingsBody.Height, availableWidth / SettingsBody.Width));
        Shell.Width = Math.Floor(SettingsBody.Width * scale) + 2;
        Settings.Height = Math.Floor(SettingsBody.Height * scale);
        if (area is { } work)
        {
            int dx = (int)((Shell.Width - HomeWidth) * DesktopScaling / 2);
            int dy = (int)((Settings.Height + 60 - Bounds.Height) * DesktopScaling / 2);
            Position = new PixelPoint(
                Math.Clamp(homePosition.X - dx, work.X, Math.Max(work.X, work.Right - (int)Math.Ceiling(Shell.Width * DesktopScaling))),
                Math.Clamp(homePosition.Y - dy, work.Y, Math.Max(work.Y, work.Bottom - (int)Math.Ceiling((Settings.Height + 60) * DesktopScaling))));
        }
        KeyChoice.SelectedIndex = (shortcut == 0 ? preferences.Key : shortcut) - 2;
        CheckOnStartup.IsChecked = preferences.CheckUpdatesOnStartup;
        GeneralError.Text = "";
        CacheInfo.Text = "Reutiliza frases repetidas. Al vaciarla se conservan los contadores.";
        Dashboard.IsVisible = HomeScroll.IsVisible = SettingsButton.IsVisible = false;
        Settings.IsVisible = true;
    }

    void Navigate(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && button != section) ShowSection(button);
    }

    void ShowSection(Button button)
    {
        SetDiagnosticsVisible(false);
        if (RemovalConfirmation.IsVisible) CloseRemoval();
        if (section != null && section != AppearanceButton) previousSection = section;
        section?.Classes.Remove("active");
        section = button;
        section.Classes.Add("active");
        GeneralPage.IsVisible = button == GeneralButton;
        ProviderPage.IsVisible = button == ProviderButton;
        AboutPage.IsVisible = button == AboutButton;
        AppearancePage.IsVisible = button == AppearanceButton;
        if (ProviderPage.IsVisible && !providersReady)
        {
            LoadProviders();
            providersReady = true;
        }
        if (AppearancePage.IsVisible && draft == null) BeginAppearance();
    }

    void SaveGeneral(object? sender, RoutedEventArgs e)
    {
        if (KeyChoice.SelectedIndex < 0) return;
        int key = KeyChoice.SelectedIndex + 2;
        bool changed = key != shortcut && !(shortcut == 0 && key == preferences.Key);
        if (changed && !platform.SetHotkey(key))
        {
            GeneralError.Text = $"No se pudo registrar F{key} y Mayús + F{key}.";
            return;
        }
        try
        {
            // Changing only the update preference must not make a fallback hotkey permanent.
            bool automatic = CheckOnStartup.IsChecked == true;
            int savedKey = !changed && automatic != preferences.CheckUpdatesOnStartup ? preferences.Key : key;
            session.SaveGeneral(savedKey, automatic);
            if (changed) shortcut = key;
            Refresh();
            ShowDashboard();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (changed) platform.SetHotkey(shortcut);
            GeneralError.Text = "No se pudieron guardar los ajustes.";
            platform.Diagnostics.Record(Stage.Storage);
        }
    }

    void ShowDashboard()
    {
        if (!Settings.IsVisible) return;
        SetDiagnosticsVisible(false);
        section?.Classes.Remove("active");
        section = previousSection = null;
        draft = null;
        providersReady = false;
        CloseRemoval();
        OllamaFields.CloseEditor();
        StudioFields.CloseEditor();
        ShowSettings();
        ApiKey.Text = "";
        MemoryEmail.Text = "";
        foreach (var editor in aiFields.Values) editor.ClearKey();
        Settings.IsVisible = false;
        Shell.Width = HomeWidth;
        Dashboard.IsVisible = HomeScroll.IsVisible = SettingsButton.IsVisible = true;
        Position = homePosition;
    }
}
