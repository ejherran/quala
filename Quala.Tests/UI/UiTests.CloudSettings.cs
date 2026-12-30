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
    public async Task MyMemoryEmailIsOptionalAndDoesNotReplaceGoogleSettings()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        string path = Path.Combine(folder.Path, "settings.json");
        new Preferences(8, Engine.GoogleCloud, "protected-key", 410000).Save(path);
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.MyMemory);
            Assert.False(Find<StackPanel>(home, "ApiFields").IsVisible);
            Assert.True(Find<StackPanel>(home, "MemoryFields").IsVisible);
            Assert.Contains("5.000", Find<TextBlock>(home, "MemoryLimitHelp").Text);
            Snapshot(home,"mymemory");
            Find<TextBox>(home, "MemoryEmail").Text = "invalid";
            Press(home,"SaveButton");
            Assert.Contains("correo válido", Find<TextBlock>(home, "SettingsError").Text);
            Assert.Equal(Engine.GoogleCloud, Preferences.Load(path).Engine);
            Find<TextBox>(home,"MemoryEmail").Text = "  me+games@example.org  ";
            Assert.Contains("50.000", Find<TextBlock>(home, "MemoryLimitHelp").Text);
            Assert.Contains("40.000", Find<TextBlock>(home, "MemoryLimitHelp").Text);
            Accept(home);
            Press(home, "SaveButton");
            Assert.Equal(Confirmed(new Preferences(8, Engine.MyMemory, "protected-key", 410000, "me+games@example.org")),
                         Preferences.Load(path));
            Assert.Equal(Engine.MyMemory, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            Assert.True(Find<Border>(home, "UsagePanel").IsVisible);
            Assert.Equal("MyMemory · Hoy", Find<TextBlock>(home, "UsageTitle").Text);
            await ExpectUsage(home, "0 de 50.000");
            Press(home, "ModePicker");
            Assert.Equal("me+games@example.org", Find<TextBox>(home, "MemoryEmail").Text);
            Find<TextBox>(home, "MemoryEmail").Text = "";
            Press(home, "SaveButton");
            Assert.Equal(Confirmed(new Preferences(8, Engine.MyMemory, "protected-key", 410000)), Preferences.Load(path));
            await ExpectUsage(home, "0 de 5.000");
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task MyMemoryCardShowsTheActualTranslatorAfterQuota()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var stub = new ProviderStub(req => req.RequestUri!.Query.Contains("Continue")
            ? ProviderStub.Translation("Continuar") : new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests));
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new PixelRect(40,60,490,90), Engine.MyMemory, "secret", platform, pipeline);
        try
        {
            card.Show();
            await card.Display("Continue");
            Assert.Equal("MyMemory · 0 %", Find<TextBlock>(card,"Provider").Text);
            Assert.Equal("Continuar", Find<TextBox>(card,"Spanish").Text);
            Assert.False(Find<Border>(card,"Notice").IsVisible);
            await card.Display("NEW GAME");
            Assert.Equal("Modo local", Find<TextBlock>(card,"Provider").Text);
            Assert.Equal("Nueva partida", Find<TextBox>(card,"Spanish").Text);
            Assert.Contains("MyMemory", Find<TextBlock>(card,"NoticeText").Text);
            Assert.True(Find<Border>(card,"Notice").IsVisible);
            Assert.False(Find<Button>(card, "LocalButton").IsVisible);
            Snapshot(card,"mymemory-local");
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public async Task ClosingAndReopeningRestoresBothCountersAfterChangingProvider()
    {
        using var folder = new TestFolder();
        string settings = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(settings);
        using var platform = new FakeVault();
        using var memory = new HttpClient(new ProviderStub(_ => ProviderStub.Translation("Continuar")));
        using var google = new HttpClient(new SimulatedGoogle());
        var token = TestContext.Current.CancellationToken;

        var home = new MainWindow(platform, settings);
        try
        {
            home.Show();
            await using (var pipe = new Pipeline(folder.Path, memory))
                await pipe.TranslateAsync(["Continue"], Engine.MyMemory, "", 450000, token);
            await using (var pipe = new Pipeline(folder.Path, google))
                await pipe.TranslateAsync(["Exit"], Engine.GoogleCloud, "test-key", 450000, token);
        }
        finally { home.Close(); }

        var reopened = new MainWindow(platform, settings);
        try
        {
            reopened.Show();
            await ExpectUsage(reopened, "8 de 5.000");
            Press(reopened, "ModePicker");
            ChooseProvider(reopened, Engine.GoogleCloud);
            Find<TextBox>(reopened, "ApiKey").Text = "test-key";
            Accept(reopened);
            Press(reopened, "SaveButton");
            await ExpectUsage(reopened, "4 de 450.000");
        }
        finally { reopened.Close(); }

        var again = new MainWindow(platform, settings);
        try
        {
            again.Show();
            await ExpectUsage(again, "4 de 450.000");
            var picker = Find<ComboBox>(again, "QuickProvider");
            picker.SelectedItem = Engine.MyMemory;
            await ExpectUsage(again, "8 de 5.000");
            picker.SelectedItem = Engine.GoogleCloud;
            await ExpectUsage(again, "4 de 450.000");
            Press(again, "ModePicker");
            ChooseProvider(again, Engine.MyMemory);
            Accept(again);
            Press(again, "SaveButton");
            await ExpectUsage(again, "8 de 5.000");
        }
        finally { again.Close(); }
    }

    [AvaloniaFact]
    public async Task AiSettingsKeepCredentialsSeparateAcrossReopenAndCancel()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        string path = Path.Combine(folder.Path, "settings.json");
        string cloud = platform.Protect("cloud-credential");
        new Preferences(8, Engine.GoogleCloud, cloud, 12345, "test@example.org").Save(path);
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            var groq = Find<AiEditor>(home,"GroqFields");
            var router = Find<AiEditor>(home,"RouterFields");
            var gemini = Find<AiEditor>(home,"GeminiFields");
            ChooseProvider(home, Engine.Gemini);
#if PROFESSIONAL_GEMINI
            Assert.True(gemini.IsVisible);
            Assert.False(groq.IsVisible);
            Assert.False(Find<StackPanel>(home,"ApiFields").IsVisible);
            Assert.Equal("", gemini.FindControl<TextBox>("Secret")!.Text);
            Assert.Equal("20", gemini.FindControl<TextBox>("DailyLimit")!.Text);
            Snapshot(home, "gemini");
            Press(home, "SaveButton");
            Assert.Contains("clave", Find<TextBlock>(home,"SettingsError").Text);
            gemini.FindControl<TextBox>("Secret")!.Text = "gemini-credential";
            gemini.FindControl<TextBox>("DailyLimit")!.Text = "0";
            Press(home, "SaveButton");
            Assert.Contains("solicitudes", Find<TextBlock>(home,"SettingsError").Text);
            gemini.FindControl<TextBox>("DailyLimit")!.Text = "33";
#else
            Assert.False(gemini.IsVisible);
            Assert.True(Find<TextBlock>(home, "Unavailable").IsVisible);
            Press(home, "SaveButton");
            Assert.Contains("profesional", Find<TextBlock>(home, "SettingsError").Text);
#endif
            ChooseProvider(home, Engine.Groq);
            Assert.Equal("", groq.FindControl<TextBox>("Secret")!.Text);
            groq.FindControl<TextBox>("Secret")!.Text = "groq-credential";
            Assert.Equal("100", groq.FindControl<TextBox>("DailyLimit")!.Text);
            Snapshot(home, "groq");
            ChooseProvider(home, Engine.OpenRouter);
            Assert.True(router.IsVisible);
            Assert.False(groq.IsVisible);
            Assert.Equal("openrouter.ai", Find<HyperlinkButton>(home, "ServiceTerms").NavigateUri!.Host);
            Assert.Equal("", router.FindControl<TextBox>("Secret")!.Text);
            router.FindControl<TextBox>("Secret")!.Text = "router-credential";
            Snapshot(home, "openrouter");
            Accept(home);
            Press(home, "SaveButton");
            var saved = Preferences.Load(path);
            Assert.Equal(Engine.OpenRouter, saved.Engine);
            Assert.Equal(cloud, saved.Secret);
            Assert.Equal("test@example.org", saved.MyMemoryEmail);
            Assert.Equal(12345, saved.MonthlyLimit);
            Assert.DoesNotContain("credential", File.ReadAllText(path));
            Assert.Equal("OpenRouter · Hoy", Find<TextBlock>(home, "UsageTitle").Text);
            await ExpectUsage(home, "0 de 50 solicitudes");
            Snapshot(home, "ai-meter");
        }
        finally { home.Close(); }

        var again = new MainWindow(platform, path);
        try
        {
            again.Show();
            Press(again, "ModePicker");
            Assert.Equal(Engine.OpenRouter, Find<ComboBox>(again, "ProviderPicker").SelectedItem);
            foreach (var id in new[] { "Groq", "Router" })
            {
                ChooseProvider(again, id == "Groq" ? Engine.Groq : Engine.OpenRouter);
                var editor = Find<AiEditor>(again, id + "Fields");
                Assert.Equal(id.ToLowerInvariant() + "-credential", editor.FindControl<TextBox>("Secret")!.Text);
            }
#if PROFESSIONAL_GEMINI
            ChooseProvider(again, Engine.Gemini);
            var key = Find<AiEditor>(again,"GeminiFields").FindControl<TextBox>("Secret")!;
            key.Text = "cancelled";
            Press(again, "CancelButton");
            Press(again, "ModePicker");
            ChooseProvider(again, Engine.Gemini);
            Assert.Equal("gemini-credential", key.Text);
            Accept(again);
            Press(again, "SaveButton");
            await ExpectUsage(again, "0 de 33 solicitudes");
#endif
        }
        finally { again.Close(); }
    }
}
