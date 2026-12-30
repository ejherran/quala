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
    public void FloatingWindowRemembersAHeaderDragAfterRestart()
    {
        using var folder = new TestFolder();
        using var platform = new PracticeScreen();
        string path = Path.Combine(folder.Path, "settings.json");
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            home.Capture(false);
            var card = platform.Card!;
            Snapshot(card, "floating-loading");
            card.MouseDown(new Point(130, 24), Avalonia.Input.MouseButton.Left);
            card.Position = new PixelPoint(172, 96);
            card.MouseUp(new Point(130, 24), Avalonia.Input.MouseButton.Left);
            card.Close();
            home.Close();
            home = new MainWindow(platform, path);
            home.Show();
            home.Capture(false);
            Assert.Equal(new PixelPoint(172, 96), platform.Card!.Position);
            platform.Card.Close();
            var editor = OpenAppearance(home);
            editor.FindControl<ListBox>("Placement")!.SelectedIndex = 3;
            Press(home, "SaveAppearance");
            Press(home, "CancelButton");
            home.Capture(false);
            Assert.Equal(platform.Card.Screens.Primary!.WorkingArea.X + 8, platform.Card.Position.X);
            platform.Card.Close();
            OpenAppearance(home);
            editor.FindControl<ListBox>("Placement")!.SelectedIndex = 0;
            Press(home, "SaveAppearance");
            Press(home, "CancelButton");
            home.Capture(false);
            Assert.Equal(new PixelPoint(172, 96), platform.Card.Position);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void AppearanceProfilesPreserveLegacyStyleSwitchFromHomeAndRememberEachPosition()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var path = Path.Combine(folder.Path, "settings.json");
        var file = Path.Combine(folder.Path, "appearance.json");
        new Preferences(8, Secret: "saved-secret").Save(path);
        var provider = File.ReadAllText(path);
        File.WriteAllText(file, """{"Size":23,"Position":{"X":35,"Y":76},"Background":"#12483E"}""");
        var original = OverlayOptions.Load(file);
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            Assert.Equal("Predeterminado", Find<ComboBox>(home, "QuickProfile")?.SelectedItem);
            Press(home, "QuickAppearance");
            var editor = Find<UserControl>(home, "Appearance");
            Assert.True(editor.IsEffectivelyVisible);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = true;
            editor.FindControl<NumericUpDown>("TextSize")!.Value = 26;
            editor.FindControl<ComboBox>("SubtitleWeight")!.SelectedItem = FontWeight.Normal;
            Press(home, "NewProfile");
            Find<TextBox>(home, "ProfileName").Text = "  Cine  ";
            Snapshot(home, "profile-create");
            Press(home, "ConfirmProfile");
            Assert.Equal(original, OverlayOptions.Load(file));
            Press(home, "SaveAppearance");
            Assert.True(Find<StackPanel>(home, "Dashboard").IsEffectivelyVisible);
            var custom = original with { Subtitles = true, Size = 26, SubtitleWeight = FontWeight.Normal };
            Assert.Equal(custom, OverlayOptions.Load(file));
            var moved = custom with { Position = new(128, 212) };
            Assert.True(moved.TrySave(file));
            home.Close();
            home = new MainWindow(platform, path);
            home.Show();
            var picker = Find<ComboBox>(home, "QuickProfile");
            Assert.Equal("Cine", picker.SelectedItem);
            Assert.Equal(2, picker.ItemCount);
            Snapshot(home, "profile-home");
            picker.SelectedIndex = 0;
            Assert.Equal(original, OverlayOptions.Load(file));
            picker.SelectedIndex = 1;
            Assert.Equal(moved, OverlayOptions.Load(file));
            picker.SelectedIndex = 0;
            home.Close();
            home = new MainWindow(platform, path);
            home.Show();
            Assert.Equal("Predeterminado", Find<ComboBox>(home, "QuickProfile").SelectedItem);
            Assert.Equal(provider, File.ReadAllText(path));
            Assert.DoesNotContain("saved-secret", File.ReadAllText(file));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void AppearanceProfileSwitchSavesPendingDragAndUsesSelectedStyleOnNextCapture()
    {
        using var folder = new TestFolder();
        using var platform = new PracticeScreen();
        var file = Path.Combine(folder.Path, "appearance.json");
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"));
        try
        {
            home.Show();
            Press(home, "QuickAppearance");
            Press(home, "NewProfile");
            Find<TextBox>(home, "ProfileName").Text = "Lectura";
            Press(home, "ConfirmProfile");
            Find<UserControl>(home, "Appearance").FindControl<NumericUpDown>("TextSize")!.Value = 24;
            Press(home, "SaveAppearance");
            home.Capture(false);
            var card = platform.Card!;
            card.MouseDown(new Point(130, 24), Avalonia.Input.MouseButton.Left);
            card.Position = new PixelPoint(172, 96);
            card.MouseUp(new Point(130, 24), Avalonia.Input.MouseButton.Left);
            var picker = Find<ComboBox>(home, "QuickProfile");
            picker.SelectedIndex = 0;
            if (card.IsVisible) card.Close();
            Assert.Null(OverlayOptions.Load(file).Position);
            home.Capture(false);
            Assert.Equal(19, Find<TextBox>(platform.Card!, "Spanish").FontSize);
            platform.Card!.Close();
            picker.SelectedIndex = 1;
            home.Capture(false);
            Assert.Equal(24, Find<TextBox>(platform.Card!, "Spanish").FontSize);
            Assert.Equal(new PixelPoint(172, 96), platform.Card!.Position);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void AppearanceProfileResetOnlyAffectsSelectedStyleAndBrowsingPreservesMissingFonts()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var file = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(file, """
            {"Active":"Notas","Profiles":[
              {"Name":"Notas","Options":{"Size":25,"Font":"Unavailable test family"}},
              {"Name":"Cine","Options":{"Subtitles":true,"Size":29}}]}
            """);
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"));
        try
        {
            home.Show();
            Press(home, "QuickAppearance");
            Press(home, "NewProfile");
            home.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
            Assert.True(Find<ComboBox>(home, "ProfilePicker").IsEffectivelyVisible);
            Find<ComboBox>(home, "ProfilePicker").SelectedIndex = 1;
            Press(home, "ResetAppearance");
            Press(home, "SaveAppearance");
            Assert.Equal(new OverlayOptions(), OverlayOptions.Load(file));
            Find<ComboBox>(home, "QuickProfile").SelectedIndex = 0;
            Assert.Equal(new OverlayOptions(Size: 25, Font: "Unavailable test family"), OverlayOptions.Load(file));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void AppearanceProfileFailedSaveKeepsExistingSelectionAndInvalidFieldsBlockSwitch()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var file = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(file, """
            {"Active":"Cine","Profiles":[{"Name":"Libros","Options":{"Size":23}},{"Name":"Cine","Options":{}}]}
            """);
        var original = File.ReadAllText(file);
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"));
        try
        {
            home.Show();
            Directory.CreateDirectory(file + ".tmp");
            var picker = Find<ComboBox>(home, "QuickProfile");
            picker.SelectedIndex = 0;
            Assert.Equal("Cine", picker.SelectedItem);
            Assert.True(Find<TextBlock>(home, "QuickProfileError").IsEffectivelyVisible);
            Press(home, "QuickAppearance");
            var color = Find<UserControl>(home, "Appearance").FindControl<TextBox>("Hex")!;
            color.Text = "bad";
            var editing = Find<ComboBox>(home, "ProfilePicker");
            editing.SelectedIndex = 0;
            Assert.Equal("Cine", editing.SelectedItem);
            Assert.Equal("bad", color.Text);
            color.Text = "#EEBB88";
            editing.SelectedIndex = 0;
            Press(home, "SaveAppearance");
            Assert.True(Find<TextBlock>(home, "AppearanceError").IsEffectivelyVisible);
            Press(home, "CancelAppearance");
            Assert.Equal("Cine", picker.SelectedItem);
            Assert.Equal(original, File.ReadAllText(file));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void AppearanceProfileDraftsValidateNamesKeepEditsAndSupportCancelAndDelete()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var file = Path.Combine(folder.Path, "appearance.json");
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"));
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            var size = editor.FindControl<NumericUpDown>("TextSize")!;
            var picker = Find<ComboBox>(home, "ProfilePicker");
            Assert.NotNull(picker);
            Assert.False(Find<Button>(home, "DeleteProfile").IsEnabled);
            Press(home, "NewProfile");
            var name = Find<TextBox>(home, "ProfileName");
            foreach (var invalid in new[] { "   ", "  PREDETERMINADO " })
            {
                name.Text = invalid;
                Press(home, "ConfirmProfile");
                Assert.True(Find<TextBlock>(home, "ProfileError").IsEffectivelyVisible);
                Assert.Equal(1, picker.ItemCount);
            }
            name.Text = "Lectura";
            Press(home, "ConfirmProfile");
            size.Value = 25;
            picker.SelectedIndex = 0;
            Assert.Equal(19, size.Value);
            size.Value = 21;
            picker.SelectedIndex = 1;
            Assert.Equal(25, size.Value);
            Press(home, "RenameProfile");
            name.Text = "Lectura nocturna";
            Press(home, "ConfirmProfile");
            Assert.Equal("Lectura nocturna", picker.SelectedItem);
            Snapshot(home, "profiles");
            Press(home, "SaveAppearance");
            var saved = File.ReadAllText(file);
            Assert.Equal(25, OverlayOptions.Load(file).Size);
            Press(home, "AppearanceButton");
            Press(home, "DeleteProfile");
            Assert.Equal(2, picker.ItemCount);
            Press(home, "CancelProfile");
            Assert.Equal(2, picker.ItemCount);
            Press(home, "DeleteProfile");
            Press(home, "ConfirmProfile");
            Assert.Equal(21, size.Value);
            Assert.Equal(1, picker.ItemCount);
            Press(home, "CancelAppearance");
            Assert.Equal(saved, File.ReadAllText(file));
            Press(home, "AppearanceButton");
            Assert.Equal("Lectura nocturna", picker.SelectedItem);
            Press(home, "DeleteProfile");
            Press(home, "ConfirmProfile");
            Press(home, "SaveAppearance");
            Assert.Equal(21, OverlayOptions.Load(file).Size);
            Assert.Equal(1, Find<ComboBox>(home, "QuickProfile").ItemCount);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task AppearanceIsAppliedToCapturedTextAfterRestartWithoutChangingProvider()
    {
        using var folder = new TestFolder();
        string path = Path.Combine(folder.Path, "settings.json");
        var settings = new Preferences(8, Secret: "saved-secret");
        settings.Save(path);
        using var platform = new PracticeScreen();
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            Snapshot(home, "appearance");
            editor.FindControl<ListBox>("Placement")!.SelectedIndex = 2;
            editor.FindControl<ToggleSwitch>("ShowOriginal")!.IsChecked = false;
            editor.FindControl<TextBox>("Hex")!.Text = "#FAF6E8";
            editor.FindControl<Slider>("Transparency")!.Value = 30;
            var fonts = editor.FindControl<ComboBox>("Fonts")!;
            Assert.True(fonts.ItemCount > 1);
            fonts.SelectedItem = "Arial";
            if (fonts.SelectedIndex < 1) fonts.SelectedIndex = 1;
            string chosen = (string)fonts.SelectedItem!;
            editor.FindControl<NumericUpDown>("TextSize")!.Value = 27;
            Snapshot(home, "appearance-custom");
            Assert.False(editor.FindControl<TextBlock>("SampleEnglish")!.IsEffectivelyVisible);
            Assert.Equal(27, editor.FindControl<TextBlock>("SampleSpanish")!.FontSize);
            Press(home, "SaveAppearance");
            Assert.Equal(settings, Preferences.Load(path));
            home.Close();
            home = new MainWindow(platform, path);
            home.Show();
            home.Capture(false);
            var card = platform.Card!;
            for (int i = 0; i < 300 && !Find<StackPanel>(card,"Translated").IsVisible; i++)
                await Task.Delay(30, TestContext.Current.CancellationToken);
            Snapshot(card, "translation-only");
            var spanish = Find<TextBox>(card,"Spanish");
            Assert.True(spanish.IsEffectivelyVisible);
            Assert.Equal("Encuentra la llave del castillo.", spanish.Text);
            Assert.False(Find<TextBox>(card,"Original").IsEffectivelyVisible);
            Assert.Equal(27, spanish.FontSize);
            Assert.Equal(chosen, spanish.FontFamily.Name);
            var background = Assert.IsAssignableFrom<ISolidColorBrush>(Find<Border>(card, "Surface").Background);
            Assert.Equal(new Color(179,250,246,232), background.Color);
            Assert.Equal(1, card.Opacity);
            Assert.True(Assert.IsAssignableFrom<ISolidColorBrush>(spanish.Foreground).Color.R < 80);
            var work = card.Screens.Primary!.WorkingArea;
            Assert.Equal(work.Bottom - 8, card.Position.Y + (int)Math.Ceiling(card.Bounds.Height * card.DesktopScaling));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void AppearanceFitsWhenOpenedNearBottomAndResetRestoresDefaultFont()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"));
        try
        {
            home.Show();
            var work = home.Screens.Primary!.WorkingArea;
            home.Position = new(work.X + 20, work.Bottom - 490);
            var editor = OpenAppearance(home);
            var fonts = editor.FindControl<ComboBox>("Fonts")!;
            editor.FindControl<NumericUpDown>("TextSize")!.Value = 40;
            Snapshot(home, "appearance-large");
            var sample = editor.FindControl<Border>("Sample")!;
            Assert.True(sample.Bounds.Height >= sample.Child!.Bounds.Height + sample.Padding.Top + sample.Padding.Bottom);
            Assert.True(home.Position.Y + home.Bounds.Height * home.DesktopScaling <= work.Bottom);
            fonts.SelectedIndex = 1;
            Press(home, "ResetAppearance");
            Assert.Equal(0, fonts.SelectedIndex);
            Assert.Equal(19, editor.FindControl<TextBlock>("SampleSpanish")!.FontSize);
        }
        finally { home.Close(); }
    }
}
