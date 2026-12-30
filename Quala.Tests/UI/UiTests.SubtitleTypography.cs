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
    public void SubtitleWeightAdaptsToTheFamilyAndRemembersThePreferredWeight()
    {
        var editor = new AppearanceEditor();
        editor.Edit(new(Subtitles: true, SubtitleWeight: FontWeight.SemiBold));
        var picker = editor.FindControl<ComboBox>("SubtitleWeight")!;
        var fonts = editor.FindControl<ComboBox>("Fonts")!;
        var original = picker.Items.Cast<FontWeight>().ToArray();
        Assert.Contains(FontWeight.Normal, original);
        Assert.Contains(FontWeight.Bold, original);
        var preferred = original.MinBy(w => Math.Abs((int)w - 600));
        Assert.Equal(preferred, picker.SelectedItem);
        foreach (var name in new[] { "Consolas", "Arial", "Segoe UI", "DejaVu Sans" })
        {
            if (!fonts.Items.Contains(name)) continue;
            fonts.SelectedItem = name;
            var weights = picker.Items.Cast<FontWeight>().ToArray();
            Assert.Equal(weights.Distinct().Order(), weights);
            Assert.Equal(weights.MinBy(w => Math.Abs((int)w - 600)), editor.Selection()!.SubtitleWeight);
        }
        fonts.SelectedIndex = 0;
        Assert.Equal(original, picker.Items.Cast<FontWeight>());
        Assert.Equal(preferred, picker.SelectedItem);
    }

    [AvaloniaFact]
    public async Task SubtitleWeightChangesPreviewAndResultAndIsSavedSeparatelyFromOutline()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var settings = Path.Combine(folder.Path, "settings.json");
        var home = new MainWindow(platform, settings);
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            var picker = editor.FindControl<ComboBox>("SubtitleWeight");
            Assert.NotNull(picker);
            using var initial = home.CaptureRenderedFrame();
            Assert.False(picker.IsEffectivelyVisible);
            var toggle = editor.FindControl<ToggleSwitch>("Subtitles")!;
            toggle.IsChecked = true;
            Assert.True(picker.IsEffectivelyVisible);
            Assert.Equal(FontWeight.Bold, picker.SelectedItem);
            var preview = editor.FindControl<SubtitleText>("SampleSubtitle")!;
            // Some fonts keep their advance widths when emboldened. Compare
            // the actual fill, independent of the outline and control width.
            int PreviewInk()
            {
                home.UpdateLayout();
                return RenderedPixels(preview).Count(c => c.Red > 180 && c.Alpha > 180);
            }
            int boldInk = PreviewInk();
            picker.SelectedItem = FontWeight.Normal;
            Assert.Equal(FontWeight.Normal, picker.SelectedItem);
            Assert.InRange(PreviewInk(), 1, boldInk - 1);
            Snapshot(home, "subtitle-weight");
            toggle.IsChecked = false;
            Assert.False(picker.IsEffectivelyVisible);
            Assert.Equal(FontWeight.SemiBold, editor.FindControl<TextBlock>("SampleSpanish")!.FontWeight);
            toggle.IsChecked = true;
            Assert.Equal(FontWeight.Normal, picker.SelectedItem);
            Press(home, "SaveAppearance");
            home.Close();

            home = new MainWindow(platform, settings);
            home.Show();
            editor = OpenAppearance(home);
            picker = editor.FindControl<ComboBox>("SubtitleWeight")!;
            Assert.Equal(FontWeight.Normal, picker.SelectedItem);
            Assert.Equal(2, editor.FindControl<Slider>("OutlineWidth")!.Value);
            Press(home, "ResetAppearance");
            Assert.Equal(FontWeight.Bold, picker.SelectedItem);

            var path = Path.Combine(folder.Path, "appearance.json");
            using var http = new HttpClient(new ProviderStub(_ => ProviderStub.Translation("La mañana en el bosque.")));
            await using var pipe = new Pipeline(folder.Path, http);
            async Task<int> Draw(string name, OverlayOptions style)
            {
                var card = new ResultWindow(new(30,25,200,50), Engine.MyMemory, "", platform, pipe, appearance: style);
                try
                {
                    card.Show();
                    await card.Display("Morning in the forest.");
                    Snapshot(card, name);
                    var pixels = RenderedPixels(card);
                    Assert.Contains(SKColors.Black, pixels);
                    return pixels.Count(c => c.Red > 180 && c.Alpha > 180);
                }
                finally { card.Close(); }
            }
            int regular = await Draw("weight-regular", OverlayOptions.Load(path));
            int bold = await Draw("weight-bold", new(Subtitles: true));
            Assert.True(regular > 0 && regular < bold);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void SubtitleParagraphSettingsSurviveRestartAndStayOutOfCardMode()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var path = Path.Combine(folder.Path, "settings.json");
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            var align = editor.FindControl<ComboBox>("SubtitleAlignment")!;
            var spacing = editor.FindControl<Slider>("LineSpacing")!;
            Assert.NotNull(align);
            Assert.NotNull(spacing);
            using var initial = home.CaptureRenderedFrame();
            Assert.False(align.IsEffectivelyVisible || spacing.IsEffectivelyVisible);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = true;
            Assert.True(align.IsEffectivelyVisible && spacing.IsEffectivelyVisible);
            Assert.Equal(0, align.SelectedIndex);
            align.SelectedIndex = 4;
            spacing.Value = 175;
            editor.FindControl<ToggleSwitch>("SubtitleBackground")!.IsChecked = true;
            Snapshot(home, "subtitle-paragraph");
            var demo = editor.FindControl<Control>("SampleSubtitle")!;
            Assert.True(demo.Bounds.Height >= 68);
            Press(home, "SaveAppearance");
            home.Close();
            home = new MainWindow(platform, path);
            home.Show();
            editor = OpenAppearance(home);
            align = editor.FindControl<ComboBox>("SubtitleAlignment")!;
            spacing = editor.FindControl<Slider>("LineSpacing")!;
            Assert.Equal(4, align.SelectedIndex);
            Assert.Equal(175, spacing.Value);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = false;
            Assert.False(align.IsEffectivelyVisible || spacing.IsEffectivelyVisible);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = true;
            Assert.Equal(4, align.SelectedIndex);
            Press(home, "ResetAppearance");
            Assert.Equal(0, align.SelectedIndex);
            Assert.Equal(150, spacing.Value);
        }
        finally { home.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1, "left")]
    [InlineData(2, "center")]
    [InlineData(3, "right")]
    [InlineData(4, "justify")]
    public async Task SubtitleParagraphRendersSelectedAlignmentAndLineSpacing(int alignment, string label)
    {
        using var folder = new TestFolder();
        using var platform = new ExampleWindow();
        var path = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(path, $$"""
            {"Subtitles":true,"SubtitleBackground":true,"SubtitleTransparency":0,"Size":20,
             "MaxWidthPercent":50,"MaxHeightPercent":65,"SubtitleAlignment":{{alignment}},"LineSpacing":175,
             "TextColor":"#FFDF72","OutlineColor":"#631A48"}
            """);
        const string translated = "El camino de la montaña cruza el bosque y conduce hasta la puerta del castillo.\nFin.";
        using var http = new HttpClient(new ProviderStub(_ => ProviderStub.Translation(translated)));
        await using var pipe = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(30,25,200,50), Engine.MyMemory, "", platform, pipe,
            appearance: OverlayOptions.Load(path));
        try
        {
            card.Show();
            await card.Display("The mountain path.");
            Snapshot(card, "align-" + label);
            var text = Find<Control>(card, "Subtitle");
            Assert.Equal(translated, Avalonia.Automation.AutomationProperties.GetName(text));
            const int step = 35;
            Assert.Equal(0, text.Bounds.Height % step);
            var pixels = RenderedPixels(card);
            Assert.Contains(new SKColor(99,26,72), pixels);
            var start = text.TranslatePoint(default, card)!.Value;
            int width = (int)text.Bounds.Width;
            int[] Ink(int row) => Enumerable.Range(0, width).Where(x =>
                Enumerable.Range(0, step).Any(y => pixels[((int)start.Y + row * step + y) * (int)card.Bounds.Width +
                    (int)start.X + x].Red > 210)).ToArray();
            var first = Ink(0);
            var last = Ink((int)text.Bounds.Height / step - 1);
            Assert.NotEmpty(first);
            Assert.NotEmpty(last);
            if (label == "center") Assert.InRange(last.First() + last.Last(), width - 6, width + 6);
            else if (label == "right") Assert.InRange(last.Last(), width - 10, width);
            else Assert.InRange(last.First(), 0, 10);
            if (label == "justify")
            {
                Assert.InRange(first.Last(), width - 10, width);
                Assert.True(last.Last() < width / 2);
            }
            if (label == "left") Assert.True(first.Last() < width - 10);
        }
        finally { card.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(100, 0)]
    [InlineData(100, 3)]
    [InlineData(220, 2)]
    public async Task SubtitleParagraphSpacingKeepsWholeLinesWhenScrolling(int spacing, int outline)
    {
        using var folder = new TestFolder();
        using var platform = new ExampleWindow();
        const string phrase = "Árboles, pájaros y ríos. ¿Qué lugar está más allá de la montaña?";
        string paragraph = string.Join("\n\n", Enumerable.Repeat(phrase, 4));
        using var client = new HttpClient(new ProviderStub(_ => ProviderStub.Translation(paragraph)));
        await using var pipe = new Pipeline(folder.Path, client);
        var style = new OverlayOptions(Subtitles: true, SubtitleBackground: true, Size: 20, LineSpacing: spacing,
            OutlineWidth: outline, SubtitleAlignment: SubtitleAlignment.Justify, MaxWidthPercent: 47, MaxHeightPercent: 25);
        var card = new ResultWindow(new(35,60,290,80), Engine.MyMemory, "", platform, pipe, appearance: style);
        try
        {
            card.Show();
            await card.Display("Trees, birds and rivers.");
            Snapshot(card, $"paragraph-{spacing}-{outline}");
            var scroll = Find<ScrollViewer>(card, "Scroll");
            Assert.True(scroll.ScrollBarMaximum.Y > 0);
            Assert.True(card.Bounds.Height <= 175);
            double step = SubtitleText.LineHeightFor(style);
            Assert.True(step >= 24 + 2 * outline); // Accented capitals and descenders at 20 px.
            Assert.Equal(0, scroll.Viewport.Height % step);
            Assert.Equal(0, scroll.Extent.Height % step);
            scroll.ScrollToEnd();
            Snapshot(card, $"paragraph-end-{spacing}-{outline}");
            Assert.Equal(scroll.ScrollBarMaximum.Y, scroll.Offset.Y, 1);
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public async Task SubtitleSettingsSurviveRestartAndDrawOnlyOutlinedSpanish()
    {
        using var folder = new TestFolder();
        string path = Path.Combine(folder.Path, "settings.json");
        using var platform = new PracticeScreen();
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            var editor = OpenAppearance(home);
            editor.FindControl<TextBox>("Hex")!.Text = "#DDEEFF";
            var subtitles = editor.FindControl<ToggleSwitch>("Subtitles");
            Assert.NotNull(subtitles);
            Assert.False(subtitles.IsChecked);
            subtitles.IsChecked = true;
            Assert.False(editor.FindControl<ToggleSwitch>("ShowOriginal")!.IsEffectivelyVisible);
            Assert.False(editor.FindControl<TextBox>("Hex")!.IsEffectivelyVisible);
            editor.FindControl<ListBox>("Placement")!.SelectedIndex = 2;
            editor.FindControl<NumericUpDown>("TextSize")!.Value = 32;
            editor.FindControl<TextBox>("TextColor")!.Text = "#FFD54F";
            editor.FindControl<TextBox>("OutlineColor")!.Text = "#161042";
            editor.FindControl<Slider>("OutlineWidth")!.Value = 3;
            Snapshot(home, "subtitles");
            Press(home, "SaveAppearance");
            home.Close();
            home = new MainWindow(platform, path);
            home.Show();
            home.Capture(false);
            var card = platform.Card!;
            for (int i = 0; i < 300 && !Find<StackPanel>(card,"Translated").IsVisible; i++)
                await Task.Delay(30, TestContext.Current.CancellationToken);
            Snapshot(card, "subtitle-only");
            Assert.False(Find<Grid>(card, "Header").IsEffectivelyVisible);
            Assert.False(Find<TextBlock>(card, "SpanishLabel").IsEffectivelyVisible);
            Assert.False(Find<TextBox>(card, "Original").IsEffectivelyVisible);
            Assert.False(Find<TextBox>(card, "Spanish").IsEffectivelyVisible);
            Assert.DoesNotContain(card.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible);
            Assert.Contains(WindowTransparencyLevel.Transparent, card.TransparencyLevelHint);
            var surface = Find<Border>(card, "Surface");
            Assert.Equal(new Thickness(0), surface.BorderThickness);
            Assert.Equal(0, Assert.IsAssignableFrom<ISolidColorBrush>(surface.Background).Color.A);
            var subtitle = Find<Control>(card, "Subtitle");
            Assert.Equal("Encuentra la llave del castillo.", Avalonia.Automation.AutomationProperties.GetName(subtitle));
            Assert.Equal(card.Screens.Primary!.WorkingArea.Bottom - 8,
                card.Position.Y + (int)Math.Ceiling(card.Bounds.Height * card.DesktopScaling));
            var colors = RenderedPixels(card);
            Assert.Equal(0, colors[0].Alpha);
            Assert.Contains(new SKColor(255,213,79), colors);
            Assert.Contains(new SKColor(22,16,66), colors);
            card.Close();
            editor = OpenAppearance(home);
            Assert.True(editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked);
            editor.FindControl<ToggleSwitch>("Subtitles")!.IsChecked = false;
            Assert.True(editor.FindControl<ToggleSwitch>("ShowOriginal")!.IsChecked);
            Assert.Equal("#DDEEFF", editor.FindControl<TextBox>("Hex")!.Text);
        }
        finally { home.Close(); }
    }

    static SKColor[] RenderedPixels(Window window) => RenderedPixels(Find<Border>(window, "Surface"));

    static SKColor[] RenderedPixels(Control surface)
    {
        // CaptureRenderedFrame flattens the desktop to black on the headless
        // backend. Render the surface directly to check its alpha channel.
        using var frame = new Avalonia.Media.Imaging.RenderTargetBitmap(PixelSize.FromSize(surface.Bounds.Size, 1));
        frame.Render(surface);
        using var stream = new MemoryStream();
        frame.Save(stream, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        using var bitmap = SKBitmap.Decode(stream.ToArray());
        return bitmap.Pixels;
    }
}
