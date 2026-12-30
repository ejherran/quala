// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using Avalonia;
using Quala.Core;
using Quala.Desktop;
using SkiaSharp;
using Xunit;

namespace Quala.Tests;

[Collection<BlockingWorkerTests>]
public class EngineTests
{
    [Fact]
    public void PortableDemo() => Assert.Equal(0, Launcher.SelfTest());

    [Fact]
    public void OcrReadsContrastingTextAndIgnoresBlankAreas()
    {
        using var reader = new Ocr();
        using var frame = new SKBitmap(360, 65);
        using var canvas = new SKCanvas(frame);
        using var ink = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var face = SKTypeface.FromFamilyName(OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial");
        using var font = new SKFont(face, 26);
        Assert.True(font.MeasureText("Stage 42") > 40, $"Fuente para la prueba: {face.FamilyName}");
        canvas.Clear(new SKColor(23, 25, 41));
        var token = TestContext.Current.CancellationToken;
        Assert.Empty(reader.Read(frame, token));
        canvas.DrawText("I need a potion.", 10, 42, SKTextAlign.Left, font, ink);
        Assert.Equal("I need a potion.", Assert.Single(reader.Read(frame, token)).Text);
        canvas.Clear(SKColors.White);
        ink.Color = SKColors.Black;
        canvas.DrawText("Stage 42", 10, 42, SKTextAlign.Left, font, ink);
        Assert.Equal("Stage 42", Assert.Single(reader.Read(frame, token)).Text);
    }

    [Fact]
    public void OptionalGameFixture()
    {
        string? path = Environment.GetEnvironmentVariable("QUALA_TEST_SCREENSHOT");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(path), "Se necesita la captura de referencia externa.");
        const string expected = "[Victory Condition] Defeat all enemies\n[Defeat Condition] All allies defeated";
        using var image = SKBitmap.Decode(path);
        using var reader = new Ocr();
        string Recognize(SKBitmap bmp) => string.Join('\n', reader.Read(bmp, TestContext.Current.CancellationToken).Select(l => l.Text));
        var bounds = new PixelRect(0,0,image.Width,image.Height);
        foreach (var area in new PixelRect[] { new(320,390,500,80), new(312,345,540,135),
                                             new(220,200,820,275), new(334,393,470,66) })
        {
            using var crop = Geometry.Crop(image, bounds, area);
            string prefix = area.Y < 300 ? "Rescue Mission\nConditions\n" : area.Y < 385 ? "Conditions\n" : "";
            Assert.Equal(prefix + expected, Recognize(crop));
        }
        using var tight = Geometry.Crop(image, bounds, new(334,393,470,66));
        foreach (double scale in new[]{.75,1.5})
        {
            using var resized = tight.Resize(new SKImageInfo((int)(470*scale), (int)(66*scale)), SKSamplingOptions.Default);
            Assert.Equal(expected, Recognize(resized));
        }
    }

    [Fact]
    public async Task LocalPreservesMenuLabelsAndConsecutiveQuestions()
    {
        await using var engine = new Pipeline();
        Assert.Equal("[Condición de victoria] Derrota a todos los enemigos\n[Condición de derrota] Todos los aliados derrotados",
            await engine.TranslateAsync(["[Victory Condition] Defeat all enemies", "[Defeat Condition] All allies defeated"],
                                        TestContext.Current.CancellationToken));
        string line = await engine.TranslateAsync(["Soldiers? Can you help me?"], TestContext.Current.CancellationToken);
        Assert.Contains("soldados", line, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, line.Count(c => c == '?'));
        Assert.Equal("Help me find the road.", Assert.Single(Translation.Phrases("Help me find\nthe road.")));
        Assert.Equal("Nueva partida\nSalir", await engine.TranslateAsync(["NEW GAME", "EXIT"], TestContext.Current.CancellationToken));
    }

