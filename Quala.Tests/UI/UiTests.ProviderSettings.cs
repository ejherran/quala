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
    public async Task LocalModelSelectionIsExplicitRefreshableAndSeparateForEachServer()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        string path = Path.Combine(folder.Path, "settings.json");
        bool removed = false;
        using var stub = new ProviderStub(req =>
        {
            Assert.Equal("127.0.0.1", req.RequestUri!.Host);
            Assert.Equal(HttpMethod.Get, req.Method);
            string data = req.RequestUri.AbsolutePath switch
            {
                "/api/tags" when removed => """{"models":[{"name":"new-model"}]}""",
                "/api/tags" => """{"models":[{"name":"first"},{"name":"second:custom"}]}""",
                "/api/v1/models" => """{"models":[{"type":"llm","key":"studio-small"},{"type":"llm","key":"studio-large"}]}""",
                _ => throw new InvalidOperationException()
            };
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(data) };
        });
        using var http = new HttpClient(stub);
        MainWindow OpenHome() => new(platform, path, new Pipeline(folder.Path, http));
        static async Task<ComboBox> Choices(ServerEditor editor)
        {
            var refresh = editor.FindControl<Button>("RefreshModels")!;
            for (int i = 0; !refresh.IsEnabled && i < 100; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            return editor.FindControl<ComboBox>("Models")!;
        }
        var home = OpenHome();
        try
        {
            home.Show();
            Press(home, "ModePicker");
            Assert.Equal(0, stub.Calls);
            ChooseProvider(home, Engine.Ollama);
            var editor = Find<ServerEditor>(home, "OllamaFields");
            var choices = await Choices(editor);
            Assert.Equal(2, choices.ItemCount);
            Assert.Null(choices.SelectedItem);
            Assert.False(Find<Border>(home, "OnlineNotice").IsVisible);
            Assert.False(editor.FindControl<TextBox>("Token")!.IsVisible);
            Press(home, "SaveButton");
            Assert.Contains("modelo", Find<TextBlock>(home, "SettingsError").Text);
            choices.SelectedIndex = 1;
            Snapshot(home, "ollama");
            Press(home, "SaveButton");
            Assert.Equal(Engine.Ollama, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            Assert.Contains("second:custom", Find<TextBlock>(home, "ActiveModel").Text);
            Assert.False(Find<Border>(home, "UsagePanel").IsVisible);
            Snapshot(home, "ollama-home");
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.LmStudio);
            editor = Find<ServerEditor>(home, "StudioFields");
            choices = await Choices(editor);
            Assert.Equal("1234", editor.FindControl<TextBox>("Port")!.Text);
            choices.SelectedIndex = 0;
            editor.FindControl<TextBox>("Port")!.Text = "5678";
            Assert.Null(choices.SelectedItem);
            editor.FindControl<TextBox>("Token")!.Text = "local-test-token";
            editor.FindControl<Button>("RefreshModels")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            choices = await Choices(editor);
            choices.SelectedIndex = 1;
            Snapshot(home, "studio");
            Press(home, "SaveButton");
            var saved = Preferences.Load(path);
            Assert.Equal(Engine.LmStudio, saved.Engine);
            Assert.Equal(new ServerOptions(11434, "second:custom"), saved.Ollama);
            Assert.Equal(5678, saved.LmStudio!.Port);
            Assert.Equal("studio-small", saved.LmStudio.Model);
            Assert.Equal("local-test-token", platform.Unprotect(saved.LmStudio.Secret));
            Assert.DoesNotContain("local-test-token", File.ReadAllText(path));
        }
        finally { home.Close(); }
        var again = OpenHome();
        try
        {
            again.Show();
            Assert.Equal(Engine.LmStudio, Find<ComboBox>(again, "QuickProvider").SelectedItem);
            Press(again, "ModePicker");
            var studio = Find<ServerEditor>(again, "StudioFields");
            Assert.Equal("studio-small", (await Choices(studio)).SelectedItem!.ToString());
            ChooseProvider(again, Engine.Ollama);
            var ollama = Find<ServerEditor>(again, "OllamaFields");
            Assert.Equal("second:custom", (await Choices(ollama)).SelectedItem!.ToString());
            removed = true;
            ollama.FindControl<Button>("RefreshModels")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var choices = await Choices(ollama);
            Assert.Null(choices.SelectedItem);
            Assert.Contains("ya no está", ollama.FindControl<TextBlock>("State")!.Text);
            Assert.Single(choices.Items);
            Press(again, "CancelButton");
            Assert.Equal(Engine.LmStudio, Preferences.Load(path).Engine);
        }
        finally { again.Close(); }
    }

    [AvaloniaFact]
    public async Task LocalServerFailureCanUseLightTranslatorWithoutSendingAgain()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var stub = new ProviderStub(_ => throw new HttpRequestException("private info"));
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new PixelRect(40,60,490,90), Engine.LmStudio, "", platform, pipeline,
            server: new ServerOptions(1234, "chosen-model"));
        try
        {
            card.Show();
            await card.Display("NEW GAME");
            Assert.Contains("LM Studio", Find<TextBlock>(card, "Status").Text);
            Assert.DoesNotContain("private info", Find<TextBlock>(card, "Status").Text);
            Assert.True(Find<Button>(card, "LocalButton").IsVisible);
            Press(card, "LocalButton");
            for (int i = 0; i < 200 && !Find<StackPanel>(card, "Translated").IsVisible; i++)
                await Task.Delay(15, TestContext.Current.CancellationToken);
            Assert.Equal("Nueva partida", Find<TextBox>(card, "Spanish").Text);
            Assert.Equal(1, stub.Calls);
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public void ProfessionalProfileCannotBeRestoredIntoPublicEdition()
    {
        using var folder = new TestFolder();
        using var vault = new FakeVault();
        string path = Path.Combine(folder.Path, "settings.json");
        var saved = Confirmed(new Preferences(8, Engine.Gemini, Gemini: new(vault.Protect("profile-key"), 23)));
        saved.Save(path);
        var home = new MainWindow(vault, path);
        try
        {
            home.Show();
#if PROFESSIONAL_GEMINI
            Assert.Equal(Engine.Gemini, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            Press(home, "ModePicker");
            Assert.True(Find<CheckBox>(home, "Consent").IsChecked);
            Assert.Contains("profesional", Find<TextBlock>(home, "ConsentText").Text);
#else
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            Assert.Contains("profesional", Find<TextBlock>(home, "Hint").Text);
            Press(home, "ModePicker");
            Assert.Empty(Find<AiEditor>(home, "GeminiFields").FindControl<TextBox>("Secret")!.Text!);
            Assert.DoesNotContain(home.GetVisualDescendants().OfType<CheckBox>(), c => c.IsEffectivelyVisible);
            ChooseProvider(home, Engine.Gemini);
#endif
            PressRemoval(home, "Borrar clave");
            Press(home, "ConfirmRemoval");
            Assert.Equal(new AiOptions("", 23), Preferences.Load(path).Gemini);
            Assert.Equal(Engine.Local, Preferences.Load(path).Engine);
        }
        finally { home.Close(); }
    }

    static IEnumerable<Button> RemovalButtons(Window home)
    {
        home.UpdateLayout();
        return home.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.Content is string text && text.StartsWith("Borrar ", StringComparison.Ordinal));
    }

    static void PressRemoval(Window home, string label)
    {
        var button = Assert.Single(RemovalButtons(home));
        Assert.Equal(label, button.Content);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    [AvaloniaFact]
    public void CredentialRemovalIsConfinedToTheSelectedProvider()
    {
        using var folder = new TestFolder();
        using var vault = new FakeVault();
        string path = Path.Combine(folder.Path, "settings.json");
        var saved = Confirmed(new Preferences(8, Engine.OpenAI, vault.Protect("google"), 23456, "me@example.org",
            new(vault.Protect("gemini"), 11), new(vault.Protect("groq"), 22),
            new(vault.Protect("router"), 33), new(vault.Protect("openai"), 44),
            Ollama: new(11434, "first"), LmStudio: new(1234, "second", vault.Protect("studio"))));
        saved.Save(path);
        using var http = new HttpClient(new ProviderStub(req => req.RequestUri!.AbsolutePath == "/api/tags"
            ? new(System.Net.HttpStatusCode.OK) { Content = new StringContent("""{"models":[{"name":"first"}]}""") }
            : new(System.Net.HttpStatusCode.ServiceUnavailable)));
        var home = new MainWindow(vault, path, new Pipeline(folder.Path, http));
        try
        {
            home.Show();
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.Ollama);
            Snapshot(home, "ollama-with-saved-keys");
            Assert.Empty(RemovalButtons(home));
            Assert.DoesNotContain(home.GetVisualDescendants().OfType<CheckBox>(), c => c.IsEffectivelyVisible);
            ChooseProvider(home, Engine.Local);
            Assert.Empty(RemovalButtons(home));
            ChooseProvider(home, Engine.Groq);
            PressRemoval(home, "Borrar clave");
            Assert.Contains("Groq", Find<TextBlock>(home, "RemovalQuestion").Text);
            Snapshot(home, "removal-confirmation");
            Press(home, "CancelRemoval");
            Assert.Equal(saved, Preferences.Load(path));
            PressRemoval(home, "Borrar clave");
            ChooseProvider(home, Engine.Ollama);
            Assert.False(Find<Button>(home, "ConfirmRemoval").IsEffectivelyVisible);
            Assert.Equal(saved, Preferences.Load(path));

            void Remove(Engine id, string label, Preferences expected)
            {
                ChooseProvider(home, id);
                Snapshot(home, "remove-" + id);
                PressRemoval(home, label);
                Assert.Equal(saved, Preferences.Load(path));
                Press(home, "ConfirmRemoval");
                Assert.Equal(expected, Preferences.Load(path));
                Assert.Empty(RemovalButtons(home));
                Press(home, "CancelButton");
                Press(home, "ModePicker");
                ChooseProvider(home, id);
                Assert.Empty(RemovalButtons(home));
                saved = expected;
            }
            Remove(Engine.MyMemory, "Borrar correo", saved with { MyMemoryEmail = "" });
            Remove(Engine.GoogleCloud, "Borrar clave", saved with { Secret = "" });
            Remove(Engine.LmStudio, "Borrar token", saved with { LmStudio = new(1234, "second") });
            Remove(Engine.Gemini, "Borrar clave", saved with { Gemini = new("", 11) });
            Remove(Engine.Groq, "Borrar clave", saved with { Groq = new("", 22) });
            Remove(Engine.OpenRouter, "Borrar clave", saved with { OpenRouter = new("", 33) });
            Remove(Engine.OpenAI, "Borrar clave", saved with { OpenAI = new("", 44), Engine = Engine.Local, AcceptedTerms = null });
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "QuickProvider").SelectedItem);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void FailedCredentialRemovalKeepsTheKeyAndActiveProvider()
    {
        using var folder = new TestFolder();
        using var vault = new FakeVault();
        string path = Path.Combine(folder.Path, "settings.json");
        var saved = Confirmed(new Preferences(8, Engine.GoogleCloud, vault.Protect("saved-key")));
        saved.Save(path);
        Directory.CreateDirectory(path + ".tmp");
        var home = new MainWindow(vault, path);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            PressRemoval(home, "Borrar clave");
            Press(home, "ConfirmRemoval");
            Assert.True(Find<TextBlock>(home, "RemovalError").IsVisible);
            Assert.Equal(saved, Preferences.Load(path));
            Press(home, "CancelRemoval");
            Press(home, "CancelButton");
            Press(home, "ModePicker");
            Assert.Equal(Engine.GoogleCloud, Find<ComboBox>(home, "ProviderPicker").SelectedItem);
            Assert.Equal("saved-key", Find<TextBox>(home, "ApiKey").Text);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void SavingAnotherProviderDoesNotDeleteHiddenCredentials()
    {
        using var folder = new TestFolder();
        using var vault = new FakeVault();
        string path = Path.Combine(folder.Path, "settings.json");
        var saved = new Preferences(8, Secret: vault.Protect("google"), MyMemoryEmail: "test@example.org",
            Groq: new(vault.Protect("groq"), 24), LmStudio: new(1234, "model", vault.Protect("token")));
        saved.Save(path);
        using var http = new HttpClient(new ProviderStub(_ => new(System.Net.HttpStatusCode.ServiceUnavailable)));
        var home = new MainWindow(vault, path, new Pipeline(folder.Path, http));
        try
        {
            home.Show();
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.GoogleCloud);
            Find<TextBox>(home, "ApiKey").Text = "";
            ChooseProvider(home, Engine.MyMemory);
            Find<TextBox>(home, "MemoryEmail").Text = "";
            ChooseProvider(home, Engine.Groq);
            Find<AiEditor>(home, "GroqFields").FindControl<TextBox>("Secret")!.Text = "";
            ChooseProvider(home, Engine.LmStudio);
            Find<ServerEditor>(home, "StudioFields").FindControl<TextBox>("Token")!.Text = "";
            ChooseProvider(home, Engine.Local);
            Press(home, "SaveButton");
            Assert.Equal(saved, Preferences.Load(path));
        }
        finally { home.Close(); }
    }
}
