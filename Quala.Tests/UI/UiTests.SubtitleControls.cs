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
    sealed class ExampleWindow : FakePlatform
    {
        public override PixelSize? SourceWindowSize(PixelPoint center) => new PixelSize(1000,700);
    }

    [AvaloniaFact]
    public async Task SubtitleBackdropHasItsOwnColorAndTransparencyAcrossRestarts()
    {
        using var folder = new TestFolder();
        using var platform = new PracticeScreen();
        string path = Path.Combine(folder.Path, "settings.json");
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            editor.FindControl<TextBox>("Hex")!.Text = "#FFEEDD";
            editor.FindControl<Slider>("Transparency")!.Value = 47;
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = true;
            editor.FindControl<ListBox>("AppearanceSection")!.SelectedIndex = 1;
            var backdrop = editor.FindControl<ToggleSwitch>("SubtitleBackground");
            Assert.NotNull(backdrop);
            Assert.False(backdrop.IsChecked);
            backdrop.IsChecked = true;
            var color = editor.FindControl<TextBox>("SubtitleBackgroundColor")!;
            var slider = editor.FindControl<Slider>("SubtitleTransparency")!;
            Assert.True(color.IsEffectivelyVisible && slider.IsEffectivelyVisible);
            color.Text = "oops";
            Press(home, "SaveAppearance");
            Assert.True(Find<TextBlock>(home,"AppearanceError").IsEffectivelyVisible);
            color.Text = "191C37";
            slider.Value = 25;
            editor.FindControl<NumericUpDown>("TextSize")!.Value = 28;
            editor.FindControl<ListBox>("Placement")!.SelectedIndex = 2;
            var expected = Color.FromArgb(191, 25, 28, 55);
            var sample = editor.FindControl<Border>("Sample")!;
            Assert.Equal(expected, Assert.IsAssignableFrom<ISolidColorBrush>(sample.Background).Color);
            Assert.Equal(1, sample.BorderThickness.Top);
            Press(home, "SaveAppearance");
            home.Close();
            home = new MainWindow(platform, path);
            home.Show();
            home.Capture(false);
            var card = platform.Card!;
            for (int i = 0; i < 300 && !Find<StackPanel>(card,"Translated").IsVisible; i++)
                await Task.Delay(30, TestContext.Current.CancellationToken);
            Snapshot(card, "subtitle-backdrop");
            var surface = Find<Border>(card, "Surface");
            Assert.Equal(expected, Assert.IsAssignableFrom<ISolidColorBrush>(surface.Background).Color);
            Assert.Equal(sample.BorderThickness, surface.BorderThickness);
            Assert.Equal(sample.CornerRadius, surface.CornerRadius);
            var pixels = RenderedPixels(card);
            Assert.Contains(pixels, c => c.Alpha == 191);
            Assert.Contains(SKColors.White, pixels);
            Assert.False(Find<Grid>(card,"Header").IsEffectivelyVisible);
            Assert.False(Find<TextBlock>(card,"SpanishLabel").IsEffectivelyVisible);
            card.MouseMove(card.Bounds.Center);
            Snapshot(card, "subtitle-backdrop-hover");
            Assert.True(Find<Button>(card,"DismissSubtitle").IsEffectivelyVisible);
            card.Close();
            editor = OpenAppearance(home);
            editor.FindControl<ListBox>("AppearanceSection")!.SelectedIndex = 1;
            Snapshot(home, "subtitle-background-settings");
            backdrop = editor.FindControl<ToggleSwitch>("SubtitleBackground")!;
            Assert.True(backdrop.IsChecked);
            backdrop.IsChecked = false;
            Assert.False(editor.FindControl<TextBox>("SubtitleBackgroundColor")!.IsEffectivelyVisible);
            Assert.Equal(0, editor.FindControl<Border>("Sample")!.BorderThickness.Top);
            Assert.Equal(0, Assert.IsAssignableFrom<ISolidColorBrush>(editor.FindControl<Border>("Sample")!.Background).Color.A);
            Press(home, "SaveAppearance");
            Press(home, "AppearanceButton");
            Assert.False(backdrop.IsChecked);
            backdrop.IsChecked = true;
            Assert.Equal("#191C37", editor.FindControl<TextBox>("SubtitleBackgroundColor")!.Text);
            Assert.Equal(25, editor.FindControl<Slider>("SubtitleTransparency")!.Value);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = false;
            Assert.Equal("#FFEEDD", editor.FindControl<TextBox>("Hex")!.Text);
            Assert.Equal(47, editor.FindControl<Slider>("Transparency")!.Value);
        }
        finally { home.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(OverlayPlacement.Floating)]
    [InlineData(OverlayPlacement.Top)]
    [InlineData(OverlayPlacement.Bottom)]
    [InlineData(OverlayPlacement.Left)]
    [InlineData(OverlayPlacement.Right)]
    public async Task SubtitleCloseAppearsOnHoverWithoutMovingOrCoveringTheText(OverlayPlacement placement)
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var http = new HttpClient(new ProviderStub(_ => ProviderStub.Translation("Mira hacia el horizonte.")));
        await using var pipe = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(35,60,290,80), Engine.MyMemory, "", platform, pipe,
            appearance: new(placement, Subtitles: true, Size: 25));
        try
        {
            card.Show();
            await card.Display("Look at the horizon.");
            Snapshot(card, "subtitle-idle");
            var close = card.FindControl<Button>("DismissSubtitle");
            Assert.NotNull(close);
            Assert.False(close.IsEffectivelyVisible);
            var subtitle = Find<Control>(card, "Subtitle");
            var surface = Find<Border>(card, "Surface");
            Assert.Equal(card.Bounds.Size, surface.Bounds.Size);
            Assert.Equal(0, surface.BorderThickness.Top);
            var before = subtitle.TranslatePoint(default, card)!.Value;
            var position = card.Position;
            card.MouseMove(card.Bounds.Center);
            Snapshot(card, "subtitle-hover-" + placement);
            Assert.True(close.IsEffectivelyVisible);
            Assert.Equal(before, subtitle.TranslatePoint(default, card)!.Value);
            Assert.Equal(position, card.Position);
            var buttonRect = new Rect(close.TranslatePoint(default, card)!.Value, close.Bounds.Size);
            Assert.InRange(buttonRect.Top, 0, 4);
            Assert.InRange(card.Bounds.Width - buttonRect.Right, 0, 4);
            Assert.False(buttonRect.Intersects(new Rect(before, subtitle.Bounds.Size)));
            card.MouseMove(new Point(-10, -10));
            Assert.False(close.IsEffectivelyVisible);
            card.MouseMove(card.Bounds.Center);
            card.MouseMove(buttonRect.Center);
            card.MouseDown(buttonRect.Center, Avalonia.Input.MouseButton.Left);
            card.MouseUp(buttonRect.Center, Avalonia.Input.MouseButton.Left);
            Assert.False(card.IsVisible);
        }
        finally { if (card.IsVisible) card.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RightClickOnlyDismissesSubtitles(bool subtitles)
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var http = new HttpClient(new ProviderStub(_ => ProviderStub.Translation("Hola")));
        await using var pipe = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(35,60,290,80), Engine.MyMemory, "", platform, pipe,
            appearance: new(Subtitles: subtitles));
        try
        {
            card.Show();
            await card.Display("Hello");
            using var frame = card.CaptureRenderedFrame();
            var text = Find<Control>(card, subtitles ? "Subtitle" : "Spanish");
            var point = text.TranslatePoint(new Point(text.Bounds.Width / 2, text.Bounds.Height / 2), card)!.Value;
            card.MouseDown(point, Avalonia.Input.MouseButton.Right);
            card.MouseUp(point, Avalonia.Input.MouseButton.Right);
            Assert.Equal(!subtitles, card.IsVisible);
        }
        finally { if (card.IsVisible) card.Close(); }
    }
}
