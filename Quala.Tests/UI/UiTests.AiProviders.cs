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
    public async Task OpenRouterPickerRemainsSelectedDuringTemporaryLocalFallback()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        using var stub = new ProviderStub(req => req.Method == HttpMethod.Get
            ? new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { Content = new StringContent("""{"data":{"free_model_daily_requests":{"remaining":48,"limit":50}}}""") }
            : new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests)
                { Content = new StringContent("""{"error":{"message":"temporarily rate-limited","code":429}}""") });
        using var http = new HttpClient(stub);
        string path = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.OpenRouter, OpenRouter: new(platform.Protect("router-key"), 50))).Save(path);
        var pipeline = new Pipeline(folder.Path, http);
        var home = new MainWindow(platform, path, pipeline);
        try
        {
            var result = await pipeline.TranslateAsync(["Continue"], Engine.OpenRouter, "router-key", 50,
                TestContext.Current.CancellationToken);
            Assert.Equal(Engine.Local, result.Provider);
            home.Show();
            Assert.Equal(Engine.OpenRouter, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            await ExpectUsage(home, "0 de 50");
            Assert.True(Find<Border>(home,"QuotaNotice").IsVisible);
            Assert.Contains("Modo local durante", Find<TextBlock>(home,"QuotaText").Text);
            Snapshot(home,"router-busy");
            Press(home,"ModePicker");
            var editor = Find<AiEditor>(home,"RouterFields");
            Assert.True(editor.FindControl<Grid>("RouterCheck")!.IsVisible);
            var button = editor.FindControl<Button>("QuotaButton")!;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; !button.IsEnabled && i < 50; i++)
                await Task.Delay(15, TestContext.Current.CancellationToken);
            Assert.Contains("48 de 50", editor.FindControl<TextBlock>("QuotaResult")!.Text);
            Snapshot(home,"router-quota");
            editor.FindControl<TextBox>("Secret")!.Text = "second-key";
            Assert.DoesNotContain("48 de 50", editor.FindControl<TextBlock>("QuotaResult")!.Text);
            Press(home,"SaveButton");
            await ExpectUsage(home, "0 de 50");
            Assert.False(Find<Border>(home,"QuotaNotice").IsVisible);
            Assert.Equal(Engine.OpenRouter, Find<ComboBox>(home, "QuickProvider").SelectedItem);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void OpenAiIsOptInWithSeparatePaymentWarningAndKey()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        string path = Path.Combine(folder.Path, "settings.json");
        var original = Confirmed(new Preferences(8, Engine.OpenRouter, OpenRouter: new(platform.Protect("router-key"), 45)));
        original.Save(path);
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            Assert.Equal(Engine.OpenRouter, Find<ComboBox>(home, "ProviderPicker").SelectedItem);
            ChooseProvider(home, Engine.OpenAI);
            var editor = Find<AiEditor>(home, "OpenAIFields");
            Assert.True(editor.IsVisible);
            Assert.False(editor.FindControl<Grid>("RouterCheck")!.IsVisible);
            Assert.Contains("API de pago", editor.FindControl<TextBlock>("Privacy")!.Text);
            Assert.Equal("https://platform.openai.com/api-keys", editor.FindControl<HyperlinkButton>("KeyLink")!.NavigateUri!.AbsoluteUri);
            Assert.True(editor.FindControl<HyperlinkButton>("BillingLink")!.IsVisible);
            Assert.Equal("", editor.FindControl<TextBox>("Secret")!.Text);
            Assert.Equal("50", editor.FindControl<TextBox>("DailyLimit")!.Text);
            Snapshot(home, "openai");
            Press(home, "SaveButton");
            Assert.Equal(original, Preferences.Load(path));
            editor.FindControl<TextBox>("Secret")!.Text = "openai-test";
            Accept(home);
            Press(home, "SaveButton");
            Assert.Equal(Engine.OpenAI, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            var saved = Preferences.Load(path);
            Assert.Equal(original.OpenRouter, saved.OpenRouter);
            Assert.Equal("openai-test", platform.Unprotect(saved.OpenAI!.Secret));
            Assert.DoesNotContain("openai-test", File.ReadAllText(path));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task AiSessionOnlyKeyAndDailyLimitAreClearInTheUi()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var stub = new ProviderStub(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) {
            Content = new StringContent("""{"choices":[{"message":{"content":"Continuar"},"finish_reason":"stop"}]}""")
        });
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new PixelRect(40,60,490,90), Engine.Groq, "test", platform, pipeline, 1);
        try
        {
            card.Show();
            await card.Display("Continue");
            Assert.Equal("Groq · 100 %", Find<TextBlock>(card, "Provider").Text);
            await card.Display("EXIT");
            Assert.Contains("Groq al 100 %", Find<TextBlock>(card, "Provider").Text);
            Assert.Contains("Límite diario", Find<TextBlock>(card, "NoticeText").Text);
            Assert.Equal(1, stub.Calls);
            Snapshot(card, "ai-local");
        }
        finally { card.Close(); }
        string path = Path.Combine(folder.Path, "settings.json");
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.Groq);
            var editor = Find<AiEditor>(home, "GroqFields");
            editor.FindControl<TextBox>("Secret")!.Text = "session-only-key";
            editor.FindControl<TextBox>("DailyLimit")!.Text = "1";
            Accept(home);
            Press(home, "SaveButton");
            Assert.Equal(Engine.Groq, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            await ExpectUsage(home, "1 de 1");
            Assert.Contains("Modo local", Find<TextBlock>(home,"UsageAlert").Text);
            Assert.Contains("medianoche", Find<TextBlock>(home,"UsageAlert").Text);
            Assert.DoesNotContain("session-only-key", File.ReadAllText(path));
            Press(home, "ModePicker");
            PressRemoval(home, "Borrar clave");
            Press(home, "ConfirmRemoval");
            Assert.Empty(editor.FindControl<TextBox>("Secret")!.Text!);
            Assert.Equal(Engine.Local, Preferences.Load(path).Engine);
            Assert.Empty(RemovalButtons(home));
        }
        finally { home.Close(); }
    }
}
