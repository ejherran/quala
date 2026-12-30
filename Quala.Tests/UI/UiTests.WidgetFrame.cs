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
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WidgetFramePersistsAndMatchesPreviewIncludingScrollThumb(bool subtitles)
    {
        using var folder = new TestFolder();
        using var platform = new ExampleWindow();
        var path = Path.Combine(folder.Path, "settings.json");
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = subtitles;
            editor.FindControl<ToggleSwitch>("SubtitleBackground")!.IsChecked = true;
            var tabs = editor.FindControl<ListBox>("AppearanceSection")!;
            Assert.Equal(4, tabs.ItemCount);
            tabs.SelectedIndex = 3;
            var name = subtitles ? "SubtitleFrame" : "CardFrame";
            var panel = editor.FindControl<UserControl>(name)!;
            Assert.True(panel.IsEffectivelyVisible);
            panel.FindControl<NumericUpDown>("PadLeft")!.Value = 16;
            panel.FindControl<NumericUpDown>("PadTop")!.Value = 11;
            panel.FindControl<NumericUpDown>("PadRight")!.Value = 26;
            panel.FindControl<NumericUpDown>("PadBottom")!.Value = 13;
            panel.FindControl<Slider>("EdgeWidth")!.Value = 3;
            panel.FindControl<Slider>("Rounding")!.Value = 16;
            panel.FindControl<TextBox>("EdgeColor")!.Text = "bad";
            tabs.SelectedIndex = 0;
            Press(home, "SaveAppearance");
            Assert.Equal(3, tabs.SelectedIndex);
            Assert.True(Find<TextBlock>(home, "AppearanceError").IsEffectivelyVisible);
            panel.FindControl<TextBox>("EdgeColor")!.Text = "#82B5FF";
            panel.FindControl<TextBox>("ScrollColor")!.Text = "#FFB879";
            var sample = editor.FindControl<Border>("Sample")!;
            void CheckFrame(Border surface)
            {
                Assert.Equal(new Thickness(16,11,26,13), surface.Padding);
                Assert.Equal(new Thickness(3), surface.BorderThickness);
                Assert.Equal(new CornerRadius(16), surface.CornerRadius);
                Assert.Equal(Color.Parse("#82B5FF"), Assert.IsAssignableFrom<ISolidColorBrush>(surface.BorderBrush).Color);
            }
            CheckFrame(sample);
            using var preview = home.CaptureRenderedFrame();
            var demo = editor.FindControl<ScrollViewer>("SampleScroll")!;
            var thumb = demo.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().Single(t => t.IsEffectivelyVisible);
            Assert.Contains(thumb.GetVisualDescendants().OfType<Border>(), b =>
                b.Background is ISolidColorBrush brush && brush.Color == Color.Parse("#FFB879"));
            if (subtitles) Assert.Equal(0, demo.Viewport.Height % SubtitleText.LineHeightFor(new()));
            Press(home, "SaveAppearance");
            home.Close();
            home = new MainWindow(platform, path);
            home.Show();
            editor = OpenAppearance(home);
            editor.FindControl<ListBox>("AppearanceSection")!.SelectedIndex = 3;
            Snapshot(home, subtitles ? "frame-subtitles" : "frame-card");
            CheckFrame(editor.FindControl<Border>("Sample")!);
            var other = editor.FindControl<UserControl>(subtitles ? "CardFrame" : "SubtitleFrame")!;
            Assert.NotEqual(3, other.FindControl<Slider>("EdgeWidth")!.Value);
            Assert.Equal("#FFB879", editor.FindControl<UserControl>(name)!.FindControl<TextBox>("ScrollColor")!.Text);
            Press(home, "ResetAppearance");
            Assert.Equal(subtitles ? 0 : 1, editor.FindControl<UserControl>(name)!.FindControl<Slider>("EdgeWidth")!.Value);
            Press(home, "CancelAppearance");
            var style = OverlayOptions.Load(Path.Combine(folder.Path, "appearance.json"));
            using var http = new HttpClient(new ProviderStub(_ => ProviderStub.Translation(
                string.Join(" ", Enumerable.Repeat("El equipo revisa las solicitudes pendientes y organiza el trabajo de la semana.", 8)))));
            await using var pipe = new Pipeline(folder.Path, http);
            var card = new ResultWindow(new(10,20,290,42), Engine.MyMemory, "", platform, pipe,
                appearance: style with { MaxHeightPercent = 26 });
            try
            {
                card.Show();
                await card.Display("The team reviews pending requests.");
                card.MouseMove(card.Bounds.Center);
                Snapshot(card, subtitles ? "widget-subtitles" : "widget-card");
                CheckFrame(Find<Border>(card, "Surface"));
                Assert.True(card.Bounds.Height <= 182);
                Assert.Contains(new SKColor(255,184,121), RenderedPixels(card));
                var scroll = Find<ScrollViewer>(card, "Scroll");
                Assert.True(scroll.ScrollBarMaximum.Y > 0);
                scroll.ScrollToEnd();
                using var frame = card.CaptureRenderedFrame();
                Assert.Equal(scroll.ScrollBarMaximum.Y, scroll.Offset.Y, 1);
            }
            finally { card.Close(); }
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task WidgetFrameHandlesZeroMarginsAndLargeCornersWithoutClippingTheCloseButton()
    {
        using var folder = new TestFolder();
        using var platform = new ExampleWindow();
        using var http = new HttpClient(new SimulatedGoogle());
        await using var pipe = new Pipeline(folder.Path, http);
        foreach (var edge in new[] { new OverlayFrame(0,0,0,0,0,0), new OverlayFrame(0,0,0,0,8,32,"#FFB879"),
                                    new OverlayFrame(48,48,48,48,8,32,"#82B5FF") })
        {
            var style = new OverlayOptions(Subtitles: true, SubtitleBackground: true, SubtitleTransparency: 0,
                SubtitleFrame: edge, MaxWidthPercent: 10, MaxHeightPercent: 10);
            var card = new ResultWindow(new(50,50,100,50), Engine.GoogleCloud, "sample", platform, pipe, appearance: style);
            try
            {
                card.Show();
                await card.Display("A very long phrase that needs more than one line to fit in this small window.");
                card.MouseMove(card.Bounds.Center);
                Snapshot(card, $"widget-edge-{edge.Left}-{edge.Radius}");
                var surface = Find<Border>(card, "Surface");
                Assert.Equal(new Thickness(edge.BorderWidth), surface.BorderThickness);
                Assert.Equal(new CornerRadius(edge.Radius), surface.CornerRadius);
                var scroll = Find<ScrollViewer>(card, "Scroll");
                Assert.True(scroll.Viewport.Height >= SubtitleText.LineHeightFor(style));
                Assert.True(scroll.ScrollBarMaximum.Y > 0);
                var thumb = scroll.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>()
                    .Single(t => t.IsEffectivelyVisible);
                Assert.True(thumb.Bounds.Height < scroll.Viewport.Height - 8);
                var badge = Find<Image>(card, "GoogleAttribution");
                Assert.Equal(122, badge.Bounds.Width);
                var close = Find<Button>(card, "DismissSubtitle");
                var rect = new Rect(close.TranslatePoint(default, card)!.Value, close.Bounds.Size);
                Assert.False(rect.Intersects(new Rect(scroll.TranslatePoint(default, card)!.Value, scroll.Bounds.Size)));
                card.MouseMove(rect.Center);
                card.MouseDown(rect.Center, Avalonia.Input.MouseButton.Left);
                card.MouseUp(rect.Center, Avalonia.Input.MouseButton.Left);
                Assert.False(card.IsVisible);
            }
            finally { if (card.IsVisible) card.Close(); }
        }
    }

    [AvaloniaFact]
    public void AppearanceSavesWindowPercentagesAndRestoresThemWithoutChangingTheStyle()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var path = Path.Combine(folder.Path, "settings.json");
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = true;
            var section = editor.FindControl<ListBox>("AppearanceSection");
            Assert.NotNull(section);
            section.SelectedIndex = 2;
            var width = editor.FindControl<Slider>("MaxWidthPercent")!;
            var height = editor.FindControl<Slider>("MaxHeightPercent")!;
            Assert.True(width.IsEffectivelyVisible && height.IsEffectivelyVisible);
            width.Value = 55;
            height.Value = 30;
            editor.FindControl<ListBox>("Placement")!.SelectedIndex = 2;
            Snapshot(home, "appearance-limits");
            Press(home,"SaveAppearance");
            home.Close();

            home = new MainWindow(platform, path);
            home.Show();
            editor = OpenAppearance(home);
            Assert.True(editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked);
            editor.FindControl<ListBox>("AppearanceSection")!.SelectedIndex = 2;
            Assert.Equal(55, editor.FindControl<Slider>("MaxWidthPercent")!.Value);
            Assert.Equal(30, editor.FindControl<Slider>("MaxHeightPercent")!.Value);
            Assert.Equal(2, editor.FindControl<ListBox>("Placement")!.SelectedIndex);
        }
        finally { home.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OverlayLimitsIncludeAllControlsAndTheScrollbarDragsToTheEnd(bool subtitles)
    {
        using var folder = new TestFolder();
        string path = Path.Combine(folder.Path,"appearance.json");
        File.WriteAllText(path, """
            {"MaxWidthPercent":50,"MaxHeightPercent":35,"Placement":2,"SubtitleBackground":true,
             "SubtitleBackgroundColor":"#12483E","SubtitleTransparency":12,"Size":19}
            """);
        using var platform = new ExampleWindow();
        bool shortText = false;
        using var client = new HttpClient(new ProviderStub(_ => ProviderStub.Translation(shortText ? "Listo." :
            string.Join(" ", Enumerable.Repeat("La sesión comienza con cuatro citas que el instructor recopila de equipos de ingeniería. " +
                "Cada equipo busca una forma de compartir la información y mantenerla al día.", 5)) + " Fin del documento.")));
        await using var pipeline = new Pipeline(folder.Path,client);
        var card = new ResultWindow(new(110,120,240,65),Engine.MyMemory,"",platform,pipeline,
            appearance: OverlayOptions.Load(path) with { Subtitles = subtitles });
        try
        {
            card.Show();
            await card.Display("The session starts with four quotes from engineers.");
            Snapshot(card, subtitles ? "subtitle-scroll" : "card-scroll");
            var scroll = Find<ScrollViewer>(card, "Scroll");
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            var bar = Assert.Single(scroll.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>(),
                b => b.IsEffectivelyVisible && b.Orientation == Avalonia.Layout.Orientation.Vertical);
            Assert.True(bar.Bounds.Width >= 10);
            Assert.False(scroll.AllowAutoHide);
            Assert.InRange(card.Bounds.Width, 400, 500);
            Assert.InRange(card.Bounds.Height, 180, 245);
            Assert.Equal(card.Screens.Primary!.WorkingArea.Bottom - 8, card.Position.Y + (int)Math.Ceiling(card.Bounds.Height));
            var thumb = bar.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().Single(t => t.IsEffectivelyVisible);
            var start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2),card)!.Value;
            var end = bar.TranslatePoint(new Point(bar.Bounds.Width / 2, bar.Bounds.Height - 1),card)!.Value;
            var position = card.Position;
            card.MouseMove(start);
            card.MouseDown(start, Avalonia.Input.MouseButton.Left);
            card.MouseMove(end, Avalonia.Input.RawInputModifiers.LeftMouseButton);
            card.MouseUp(end, Avalonia.Input.MouseButton.Left);
            Snapshot(card, subtitles ? "subtitle-end" : "card-end");
            Assert.InRange(scroll.Offset.Y, scroll.ScrollBarMaximum.Y - 1, scroll.ScrollBarMaximum.Y);
            Assert.Equal(position, card.Position);
            await card.Display("A second request.");
            using var frame = card.CaptureRenderedFrame();
            Assert.Equal(0, scroll.Offset.Y);
            card.MouseWheel(card.Bounds.Center, new Vector(0, -1));
            using var wheeled = card.CaptureRenderedFrame();
            Assert.True(scroll.Offset.Y > 0);
            Assert.Equal(scroll.Offset.Y, bar.Value, 1);
            double afterWheel = scroll.Offset.Y;
            var track = bar.TranslatePoint(new Point(bar.Bounds.Width / 2, bar.Bounds.Height - 13),card)!.Value;
            card.MouseMove(track);
            card.MouseDown(track, Avalonia.Input.MouseButton.Left);
            card.MouseUp(track, Avalonia.Input.MouseButton.Left);
            using var paged = card.CaptureRenderedFrame();
            Assert.True(scroll.Offset.Y > afterWheel);
            shortText = true;
            await card.Display("Ready.");
            using var compact = card.CaptureRenderedFrame();
            Assert.False(bar.IsEffectivelyVisible);
            Assert.Equal(0, scroll.Offset.Y);
            if (subtitles) Assert.True(card.Bounds.Width < 200);
        }
        finally { card.Close(); }
    }
}
