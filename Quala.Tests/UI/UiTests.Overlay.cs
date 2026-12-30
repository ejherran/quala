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
    public async Task OverlayWithLargeTextScrollsAndStaysAnchoredAfterTranslation()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var http = new HttpClient(new ProviderStub(_ => ProviderStub.Translation(
            "Por favor, guarda una copia de los cambios antes de cerrar el documento.")));
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(50, 50, 100, 50), Engine.MyMemory, "", platform, pipeline,
            appearance: new(OverlayPlacement.Right, Size: 40, Font: "Missing font family", Transparency: 15));
        try
        {
            card.Show();
            await card.Display("Important\nPlease save a copy of your changes before you close the document.\n" +
                "You will not be able to undo this action.\nContinue?");
            Snapshot(card, "overlay-large");
            var work = card.Screens.Primary!.WorkingArea;
            Assert.Equal(work.Right - 8, card.Position.X + (int)Math.Ceiling(card.Bounds.Width * card.DesktopScaling));
            var scroll = Find<ScrollViewer>(card,"Scroll");
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            Assert.True(Find<TextBox>(card,"Original").IsEffectivelyVisible);
            Assert.Equal(FontFamily.Default, Find<TextBox>(card,"Spanish").FontFamily);
            scroll.ScrollToEnd();
            Snapshot(card, "overlay-scrolled");
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public async Task OverlayWithoutOriginalKeepsAttributionAndUsageWarning()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var http = new HttpClient(new SimulatedGoogle());
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(50,50,100,50), Engine.GoogleCloud, "sample", platform, pipeline, 10,
            appearance: new(ShowOriginal: false, Background: "#FFFFFF", Size: 12));
        try
        {
            card.Show();
            await card.Display("Continue");
            Snapshot(card, "overlay-google");
            Assert.False(Find<TextBox>(card,"Original").IsEffectivelyVisible);
            var badge = Find<Image>(card, "GoogleAttribution");
            Assert.True(badge.IsEffectivelyVisible);
            var badgeArea = badge.FindAncestorOfType<Border>();
            var backing = Assert.IsAssignableFrom<ISolidColorBrush>(badgeArea!.Background);
            Assert.Equal(0, backing.Color.A);
            Assert.Equal(122, badge.Bounds.Width);
            Assert.True(Find<Border>(card, "Notice").IsEffectivelyVisible);
            Assert.Equal(12, Find<TextBox>(card, "Spanish").FontSize);
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public void AppearanceCanBeCancelledAndInvalidColorDoesNotReplacePreviousChoice()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var home = new MainWindow(platform, Path.Combine(folder.Path,"settings.json"));
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            var hex = editor.FindControl<TextBox>("Hex")!;
            hex.Text = "invalid";
            Press(home, "SaveAppearance");
            Assert.True(editor.IsEffectivelyVisible);
            Assert.True(Find<TextBlock>(home,"AppearanceError").IsEffectivelyVisible);
            Assert.False(string.IsNullOrWhiteSpace(Find<TextBlock>(home,"AppearanceError").Text));
            hex.Text = "FFEEDD";
            Press(home, "CancelAppearance");
            Press(home, "AppearanceButton");
            Assert.Equal("#121620", hex.Text);
            hex.Text = "FFEEDD";
            Press(home, "SaveAppearance");
            Press(home, "AppearanceButton");
            Assert.Equal("#FFEEDD", hex.Text);
            Press(home, "ResetAppearance");
            Assert.Equal("#121620", hex.Text);
        }
        finally { home.Close(); }
    }
}
