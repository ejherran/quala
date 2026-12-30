// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Quala.Core;
using Quala.Desktop;
using SkiaSharp;
using Xunit;

namespace Quala.Tests;

public sealed class StabilityTests : IDisposable
{
    readonly TestFolder folder = new();
    string FileName => Path.Combine(folder.Path, "settings.json");
    static CancellationToken Stop => TestContext.Current.CancellationToken;
    static T Find<T>(Window w, string name) where T : Control => w.FindControl<T>(name)!;
    static void Click(Window w, string name) =>
        Find<Button>(w, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    sealed class Platform : DesktopPlatform
    {
        public override bool SetHotkey(int key) => true;
        public override bool NativeSelection => true;
        public TaskCompletionSource<SKBitmap> Frame = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken Pending { get; private set; }
        public override Task<SKBitmap> CaptureAsync(PixelRect area, CancellationToken token)
        {
            Pending = token;
            return Frame.Task; // A native grab may still complete after cancellation.
        }
        public override async Task<Capture?> SelectAsync(CancellationToken token)
        {
            var area = new PixelRect(65, 118, 318, 37);
            return new Capture(area, await CaptureAsync(area, token));
        }
    }

    static SKBitmap Sample()
    {
        using var stream = typeof(Launcher).Assembly.GetManifestResourceStream("scene.png");
        using var frame = SKBitmap.Decode(stream);
        return Geometry.Crop(frame, new(0, 0, frame.Width, frame.Height), new(65, 118, 318, 37));
    }

    [AvaloniaFact]
    public async Task EscapeCancelsNativeSelectionEvenBeforeAWindowAppears()
    {
        using var platform = new Platform();
        new Preferences(8, Engine.MyMemory, AcceptedTerms: Engine.MyMemory.Revision()).Save(FileName);
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Prueba"));
        using var http = new HttpClient(stub);
        var home = new MainWindow(platform, FileName, new Pipeline(folder.Path, http));
        try
        {
            home.Show();
            home.Capture(false);
            var token = platform.Pending;
            home.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
            using var late = Sample();
            platform.Frame.SetResult(late);
            Assert.True(token.IsCancellationRequested);
            for (int i = 0; i < 200 && late.Handle != 0; i++) await Task.Delay(10, Stop);
            Assert.Equal(0, late.Handle);
            Assert.False(Find<Button>(home, "RepeatButton").IsEnabled);
            Assert.Equal(0, stub.Calls);
        }
        finally { home.Close(); }
    }

    [Fact]
    public void DiagnosticStringsExcludeCredentialsAndEmail()
    {
        var saved = new Preferences(Secret: "cloud-private", MyMemoryEmail: "private@example.org",
            Groq: new("ai-private", 23), LmStudio: new(1234, "test", "token-private"));
        Assert.DoesNotContain("private", saved.ToString());
        Assert.DoesNotContain("private", saved.Ai(Engine.Groq).ToString());
        Assert.DoesNotContain("private", saved.Server(Engine.LmStudio).ToString());
    }

    [AvaloniaFact]
    public void RemovingEmailDuringTemporaryFallbackPreservesTheSavedProvider()
    {
        using var platform = new Platform(); // Cannot unlock the saved key in this session.
        var stored = new Preferences(8, Engine.GoogleCloud, "protected", MyMemoryEmail: "old@example.org",
            AcceptedTerms: Engine.GoogleCloud.Revision());
        stored.Save(FileName);
        var home = new MainWindow(platform, FileName);
        try
        {
            home.Show();
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            Click(home, "ModePicker");
            Find<ComboBox>(home, "ProviderPicker").SelectedItem = Engine.MyMemory;
            Click(home, "RemoveEmail");
            Click(home, "ConfirmRemoval");
            Assert.Equal(stored with { MyMemoryEmail = "" }, Preferences.Load(FileName));
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "QuickProvider").SelectedItem);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task ProviderChangeDropsALateFrameAndAllowsANewSelection()
    {
        using var platform = new Platform();
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Prueba"));
        using var http = new HttpClient(stub);
        new Preferences(8, OtherAcceptedTerms: [Engine.MyMemory.Revision()!]).Save(FileName);
        var home = new MainWindow(platform, FileName, new Pipeline(folder.Path, http));
        try
        {
            home.Show();
            home.Capture(false);
            var token = platform.Pending;
            Find<ComboBox>(home, "QuickProvider").SelectedItem = Engine.MyMemory;
            using var stale = Sample();
            platform.Frame.SetResult(stale);
            for (int i = 0; i < 200 && stale.Handle != 0; i++) await Task.Delay(10, Stop);
            Assert.True(token.IsCancellationRequested);
            Assert.Equal(0, stale.Handle);
            Assert.False(Find<Button>(home, "RepeatButton").IsEnabled);
            Assert.Equal(0, stub.Calls);

            platform.Frame = new(TaskCreationOptions.RunContinuationsAsynchronously);
            home.Capture(false);
            platform.Frame.SetResult(Sample());
            for (int i = 0; i < 400 && stub.Calls == 0; i++) await Task.Delay(10, Stop);
            Assert.Equal(1, stub.Calls);
            Assert.True(Find<Button>(home, "RepeatButton").IsEnabled);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task RevokingPermissionDuringRepeatCancelsThePendingCapture()
    {
        using var platform = new Platform();
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Prueba"));
        using var http = new HttpClient(stub);
        new Preferences(8, Engine.MyMemory, AcceptedTerms: Engine.MyMemory.Revision()).Save(FileName);
        var home = new MainWindow(platform, FileName, new Pipeline(folder.Path, http));
        try
        {
            home.Show();
            home.Capture(false);
            platform.Frame.SetResult(Sample());
            for (int i = 0; i < 400 && stub.Calls == 0; i++) await Task.Delay(10, Stop);
            Assert.Equal(1, stub.Calls);
            var previous = platform.Pending;
            platform.Frame = new(TaskCreationOptions.RunContinuationsAsynchronously);
            home.Capture(true);
            for (int i = 0; i < 50 && platform.Pending == previous; i++) await Task.Delay(10, Stop);
            var token = platform.Pending;
            Click(home, "ModePicker");
            Find<CheckBox>(home, "Consent").IsChecked = false;
            Find<ComboBox>(home, "ProviderPicker").SelectedItem = Engine.Local;
            Click(home, "SaveButton");
            using var frame = Sample();
            platform.Frame.SetResult(frame);
            for (int i = 0; i < 200 && frame.Handle != 0; i++) await Task.Delay(10, Stop);
            Assert.True(token.IsCancellationRequested);
            Assert.Equal(0, frame.Handle);
            Assert.False(Preferences.Load(FileName).HasAccepted(Engine.MyMemory));
            Assert.Equal(1, stub.Calls);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task GoogleLimitIsSavedTogetherWithTheKeyEvenWhenInactive()
    {
        using var platform = new Platform();
        using var stub = new ProviderStub(_ => throw new InvalidOperationException("Unexpected HTTP"));
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http);
        var home = new MainWindow(platform, FileName, pipe);
        try
        {
            home.Show();
            Click(home, "ModePicker");
            var picker = Find<ComboBox>(home, "ProviderPicker");
            picker.SelectedItem = Engine.GoogleCloud;
            Find<TextBox>(home, "ApiKey").Text = "session-key";
            Find<TextBox>(home, "LimitInput").Text = "5";
            Find<CheckBox>(home, "Consent").IsChecked = true;
            picker.SelectedItem = Engine.Local;
            Click(home, "SaveButton");
            Find<ComboBox>(home, "QuickProvider").SelectedItem = Engine.GoogleCloud;
            var saved = Preferences.Load(FileName);
            Assert.Equal(Engine.GoogleCloud, saved.Engine);
            Assert.Equal(5, saved.MonthlyLimit);
            var result = await pipe.TranslateAsync(["Continue"], saved.Engine, "session-key", saved.MonthlyLimit, Stop);
            Assert.Equal(Engine.Local, result.Provider);
            Assert.Equal(0, stub.Calls);
        }
        finally { home.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(Engine.GoogleCloud)]
    [InlineData(Engine.OpenAI)]
    [InlineData(Engine.MyMemory)]
    public void InvalidHiddenFieldsBlockTheWholeSave(Engine mode)
    {
        using var platform = new Platform();
        new Preferences(8, MonthlyLimit: 15).Save(FileName);
        var original = File.ReadAllText(FileName);
        var home = new MainWindow(platform, FileName);
        try
        {
            home.Show();
            Click(home, "ModePicker");
            var picker = Find<ComboBox>(home, "ProviderPicker");
            picker.SelectedItem = mode;
            var ai = Find<AiEditor>(home, "OpenAIFields");
            if (mode == Engine.OpenAI) ai.FindControl<TextBox>("Secret")!.Text = "session-key";
            if (mode == Engine.GoogleCloud) Find<TextBox>(home, "ApiKey").Text = "session-key";
            var input = mode switch
            {
                Engine.GoogleCloud => Find<TextBox>(home, "LimitInput"),
                Engine.OpenAI => ai.FindControl<TextBox>("DailyLimit")!,
                _ => Find<TextBox>(home, "MemoryEmail")
            };
            input.Text = "invalid";
            Find<CheckBox>(home, "Consent").IsChecked = true;
            picker.SelectedItem = Engine.Local;
            Click(home, "SaveButton");
            Assert.Equal(original, File.ReadAllText(FileName));
            Assert.True(Find<TextBlock>(home, "SettingsError").IsEffectivelyVisible);
            Assert.Equal(mode, picker.SelectedItem);
            Click(home, "CancelButton");
            Assert.Single(Find<ComboBox>(home, "QuickProvider").Items);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void ShortcutRepairPreservesOtherPreferences()
    {
        using var platform = new Platform();
        var original = new Preferences(8, Engine.MyMemory, "protected", 135, "demo@example.org",
            AcceptedTerms: Engine.MyMemory.Revision());
        original.Save(FileName);
        var home = new MainWindow(platform, FileName);
        try
        {
            home.Show();
            Click(home, "SettingsButton");
            (original with { Key = 0 }).Save(FileName);
            Find<ComboBox>(home, "KeyChoice").SelectedItem = "F9";
            Click(home, "SaveGeneralButton");
            Assert.Equal(original with { Key = 9 }, Preferences.Load(FileName));
        }
        finally { home.Close(); }
    }

    [Fact]
    public void InvalidKeyOnDiskDoesNotDiscardValidFields()
    {
        File.WriteAllText(FileName, """{"Key":"bad","Secret":"protected","MonthlyLimit":75,"Engine":3}""");
        Assert.Equal(new Preferences(7, Engine.MyMemory, "protected", 75), Preferences.Load(FileName));
    }

    [AvaloniaFact]
    public void InvalidJsonStartsLocalAndIsPreservedOnExplicitSave()
    {
        using var platform = new Platform();
        const string source = """{"Key":9,"Engine":3,"AcceptedTerms":"1/MyMemory","Secret":""";
        File.WriteAllText(FileName, source);
        var home = new MainWindow(platform, FileName);
        try
        {
            home.Show();
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            Assert.Equal(source, File.ReadAllText(FileName));
            Click(home, "SettingsButton");
            Find<ComboBox>(home, "KeyChoice").SelectedItem = "F9";
            Click(home, "SaveGeneralButton");
            Assert.Equal(9, Preferences.Load(FileName).Key);
            Assert.Equal(source, File.ReadAllText(Assert.Single(Directory.GetFiles(folder.Path, "settings.json.damaged-*"))));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void GeneralDoesNotOverwriteAFileRecoveredWhileTheWindowWasOpen()
    {
        using var platform = new Platform();
        File.WriteAllText(FileName, "{");
        var home = new MainWindow(platform, FileName);
        try
        {
            home.Show();
            Click(home, "SettingsButton");
            var recovered = new Preferences(8, Engine.MyMemory, "protected", 23, "demo@example.org",
                AcceptedTerms: Engine.MyMemory.Revision());
            recovered.Save(FileName);
            Find<ComboBox>(home, "KeyChoice").SelectedItem = "F9";
            Click(home, "SaveGeneralButton");
            Assert.Equal(recovered, Preferences.Load(FileName));
            Assert.True(Find<TextBlock>(home, "GeneralError").IsEffectivelyVisible);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void GeneralAbortsWhenExistingPreferencesCannotBeRead()
    {
        using var platform = new Platform();
        var original = new Preferences(8, Engine.MyMemory, MonthlyLimit: 135, AcceptedTerms: Engine.MyMemory.Revision());
        original.Save(FileName);
        var home = new MainWindow(platform, FileName);
        try
        {
            home.Show();
            Click(home, "SettingsButton");
            Find<ComboBox>(home, "KeyChoice").SelectedItem = "F9";
            using (var occupied = new FileStream(FileName, FileMode.Open, FileAccess.Write, FileShare.None))
                Click(home, "SaveGeneralButton");
            Assert.True(Find<TextBlock>(home, "GeneralError").IsEffectivelyVisible);
            Assert.Equal(original, Preferences.Load(FileName));
        }
        finally { home.Close(); }
    }

    sealed class TokenOnly : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            bool ok = request.Headers.Authorization?.Parameter == "session-only";
            return Task.FromResult(new HttpResponseMessage(ok ? HttpStatusCode.OK : HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("""{"models":[{"type":"llm","key":"studio-small"}]}""")
            });
        }
    }

    [AvaloniaFact]
    public async Task StudioThatRequiredSessionTokenMustNotLookReadyAfterRestart()
    {
        using var platform = new Platform();
        using var http = new HttpClient(new TokenOnly());
        var main = new MainWindow(platform, FileName, new Pipeline(folder.Path, http));
        try
        {
            main.Show();
            Click(main, "ModePicker");
            Find<ComboBox>(main, "ProviderPicker").SelectedItem = Engine.LmStudio;
            var studio = Find<ServerEditor>(main, "StudioFields");
            studio.FindControl<TextBox>("Token")!.Text = "session-only";
            var refresh = studio.FindControl<Button>("RefreshModels")!;
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; !refresh.IsEnabled && i < 100; i++) await Task.Delay(10, Stop);
            var models = studio.FindControl<ComboBox>("Models")!;
            Assert.Equal(1, models.ItemCount);
            models.SelectedIndex = 0;
            Click(main, "SaveButton");
            Assert.Equal(Engine.LmStudio, Preferences.Load(FileName).Engine);
            Assert.DoesNotContain("session-only", File.ReadAllText(FileName));
        }
        finally { main.Close(); }
        var again = new MainWindow(platform, FileName, new Pipeline(folder.Path, http));
        try
        {
            again.Show();
            var active = Find<ComboBox>(again, "QuickProvider");
            Assert.DoesNotContain(Engine.LmStudio, active.Items.Cast<Engine>());
            Assert.Equal(Engine.Local, active.SelectedItem);
            Assert.Contains("token", Find<TextBlock>(again, "Hint").Text);
            Assert.Equal("studio-small", Preferences.Load(FileName).Server(Engine.LmStudio).Model);
            Click(again, "ModePicker");
            Find<ComboBox>(again, "ProviderPicker").SelectedItem = Engine.LmStudio;
            Assert.False(Find<ServerEditor>(again, "StudioFields").FindControl<Button>("RemoveToken")!.IsVisible);
        }
        finally { again.Close(); }
    }

    [Theory]
    [InlineData(Engine.GoogleCloud, 504)]
    [InlineData(Engine.GoogleCloud, 502)]
    [InlineData(Engine.GoogleCloud, 500)]
    [InlineData(Engine.MyMemory, 504)]
    [InlineData(Engine.MyMemory, 408)]
    [InlineData(Engine.OpenRouter, 504)]
    [InlineData(Engine.OpenAI, 504)]
    public async Task AmbiguousHttpFailureKeepsReservationAfterRestart(Engine mode, int code)
    {
        using var stub = new ProviderStub(_ => new((HttpStatusCode)code) { Content = new StringContent("private") });
        using var http = new HttpClient(stub);
        await using (var pipe = new Pipeline(folder.Path, http))
        {
            var error = await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
                pipe.TranslateAsync(["Continue"], mode, "demo", 10, Stop));
            Assert.DoesNotContain("private", error.Message);
            Assert.Contains("reserva", error.Message);
        }
        await using var again = new Pipeline(folder.Path, http);
        var usage = mode switch
        {
            Engine.MyMemory => again.MyMemoryUsage(""),
            Engine.GoogleCloud => again.Usage(10),
            _ => again.AiUsage(mode, 10)
        };
        Assert.Equal(mode.IsAi() ? 1 : 8, usage?.Used);
        Assert.Equal(1, stub.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task IncompleteGoogleBatchIsNotPresentedOrCached(string? missing)
    {
        int calls = 0;
        using var stub = new ProviderStub(_ => new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                data = new
                {
                    translations = ++calls == 1
                ? new[] { new { translatedText = "Hola" }, new { translatedText = missing! } }
                : new[] { new { translatedText = "Saludos" } }
                }
            })
        });
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            pipe.TranslateAsync(["Hello", "Goodbye"], Engine.GoogleCloud, "demo", 100, Stop));
        Assert.Equal(12, pipe.Usage(100)?.Used);
        var result = await pipe.TranslateAsync(["Hello"], Engine.GoogleCloud, "demo", 100, Stop);
        Assert.False(result.Cached);
        Assert.Equal("Saludos", result.Text);
        Assert.Equal(2, calls);
    }

    public void Dispose() => folder.Dispose();
}
