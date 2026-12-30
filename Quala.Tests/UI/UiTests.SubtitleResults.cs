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
    public async Task FloatingSubtitleWrapsAndDragsWithoutAHeaderAndClosesWithEscape()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var http = new HttpClient(new ProviderStub(_ => ProviderStub.Translation(
            "¿Encontraste la llave? La puerta está al otro lado del jardín, justo detrás del árbol.")));
        await using var pipe = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(100,100,200,60), Engine.MyMemory, "", platform, pipe,
            appearance: new(Subtitles: true, Size: 38, OutlineWidth: 4));
        PixelPoint? saved = null;
        card.MovedByUser += point => saved = point;
        try
        {
            card.Show();
            await card.Display("Did you find the key?");
            Snapshot(card, "subtitle-long");
            var subtitle = Find<Control>(card, "Subtitle");
            Assert.True(subtitle.Bounds.Height > 90);
            var point = new Point(card.Bounds.Width / 2, 26);
            card.MouseDown(point, Avalonia.Input.MouseButton.Left);
            card.Position = new(85, 72);
            card.MouseUp(point, Avalonia.Input.MouseButton.Left);
            card.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
            Assert.False(card.IsVisible);
            Assert.Equal(new PixelPoint(85,72), saved);
        }
        finally { if (card.IsVisible) card.Close(); }
    }

    [AvaloniaFact]
    public async Task SubtitleOnlyShowsAnErrorWhenNeededAndClearsItAfterLocalRetry()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        await using var pipe = new Pipeline(folder.Path);
        var card = new ResultWindow(new(10,20,290,42), Engine.GoogleCloud, "", platform, pipe,
            appearance: new(Subtitles: true));
        try
        {
            card.Show();
            var status = Find<TextBlock>(card,"Status");
            Assert.False(status.IsEffectivelyVisible);
            await card.Display("NEW GAME");
            Assert.True(status.IsEffectivelyVisible);
            Assert.True(Find<Button>(card,"LocalButton").IsEffectivelyVisible);
            Press(card,"LocalButton");
            for (int i = 0; i < 200 && !Find<StackPanel>(card,"Translated").IsVisible; i++)
                await Task.Delay(30, TestContext.Current.CancellationToken);
            Snapshot(card, "subtitle-retry");
            Assert.False(status.IsEffectivelyVisible);
            Assert.False(Find<Button>(card,"LocalButton").IsEffectivelyVisible);
            Assert.Equal("Nueva partida", Avalonia.Automation.AutomationProperties.GetName(Find<Control>(card, "Subtitle")));
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public async Task GoogleSubtitleUsesTheFullSurfaceAndKeepsItsCompactBadgeVisibleDuringScroll()
    {
        using var folder = new TestFolder();
        using var platform = new ExampleWindow();
        const string quote = "Cada mañana, el equipo revisa las solicitudes pendientes y acuerda cómo organizar el trabajo.";
        string translatedText = quote + "\nTodos tienen la información al día.";
        using var http = new HttpClient(new ProviderStub(_ => new(System.Net.HttpStatusCode.OK)
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { data = new { translations = new[] { new { translatedText } } } })
        }));
        await using var pipe = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(30,25,200,50), Engine.GoogleCloud, "sample", platform, pipe,
            appearance: new(OverlayPlacement.Top, Subtitles: true, SubtitleBackground: true,
                SubtitleBackgroundColor: "#FFFFFF", SubtitleTransparency: 0, TextColor: "#111827",
                OutlineWidth: 0, MaxWidthPercent: 80, MaxHeightPercent: 20));
        try
        {
            card.Show();
            await card.Display("Every morning the team reviews pending requests.");
            Snapshot(card, "subtitle-light");
            var surface = Find<Border>(card, "Surface");
            Assert.Equal(800, surface.Bounds.Width);
            Assert.Equal(1, surface.BorderThickness.Top);
            var badge = Find<Image>(card, "GoogleAttribution");
            Assert.Equal(122, badge.Bounds.Width);
            Assert.Equal(16, badge.Bounds.Height);
            Assert.Equal(new Size(244, 32), badge.Source!.Size);
            var point = badge.TranslatePoint(default, card)!.Value;
            Assert.InRange(card.Bounds.Width - point.X - badge.Bounds.Width, 0, 32);
            Assert.Equal(0, ((ISolidColorBrush)badge.FindAncestorOfType<Border>()!.Background!).Color.A);
            card.MouseMove(card.Bounds.Center);
            Snapshot(card, "subtitle-light-hover");
            translatedText = string.Join(" ", Enumerable.Repeat(quote, 7));
            await card.Display("Long example.");
            // The loading view can shrink and lose hover. Measure the visible
            // close button at the final size, not its last hidden bounds.
            card.UpdateLayout();
            card.MouseMove(card.Bounds.Center);
            Snapshot(card, "subtitle-light-long");
            var scroll = Find<ScrollViewer>(card, "Scroll");
            Assert.True(scroll.ScrollBarMaximum.Y > 0);
            var close = Find<Button>(card, "DismissSubtitle");
            Assert.True(close.IsEffectivelyVisible);
            var button = new Rect(close.TranslatePoint(default, card)!.Value, close.Bounds.Size);
            Assert.False(button.Intersects(new Rect(scroll.TranslatePoint(default, card)!.Value, scroll.Bounds.Size)));
            var initial = badge.TranslatePoint(default, card)!.Value;
            Assert.True(initial.Y >= scroll.TranslatePoint(new Point(0, scroll.Bounds.Height), card)!.Value.Y);
            scroll.ScrollToEnd();
            Snapshot(card, "subtitle-light-end");
            Assert.True(scroll.Offset.Y > 0);
            Assert.Equal(initial, badge.TranslatePoint(default, card)!.Value);
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public async Task SubtitleCanDisableOutlineAndKeepsGoogleAttributionOnCacheHit()
    {
        using var folder = new TestFolder();
        string file = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(file, """
            {"Subtitles":true,"TextColor":"#FFEE00","OutlineColor":"#DD4400","OutlineWidth":0,"Size":32}
            """);
        using var platform = new FakePlatform();
        using var http = new HttpClient(new SimulatedGoogle());
        await using var pipe = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(50,50,100,50), Engine.GoogleCloud, "sample", platform, pipe, 10,
            appearance: OverlayOptions.Load(file));
        try
        {
            card.Show();
            for (int i = 0; i < 2; i++)
            {
                await card.Display("Continue");
                Snapshot(card, "subtitle-google");
                Assert.True(Find<Image>(card,"GoogleAttribution").IsEffectivelyVisible);
                Assert.Equal(122, Find<Image>(card,"GoogleAttribution").Bounds.Width);
                Assert.False(Find<Border>(card,"Notice").IsEffectivelyVisible);
                Assert.False(Find<Grid>(card,"Header").IsEffectivelyVisible);
                var colors = RenderedPixels(card);
                Assert.Contains(new SKColor(255,238,0), colors);
                Assert.DoesNotContain(new SKColor(221,68,0), colors);
            }
        }
        finally { card.Close(); }
    }
}