    [Fact]
    public void LocalParagraphKeepsReferencesAndFormsOfAddress()
    {
        using var translator = new LocalTranslator();
        var token = TestContext.Current.CancellationToken;
        string keys = translator.Translate("I can't find my keys. I left them on the table.", token);
        Assert.Contains("llaves", keys);
        Assert.Contains("las dejé", keys, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("mesa", keys);
        string window = translator.Translate("Maria opened the window. She closed it again a few minutes later.", token);
        Assert.Contains("ventana", window);
        Assert.Contains("la cerró", window, StringComparison.OrdinalIgnoreCase);
        string email = translator.Translate("Please confirm the appointment by Friday. " +
            "If you need to change the date, contact the office as soon as possible. We'll send you a new invitation by email.", token);
        Assert.Contains("oficina", email);
        Assert.Contains("invitación", email);
        Assert.DoesNotContain("—", email);
        Assert.DoesNotContain("Te enviaremos", email);
        Assert.Contains("Le enviaremos", email);
    }

    [Fact]
    public void LocalParagraphPreservesEveryInstructionAndQuestion()
    {
        using var translator = new LocalTranslator();
        var token = TestContext.Current.CancellationToken;
        string warning = translator.Translate("The device is overheating. Turn it off immediately.", token);
        Assert.Contains("dispositivo", warning);
        Assert.Contains("inmediatamente", warning);
        string text = translator.Translate("Good morning. How are you? I'm fine, thanks.", token);
        Assert.Contains("Buenos días", text);
        Assert.Contains("?", text);
        Assert.Contains("gracias", text);
        Assert.DoesNotContain("—", text);
    }

    [Fact]
    public void LocalParagraphKeepsQuantitiesAndDoesNotExposeInternalSeparators()
    {
        using var translator = new LocalTranslator();
        var token = TestContext.Current.CancellationToken;
        string result = translator.Translate("You have 3 new messages. Read them now or leave them for later.", token);
        Assert.Contains("3 mensajes", result);
        Assert.Contains("Léelos", result);
        Assert.DoesNotContain("déjelos", result);
        Assert.DoesNotContain("[", result);
        Assert.DoesNotContain("—", result);
        string original = "Your order is ready. Pick it up before 6 PM.";
        Assert.Contains("6", translator.Translate(original, token));
        string first = "Please call the office — the number has changed.";
        string last = "You can also email us.";
        Assert.Equal(translator.Translate(first, token) + " " + translator.Translate(last, token),
                     translator.Translate(first + " " + last, token));
    }

    [Fact]
    public void ReconstructsWrappedParagraphWithoutCombiningHeadings()
    {
        const string source = """
            Ambush Attacks
            Attack From Behind: Ambush Attack
            Ambush attacks deal greater damage than normal
            attacks. Don't let enemies approach from the rear,
            and try to find ways to orchestrate pincer
            movements so that you can ambush attack your
            targets.
            """;
        Assert.Equal(["Ambush Attacks", "Attack From Behind: Ambush Attack",
            "Ambush attacks deal greater damage than normal attacks. Don't let enemies approach from the rear, " +
            "and try to find ways to orchestrate pincer movements so that you can ambush attack your targets."],
            Translation.Phrases(source));
    }

    [Theory]
    [InlineData("Before you close the document,\r\nmake sure you save it.", "Before you close the document, make sure you save it.")]
    [InlineData("Check the invoice,\nand let me know.", "Check the invoice, and let me know.")]
    [InlineData("The office is open;\rplease come in.", "The office is open; please come in.")]
    [InlineData("She moved to\nNew York in 2015.", "She moved to New York in 2015.")]
    [InlineData("After the meeting,\nI will call you.", "After the meeting, I will call you.")]
    [InlineData("Please read this well-\nknown book.", "Please read this well-known book.")]
    [InlineData("The inter\u00ad\nnational office", "The international office")]
    public void JoinsOnlySoftWraps(string source, string expected) =>
        Assert.Equal(expected, Assert.Single(Translation.Phrases(source)));

    [Theory]
    [InlineData("Annual Report\nlast updated yesterday")]
    [InlineData("Terms and Conditions\nlast updated yesterday")]
    [InlineData("What we know,\n \nwhat we still need")]
    [InlineData("These are separate.\nthis starts another sentence.")]
    [InlineData("Follow the steps:\ncheck the lock")]
    [InlineData("• check your email\n• reset your password")]
    [InlineData("a. save the file\nb. close the window")]
    [InlineData("1) pay by card\n2) pay in cash")]
    [InlineData("[Notice] Check the date\n[Warning] Check the time")]
    [InlineData("Product name\tunit price\nannual plan\t20")]
    public void KeepsStructuralBoundaries(string source) =>
        Assert.Equal(source.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                     Translation.Phrases(source));

    [Fact]
    public async Task LocalUsesWholeSentenceForEverydayInstructions()
    {
        await using var engine = new Pipeline();
        var token = TestContext.Current.CancellationToken;
        const string instructions = "Before you close the document,\nmake sure you have saved your changes.";
        var wrapped = await engine.TranslateAsync(Translation.Phrases(instructions), token);
        Assert.Equal(await engine.TranslateAsync([instructions.Replace('\n',' ')], token), wrapped);
        Assert.Contains("documento", wrapped, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain('\n', wrapped);
    }

    [Fact]
    public async Task SwitchDuringPreloadRespectsTheLastSelection()
    {
        var cancel = TestContext.Current.CancellationToken;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        int loads = 0;
        await using var pipeline = new Pipeline(localFactory: () =>
        {
            Interlocked.Increment(ref loads);
            started.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(10), cancel)) throw new TimeoutException();
            return new LocalTranslator();
        });
        var first = pipeline.PreloadLocalAsync(cancel);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel);
        var away = pipeline.UnloadLocalAsync(cancel);
        var back = pipeline.PreloadLocalAsync(cancel);
        release.Set();
        await Task.WhenAll(first, away, back).WaitAsync(TimeSpan.FromSeconds(10), cancel);
        Assert.Equal("La puerta está cerrada.", await pipeline.TranslateAsync(["The door is closed."], cancel));
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task UnloadWaitsForPendingTranslationAndPreservesItsCache()
    {
        var cancel = TestContext.Current.CancellationToken;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reloading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        int loads = 0;
        await using var pipeline = new Pipeline(localFactory: () =>
        {
            if (Interlocked.Increment(ref loads) == 1) started.TrySetResult();
            else reloading.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(10), cancel)) throw new TimeoutException();
            return new LocalTranslator();
        });
        string[] input = ["The door is closed."];
        var translation = pipeline.TranslateAsync(input, cancel);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel);
        var unload = pipeline.UnloadLocalAsync(cancel);
        try { Assert.False(unload.IsCompleted); }
        finally { release.Set(); }
        Assert.Equal("La puerta está cerrada.", await translation);
        await unload.WaitAsync(TimeSpan.FromSeconds(10), cancel);
        Assert.True((await pipeline.TranslateAsync(input, Engine.Local, "", 0, cancel)).Cached);
        Assert.Equal(1, loads);
        release.Reset();
        var preload = pipeline.PreloadLocalAsync(cancel);
        try
        {
            await reloading.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel);
            var cached = await pipeline.TranslateAsync(input, Engine.Local, "", 0, cancel)
                .WaitAsync(TimeSpan.FromSeconds(5), cancel);
            Assert.True(cached.Cached);
        }
        finally { release.Set(); }
        await preload;
        Assert.Equal(2, loads);
    }

    [Fact]
    public async Task CancellationBeforeLoadingModels()
    {
        await using var engine = new Pipeline();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            engine.TranslateAsync(["Continue"], new CancellationToken(true)));
    }

    [Fact]
    public void ScaledScreenOnLeft()
    {
        var screen = new PixelRect(-1000, -50, 1000, 600);
        using var frame = new SKBitmap(1500,900);
        frame.Erase(new SKColor(160,44,22));
        var area = Geometry.Drag(new(-789,69), new(-988,-10), screen);
        using var cropped = Geometry.Crop(frame, screen, area);
        Assert.Equal(new SKSizeI(300,120), cropped.Info.Size);
        Assert.Equal(new SKColor(160,44,22), cropped.GetPixel(200,90));
        var position = Geometry.Position(new(-60,510,50,40), screen, 425, 270);
        Assert.True(screen.Contains(new PixelRect(position, new PixelSize(425,270))));
    }

    [Fact]
    public void WidgetFrameClampsOutOfRangeValuesWithoutDiscardingOtherPreferences()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(path, """
            {"Size":24,"CardFrame":{"Left":-1,"Top":97,"Bottom":-1,"Right":45,
            "BorderColor":"oops","BorderWidth":12,"Radius":-1,"ScrollbarColor":"bad"},
            "SubtitleFrame":{"BorderColor":"bb44ff","ScrollbarColor":"#aabbcc","Radius":165}}
            """);
        var options = OverlayOptions.Load(path);
        Assert.Equal(24, options.Size);
        Assert.Equal(new OverlayFrame(0,48,45,0,8,0), options.CardFrame);
        Assert.Equal(new OverlayFrame(BorderColor:"#BB44FF", ScrollbarColor:"#AABBCC", Radius:32), options.SubtitleFrame);
    }

    [Fact]
    public void AppearanceProfilesRecoverValidStylesAndAnUnknownActiveName()
    {
        using var folder = new TestFolder();
        var file = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(file, """
            {"Active":"Ausente","Profiles":[null,{"Name":" ","Options":{}},
             {"Name":"Mal","Options":{"Size":"wrong"}},
             {"Name":"Lectura","Options":{"Size":90,"TextColor":"ffaa00"}},
             {"Name":"lectura","Options":{}},{"Name":"Cine","Options":{"Subtitles":true}}]}
            """);
        Assert.Equal(new OverlayOptions(Size: 40, TextColor: "#FFAA00"), OverlayOptions.Load(file));
        File.WriteAllText(file, """{"Active":"Solo","Profiles":[]}""");
        Assert.Equal(new OverlayOptions(), OverlayOptions.Load(file));
    }

    [Fact]
    public void SubtitleWeightDefaultsToBoldForOlderOrInvalidSettings()
    {
        using var folder = new TestFolder();
        var file = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(file, """{"Subtitles":true,"Size":23,"OutlineWidth":4}""");
        var legacy = OverlayOptions.Load(file);
        Assert.Equal(Avalonia.Media.FontWeight.Bold, legacy.SubtitleWeight);
        File.WriteAllText(file, """{"Subtitles":true,"Size":23,"OutlineWidth":4,"SubtitleWeight":1234}""");
        Assert.Equal(legacy, OverlayOptions.Load(file));
        var light = legacy with { SubtitleWeight = Avalonia.Media.FontWeight.Light };
        Assert.True(light.TrySave(file));
        Assert.Equal(light, OverlayOptions.Load(file));
    }

    [Fact]
    public void SubtitleParagraphDefaultsAndInvalidValuesPreserveTheRestOfTheStyle()
    {
        using var folder = new TestFolder();
        var file = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(file, """{"Subtitles":true,"Size":25}""");
        var previous = OverlayOptions.Load(file);
        Assert.Equal(SubtitleAlignment.Automatic, previous.SubtitleAlignment);
        Assert.Equal(150, previous.LineSpacing);
        File.WriteAllText(file, """{"Subtitles":true,"Size":25,"SubtitleAlignment":67,"LineSpacing":-1}""");
        Assert.Equal(previous with { LineSpacing = 100 }, OverlayOptions.Load(file));
        File.WriteAllText(file, """{"Subtitles":true,"Size":25,"SubtitleAlignment":3,"LineSpacing":4096}""");
        Assert.Equal(previous with { SubtitleAlignment = SubtitleAlignment.Right, LineSpacing = 220 }, OverlayOptions.Load(file));
    }

    [Fact]
    public void OverlayLimitsUseSourcePixelsOrTheWorkingAreaAtTheCurrentScale()
    {
        var options = new OverlayOptions(MaxWidthPercent: 50, MaxHeightPercent: 35);
        var work = new PixelRect(-1920, 0, 1920, 1080);
        Assert.Equal(new Size(500, 210), Geometry.OverlayLimit(options, new PixelSize(1500, 900), work, 1.5, false));
        Assert.Equal(new Size(640, 252), Geometry.OverlayLimit(options, null, work, 1.5, false));
        Assert.Equal(new Size(1269, 709), Geometry.OverlayLimit(options, new PixelSize(5000, 5000), work, 1.5, false));
        Assert.Equal(new Size(165, 60), Geometry.OverlayLimit(options with { Subtitles = true },
            new PixelSize(100, 50), work, 1.5, false));
        var large = options with { Subtitles = true, Size = 40, OutlineWidth = 6, Placement = OverlayPlacement.Top };
        Assert.True(Geometry.OverlayLimit(large, new PixelSize(100, 50), work, 1.5, false).Height
            >= 60 + 2 * large.ActiveFrame().Top);
        var chrome = 2 * large.ActiveFrame().Left;
        var narrow = Geometry.OverlayLimit(large, new PixelSize(100, 50), work, 1.5, true);
        Assert.InRange(narrow.Width, chrome + 122, 190);
        Assert.True(narrow.Height >= 60 + 2 * large.ActiveFrame().Top + 16);
        Assert.True(Geometry.OverlayLimit(large, new PixelSize(100, 50), work, 1.5, false).Width >= chrome + 18 + 2 * large.Size);
    }

    [Fact]
    public void AppearanceFromBeforeSubtitlesKeepsCardAndOriginalPreferences()
    {
        using var folder = new TestFolder();
        string file = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(file, """
            {"ShowOriginal":false,"Position":{"X":28,"Y":125},"Font":"Arial","Size":30,"Transparency":28}
            """);
        var old = OverlayOptions.Load(file);
        Assert.Equal(new OverlayOptions(ShowOriginal: false, Font: "Arial", Size: 30, Transparency: 28,
            Position: new(28, 125)), old);
        Assert.False(old.Subtitles);
        Assert.Equal((65, 40), (old.MaxWidthPercent, old.MaxHeightPercent));
        File.WriteAllText(file, """{"MaxWidthPercent":-50,"MaxHeightPercent":130}""");
        var clamped = OverlayOptions.Load(file);
        Assert.Equal((10, 100), (clamped.MaxWidthPercent, clamped.MaxHeightPercent));
        File.WriteAllText(file, """
            {"Subtitles":true,"TextColor":null,"OutlineColor":"invalid","OutlineWidth":-9}
            """);
        Assert.Equal(new OverlayOptions(Subtitles: true, OutlineWidth: 0), OverlayOptions.Load(file));
    }

    [Fact]
    public void SubtitleBackgroundStaysOptionalAndRejectsInvalidSavedColors()
    {
        using var folder = new TestFolder();
        string file = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(file, """{"Subtitles":true,"Background":"#FFEEDD","TextColor":"#FFD54F"}""");
        var legacy = OverlayOptions.Load(file);
        Assert.True(legacy.Subtitles);
        Assert.False(legacy.SubtitleBackground);
        Assert.Equal("#FFEEDD", legacy.Background);
        File.WriteAllText(file, """
            {"Subtitles":true,"SubtitleBackground":true,"SubtitleBackgroundColor":"#xx","SubtitleTransparency":130}
            """);
        var recovered = OverlayOptions.Load(file);
        Assert.Equal("#121620", recovered.SubtitleBackgroundColor);
        Assert.Equal(100, recovered.SubtitleTransparency);
    }

    [Fact]
    public void OverlayRecoversReadableDefaultsWhenAppearanceFileIsDamaged()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "appearance.json");
        File.WriteAllText(path, "{");
        Assert.Equal(new OverlayOptions(), OverlayOptions.Load(path));
        File.WriteAllText(path, """
            {"Placement":15,"Font":null,"Background":"bad","Transparency":-1,"Size":768,"ShowOriginal":false}
            """);
        Assert.Equal(new OverlayOptions(ShowOriginal: false, Size: 40), OverlayOptions.Load(path));
    }

    [Theory]
    [InlineData(OverlayPlacement.Top, -700, -42)]
    [InlineData(OverlayPlacement.Bottom, -700, 342)]
    [InlineData(OverlayPlacement.Left, -992, 150)]
    [InlineData(OverlayPlacement.Right, -408, 150)]
    [InlineData(OverlayPlacement.Floating, -450, 342)]
    public void OverlayFitsWorkAreaEvenWhenStoredPointIsNearAnEdge(OverlayPlacement placement, int x, int y)
    {
        var point = Geometry.Position(new(-900, 100, 150, 20), new(-1000, -50, 1000, 600),
                                      400, 200, placement, new(-450, 520));
        Assert.Equal(new PixelPoint(x, y), point);
    }

    [Theory]
    [InlineData(0, Engine.Local)]
    [InlineData(1, Engine.Local)]
    [InlineData(2, Engine.GoogleCloud)]
    public void PreviousPreferencesNeverOptInToCloud(int id, Engine expected)
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, $$"""{"Key":9,"Engine":{{id}},"Secret":"protected"}""");
            var settings = Preferences.Load(file);
            Assert.Equal(new Preferences(9, expected, "protected"), settings);
            settings.Save(file);
            Assert.Equal(settings, Preferences.Load(file));
        }
        finally { File.Delete(file); }
    }

    sealed class FakeProvider(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("https://translation.googleapis.com/language/translate/v2", req.RequestUri!.AbsoluteUri);
            Assert.Equal("sample", req.Headers.GetValues("X-Goog-Api-Key").Single());
            Assert.Equal("""{"q":["Hello","Welcome"],"source":"en","target":"es","format":"text"}""",
                await req.Content!.ReadAsStringAsync(token));
            return new HttpResponseMessage(status) {
                Content = new StringContent("""{"data":{"translations":[{"translatedText":"Hola"},{"translatedText":"Bienvenido"}]}}""")
            };
        }
    }
    [Fact]
    public async Task GoogleReceivesOnlyText()
    {
        using var folder = new TestFolder();
        using var fake = new HttpClient(new FakeProvider());
        await using var pipeline = new Pipeline(folder.Path, fake);
        var result = await pipeline.TranslateAsync(["Hello","Welcome"], Engine.GoogleCloud,
            "sample", 100, TestContext.Current.CancellationToken);
        Assert.Equal("Hola\nBienvenido", result.Text);
        Assert.Equal(12, result.Usage?.Used);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "clave")]
    [InlineData(HttpStatusCode.Unauthorized, "clave")]
    public async Task CloudErrorsOfferActionableMessages(HttpStatusCode status, string message)
    {
        using var folder = new TestFolder();
        using var fake = new HttpClient(new FakeProvider(status));
        await using var pipeline = new Pipeline(folder.Path, fake);
        var error = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => pipeline.TranslateAsync(
            ["Hello","Welcome"], Engine.GoogleCloud, "sample", 100, TestContext.Current.CancellationToken));
        Assert.Equal(0, pipeline.Usage(100)?.Used);
        Assert.Contains(message, error.Message);
        Assert.DoesNotContain("sample", error.Message);
    }
}
