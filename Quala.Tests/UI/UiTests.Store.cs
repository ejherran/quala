// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Quala.Core;
using Quala.Desktop;
using Xunit;

namespace Quala.Tests;

public partial class UiTests
{
    [AvaloniaFact]
    public async Task StorePracticeAndSettingsWorkWithoutAnAccount()
    {
        using var folder = new TestFolder();
        using var platform = new PracticeScreen { Store = true };
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"));
        try
        {
            home.Show();
            Assert.Equal("F7", Find<TextBlock>(home, "Hotkey").Text);
            home.Capture(false);
            var card = platform.Card!;
            var result = Find<StackPanel>(card, "Translated");
            for (int i = 0; !result.IsVisible && i < 1000; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(result.IsVisible);
            Assert.Equal("Encuentra la llave del castillo.", Find<TextBox>(card, "Spanish").Text);
            StoreScreenshot("01-traduccion", home, card);
            card.Close();
            Press(home, "ModePicker");
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "ProviderPicker").SelectedItem);
            StoreScreenshot("02-modo-local", home);
            Press(home, "AppearanceButton");
            var editor = Find<UserControl>(home, "Appearance");
            Assert.True(editor.IsEffectivelyVisible);
            StoreScreenshot("03-apariencia", home);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = true;
            editor.FindControl<ToggleSwitch>("SubtitleBackground")!.IsChecked = true;
            editor.FindControl<ListBox>("AppearanceSection")!.SelectedIndex = 1;
            StoreScreenshot("04-subtitulos", home);
            Press(home, "GeneralButton");
            Assert.True(Find<Border>(home, "StoreUpdates").IsEffectivelyVisible);
            StoreScreenshot("05-atajos", home);
        }
        finally { home.Close(); }
    }

    // Render the live controls on a virtual desktop. Only the bundled practice
    // image and temporary default settings are used, never the developer's screen.
    static void StoreScreenshot(string name, params Window[] windows)
    {
        var directory = Environment.GetEnvironmentVariable("QUALA_STORE_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory)) return;
        const int width = 1600, height = 1000, gap = 36;
        foreach (var window in windows)
        {
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
        }
        using var desktop = new RenderTargetBitmap(new PixelSize(width, height));
        using (var context = desktop.CreateDrawingContext())
        {
            var background = new LinearGradientBrush
            {
                StartPoint = RelativePoint.TopLeft, EndPoint = RelativePoint.BottomRight,
                GradientStops =
                {
                    new GradientStop(Color.Parse("#335975"), 0),
                    new GradientStop(Color.Parse("#525484"), 0.52),
                    new GradientStop(Color.Parse("#9E658F"), 1)
                }
            };
            context.FillRectangle(background, new Rect(0, 0, width, height));
            double total = windows.Sum(w => w.Bounds.Width);
            double spacing = (windows.Length - 1) * gap;
            var scale = Math.Min((width - spacing - 148) / total, (height - 96) / windows.Max(w => w.Bounds.Height));
            double x = Math.Round((width - spacing - total * scale) / 2);
            foreach (var window in windows)
            {
                var size = new PixelSize((int)Math.Ceiling(window.Bounds.Width * scale),
                                         (int)Math.Ceiling(window.Bounds.Height * scale));
                var rect = new Rect(x, Math.Floor((height - size.Height) / 2d), size.Width, size.Height);
                context.DrawRectangle(Brushes.Transparent, null, rect, 8, 8, BoxShadows.Parse("0 18 48 0 #660C102A"));
                using var image = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
                image.Render(window);
                context.DrawImage(image, new Rect(0, 0, size.Width, size.Height), rect);
                x += size.Width + gap;
            }
        }
        Directory.CreateDirectory(directory);
        desktop.Save(Path.Combine(directory, name + ".png"), new PngBitmapEncoderOptions());
    }
}
