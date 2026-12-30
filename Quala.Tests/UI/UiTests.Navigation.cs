// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Quala.Core;
using Quala.Desktop;
using Geometry = Quala.Desktop.Geometry;
using SkiaSharp;
using Xunit;

namespace Quala.Tests;

public partial class UiTests
{
    [AvaloniaFact]
    public void UpgradeStaysOfflineUntilConfirmedAndDocumentsAreLocal()
    {
        using var folder = new TestFolder();
        using var vault = new FakeVault();
        string path = Path.Combine(folder.Path, "settings.json");
        var original = new Preferences(8, Engine.OpenRouter, OpenRouter: new(vault.Protect("router-key"), 42),
            AcceptedTerms: "1/OpenRouter/openrouter/free");
        original.Save(path);
        using var stub = new ProviderStub(_ => throw new InvalidOperationException());
        using var http = new HttpClient(stub);
        var home = new MainWindow(vault, path, new Pipeline(folder.Path, http));
        try
        {
            home.Show();
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            Assert.Contains("OpenRouter", Find<TextBlock>(home, "Hint").Text);
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.OpenRouter);
            var editor = Find<AiEditor>(home, "RouterFields");
            Assert.Equal("router-key", editor.FindControl<TextBox>("Secret")!.Text);
            Assert.Equal("42", editor.FindControl<TextBox>("DailyLimit")!.Text);
            editor.FindControl<Button>("QuotaButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("acepta", editor.FindControl<TextBlock>("QuotaResult")!.Text);
            Assert.Equal(0, stub.Calls);
            Assert.False(Find<CheckBox>(home, "Consent").IsChecked);
            Assert.Equal("openrouter.ai", Find<HyperlinkButton>(home, "ServiceTerms").NavigateUri!.Host);
            Press(home, "PrivacyButton");
            Assert.Equal("Privacidad", Find<TextBlock>(home, "DocumentTitle").Text);
            Assert.Contains("CAPTURA Y RECONOCIMIENTO", Find<SelectableTextBlock>(home, "DocumentText").Text);
            Snapshot(home, "privacy");
            Press(home, "BackToSettings");
            Press(home, "LicenseButton");
            Assert.Contains("GNU GENERAL PUBLIC LICENSE", Find<SelectableTextBlock>(home, "DocumentText").Text);
            Press(home, "BackToSettings");
            Accept(home);
            ChooseProvider(home, Engine.Groq);
            Assert.False(Find<CheckBox>(home, "Consent").IsChecked);
            Press(home, "CancelButton");
            Assert.Equal(original, Preferences.Load(path));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void SettingsNavigationSeparatesShortcutsFromUnfinishedProviderAndKeepsHomeCompact()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        string file = Path.Combine(folder.Path, "settings.json");
        var saved = Confirmed(new Preferences(8, Engine.GoogleCloud, Secret: "protected"));
        saved.Save(file);
        var home = new MainWindow(platform, file);
        try
        {
            home.Show();
            Snapshot(home, "home-compact");
            var compact = home.Bounds.Width;
            Assert.NotNull(home.FindControl<Button>("SettingsButton"));
            Press(home, "SettingsButton");
            Snapshot(home, "general");
            Assert.True(home.Bounds.Width > compact);
            Assert.True(Find<ComboBox>(home,"KeyChoice").IsEffectivelyVisible);
            Assert.False(Find<ComboBox>(home,"ProviderPicker").IsEffectivelyVisible);
            Press(home, "ProviderButton");
            Assert.False(Find<Button>(home,"ClearCacheButton").IsEffectivelyVisible);
            var provider = Find<ComboBox>(home, "ProviderPicker");
            Assert.Equal(Enum.GetValues<Engine>().Length, provider.ItemCount);
            provider.SelectedItem = Engine.OpenAI;
            Assert.True(Find<AiEditor>(home,"OpenAIFields").IsEffectivelyVisible);
            Press(home, "AboutButton");
            Snapshot(home, "about");
            Assert.True(Find<Button>(home,"LocalPrivacy").IsEffectivelyVisible);
            Press(home, "LicenseButton");
            Press(home, "BackToSettings");
            Assert.True(Find<Button>(home,"LicenseButton").IsEffectivelyVisible);
            Press(home, "GeneralButton");
            Find<ComboBox>(home, "KeyChoice").SelectedItem = "F7";
            Press(home, "SaveGeneralButton");
            Assert.True(Find<TextBlock>(home,"GeneralError").IsEffectivelyVisible);
            Assert.Equal(saved, Preferences.Load(file));
            Find<ComboBox>(home, "KeyChoice").SelectedItem = "F9";
            Press(home, "SaveGeneralButton");
            Snapshot(home, "home-after-settings");
            Assert.Equal(compact, home.Bounds.Width);
            Assert.Equal(saved with { Key = 9 }, Preferences.Load(file));
            Assert.Equal("F9", Find<TextBlock>(home, "Hotkey").Text);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void SettingsNavigationFitsShortWorkAreasWithLongNamesAndLargeSubtitles()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"));
        try
        {
            home.Show();
            Press(home, "QuickAppearance");
            Find<Grid>(home, "SettingsBody").Width = 740;
            Find<Grid>(home, "SettingsBody").Height = Find<Viewbox>(home, "Settings").Height = 540;
            Find<Border>(home, "Shell").Width = 742;
            Press(home, "NewProfile");
            Find<TextBox>(home, "ProfileName").Text = "Presentaciones en pantalla compartida";
            Press(home, "ConfirmProfile");
            var editor = Find<UserControl>(home, "Appearance");
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = true;
            editor.FindControl<NumericUpDown>("TextSize")!.Value = 40;
            editor.FindControl<Slider>("LineSpacing")!.Value = 220;
            var scroll = editor.FindControl<ScrollViewer>("StyleScroll")!;
            Snapshot(home, "settings-small");
            Assert.True(scroll.Viewport.Height >= 70);
            var footer = Find<Border>(home, "AppearanceActions");
            var pending = Find<TextBlock>(home, "ProfileNotice");
            Assert.True(pending.IsEffectivelyVisible);
            Assert.True(pending.TranslatePoint(default, footer)!.Value.Y >= 0);
            var tabs = editor.FindControl<ListBox>("AppearanceSection")!;
            for (int i = 0; i < tabs.ItemCount; ++i)
            {
                tabs.SelectedIndex = i;
                using var render = home.CaptureRenderedFrame();
                Assert.True(scroll.Viewport.Height >= 70);
                Assert.Equal(0, scroll.ScrollBarMaximum.X);
                Assert.True(footer.TranslatePoint(default, home)!.Value.Y + footer.Bounds.Height <= home.Bounds.Height);
            }
            Press(home, "CancelAppearance");
            Assert.False(File.Exists(Path.Combine(folder.Path, "appearance.json")));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void AppearanceWorkspacePinsPreviewNavigationAndActionsWhileScrollingAndKeepsDraft()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"));
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = true;
            editor.FindControl<ToggleSwitch>("SubtitleBackground")!.IsChecked = true;
            Assert.True(editor.FindControl<ComboBox>("Fonts")!.IsEffectivelyVisible);
            Assert.False(editor.FindControl<TextBox>("TextColor")!.IsEffectivelyVisible);
            editor.FindControl<ListBox>("AppearanceSection")!.SelectedIndex = 1;
            Assert.True(editor.FindControl<TextBox>("TextColor")!.IsEffectivelyVisible);
            Assert.False(editor.FindControl<ComboBox>("Fonts")!.IsEffectivelyVisible);
            Find<Grid>(home, "SettingsBody").Height = Find<Viewbox>(home, "Settings").Height = 540;
            var scroll = editor.FindControl<ScrollViewer>("StyleScroll");
            Assert.NotNull(scroll);
            Snapshot(home, "appearance-pinned");
            Assert.True(home.Bounds.Width > 700);
            var sample = editor.FindControl<Border>("Sample")!;
            var preview = sample.TranslatePoint(default, home);
            var save = Find<Button>(home, "SaveAppearance");
            var button = save.TranslatePoint(default, home);
            Assert.True(scroll.ScrollBarMaximum.Y > 0);
            Assert.Contains(scroll.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>(),
                thumb => thumb.IsEffectivelyVisible && thumb.Bounds.Height > 0);
            scroll.ScrollToEnd();
            Snapshot(home, "appearance-bottom");
            Assert.True(scroll.Offset.Y > 0);
            Assert.Equal(preview, sample.TranslatePoint(default, home));
            Assert.Equal(button, save.TranslatePoint(default, home));
            Assert.True(button!.Value.Y + save.Bounds.Height <= home.Bounds.Height);
            Press(home, "GeneralButton");
            Press(home, "AppearanceButton");
            Assert.True(editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked);
            Press(home, "CancelAppearance");
            Press(home, "AppearanceButton");
            Assert.False(editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void ShortcutFallbackAndSettings()
    {
        var folder = Directory.CreateTempSubdirectory();
        string path = Path.Combine(folder.FullName, "settings.json");
        using var platform = new FakePlatform();
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            Assert.Equal(8, platform.Key);
            Assert.Equal("F8", Find<TextBlock>(home,"Hotkey").Text);
            var version = Find<TextBlock>(home, "VersionLabel");
            Assert.Equal("v" + typeof(MainWindow).Assembly.GetName().Version!.ToString(3), version.Text);
            Assert.True(version.IsEffectivelyVisible);
            Snapshot(home, "home");
            Press(home,"ModePicker");
            Assert.True(version.IsEffectivelyVisible);
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "ProviderPicker").SelectedItem);
            Assert.False(Find<StackPanel>(home,"ApiFields").IsVisible);
            ChooseProvider(home, Engine.GoogleCloud);
            Assert.True(Find<StackPanel>(home,"ApiFields").IsVisible);
            Press(home,"SaveButton");
            Assert.False(File.Exists(path));
            Find<TextBox>(home,"ApiKey").Text = "sample-token";
            Assert.Equal("450.000", Find<TextBox>(home,"LimitInput").Text);
            Assert.Contains("360.000", Find<TextBlock>(home,"LimitHelp").Text);
            Snapshot(home,"settings");
            foreach (string value in new[] { "0", "-2", "4.50", "45000000000", "" })
            {
                Find<TextBox>(home,"LimitInput").Text = value;
                Press(home,"SaveButton");
                Assert.False(File.Exists(path));
            }
            Find<TextBox>(home,"LimitInput").Text = "10.000";
            Assert.Contains("8.000", Find<TextBlock>(home,"LimitHelp").Text);
            Press(home,"SaveButton");
            Assert.False(File.Exists(path));
            Assert.Contains("condiciones", Find<TextBlock>(home, "SettingsError").Text);
            Accept(home);
            Press(home,"SaveButton");
            Assert.DoesNotContain("sample-token", File.ReadAllText(path));
            Assert.Equal(Engine.GoogleCloud, Preferences.Load(path).Engine);
            Assert.Equal(10000, Preferences.Load(path).MonthlyLimit);
            Assert.True(Find<Border>(home,"UsagePanel").IsVisible);
        }
        finally
        {
            home.Close();
            File.Delete(path);
            folder.Delete();
        }
        Assert.Equal(0, platform.Key);
    }
}
