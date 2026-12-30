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
    public void QuickProviderShowsOnlyConfiguredAndAuthorizedTranslators()
    {
        using var folder = new TestFolder();
        using var vault = new FakeVault();
        string file = Path.Combine(folder.Path, "settings.json");
        var saved = new Preferences(8, Secret: vault.Protect("google"),
            Gemini: new(vault.Protect("gemini"), 15), Groq: new(vault.Protect("groq"), 20),
            OpenRouter: new("unreadable", 40), OpenAI: new(vault.Protect("openai"), 30),
            Ollama: new(0, "invalid-port"), LmStudio: new(1234, "qwen"))
            .WithConsents(Engine.MyMemory, new HashSet<Engine> { Engine.MyMemory, Engine.GoogleCloud,
                Engine.Gemini, Engine.OpenRouter, Engine.OpenAI });
        saved.Save(file);
        string original = File.ReadAllText(file);
        using var stub = new ProviderStub(_ => throw new InvalidOperationException());
        using var http = new HttpClient(stub);
        var home = new MainWindow(vault, file, new Pipeline(folder.Path, http));
        try
        {
            home.Show();
            var picker = Find<ComboBox>(home, "QuickProvider");
            Assert.NotNull(picker);
            var expected = new List<Engine> { Engine.Local, Engine.LmStudio, Engine.GoogleCloud, Engine.MyMemory };
            if (ProviderPolicy.ProfessionalGemini) expected.Add(Engine.Gemini);
            expected.Add(Engine.OpenAI);
            Assert.Equal(expected, picker.Items.Cast<Engine>());
            Assert.Equal(Engine.MyMemory, picker.SelectedItem);
            Assert.Equal(original, File.ReadAllText(file));
            Snapshot(home, "quick-provider");
            Press(home, "ModePicker");
            Assert.Equal(Enum.GetValues<Engine>().Length, Find<ComboBox>(home, "ProviderPicker").ItemCount);
            ChooseProvider(home, Engine.Groq);
            Accept(home);
            Press(home, "CancelButton");
            Assert.Equal(expected, picker.Items.Cast<Engine>());
            Assert.Equal(0, stub.Calls);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task QuickProviderSwitchPersistsAndRefreshesHomeWithoutContactingProviders()
    {
        using var folder = new TestFolder();
        using var vault = new FakeVault();
        string file = Path.Combine(folder.Path, "settings.json");
        var accepted = new HashSet<Engine> { Engine.GoogleCloud, Engine.OpenRouter, Engine.MyMemory };
        var saved = new Preferences(8, Secret: vault.Protect("google"), MonthlyLimit: 42000,
            OpenRouter: new(vault.Protect("router"), 42), Ollama: new(11434, "my-model"))
            .WithConsents(Engine.MyMemory, accepted);
        saved.Save(file);
        using var stub = new ProviderStub(_ => throw new InvalidOperationException());
        using var http = new HttpClient(stub);
        var home = new MainWindow(vault, file, new Pipeline(folder.Path, http));
        try
        {
            home.Show();
            var picker = Find<ComboBox>(home, "QuickProvider");
            Assert.NotNull(picker);
            var profile = Find<ComboBox>(home, "QuickProfile").SelectedItem;
            picker.SelectedItem = Engine.GoogleCloud;
            await ExpectUsage(home, "42.000");
            Assert.True(Find<Image>(home, "GoogleAction").IsEffectivelyVisible);
            picker.SelectedItem = Engine.Ollama;
            Assert.False(Find<Image>(home, "GoogleAction").IsEffectivelyVisible);
            Assert.False(Find<Border>(home, "UsagePanel").IsEffectivelyVisible);
            Assert.Contains("my-model", Find<TextBlock>(home, "ActiveModel").Text);
            picker.SelectedItem = Engine.Local;
            Assert.False(Find<TextBlock>(home, "ActiveModel").IsVisible);
            Assert.Equal(Engine.Local, Preferences.Load(file).Engine);
            picker.SelectedItem = Engine.OpenRouter;
            await ExpectUsage(home, "42 solicitudes");
            Assert.Equal(profile, Find<ComboBox>(home, "QuickProfile").SelectedItem);
            Assert.False(Find<Control>(home, "Settings").IsVisible);
            var updated = Preferences.Load(file);
            Assert.Equal(Engine.OpenRouter, updated.Engine);
            Assert.True(accepted.SetEquals(updated.AcceptedProviders()));
            Assert.Equal(saved.OpenRouter, updated.OpenRouter);
            Assert.Equal(saved.Secret, updated.Secret);
            Assert.Equal(saved.Key, updated.Key);
            Assert.Equal(0, stub.Calls);
        }
        finally { home.Close(); }
        var again = new MainWindow(vault, file, new Pipeline(folder.Path, http));
        try
        {
            again.Show();
            Assert.Equal(Engine.OpenRouter, Find<ComboBox>(again, "QuickProvider").SelectedItem);
            Press(again, "ModePicker");
            Assert.Equal(Engine.OpenRouter, Find<ComboBox>(again, "ProviderPicker").SelectedItem);
            Assert.True(Find<CheckBox>(again, "Consent").IsChecked);
        }
        finally { again.Close(); }
    }

    [AvaloniaFact]
    public void QuickProviderTracksSessionKeysRevocationAndRestart()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        string file = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(file);
        var home = new MainWindow(platform, file);
        try
        {
            home.Show();
            var picker = Find<ComboBox>(home, "QuickProvider");
            Assert.NotNull(picker);
            void SaveGoogle()
            {
                Press(home, "ModePicker");
                ChooseProvider(home, Engine.GoogleCloud);
                Find<TextBox>(home, "ApiKey").Text = "session-key";
                Accept(home);
                Press(home, "SaveButton");
            }
            SaveGoogle();
            Assert.Equal(Engine.GoogleCloud, picker.SelectedItem);
            picker.SelectedItem = Engine.MyMemory;
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.GoogleCloud);
            Press(home, "RemoveGoogleKey");
            Press(home, "ConfirmRemoval");
            Press(home, "CancelButton");
            Assert.Equal(new[] { Engine.Local, Engine.MyMemory }, picker.Items.Cast<Engine>());
            SaveGoogle();
            Assert.Equal(Engine.GoogleCloud, picker.SelectedItem);
        }
        finally { home.Close(); }
        var again = new MainWindow(platform, file);
        try
        {
            again.Show();
            var picker = Find<ComboBox>(again, "QuickProvider");
            Assert.Equal(new[] { Engine.Local, Engine.MyMemory }, picker.Items.Cast<Engine>());
            Assert.Equal(Engine.Local, picker.SelectedItem);
            Assert.Contains("clave", Find<TextBlock>(again, "Hint").Text);
            Assert.Equal(Engine.GoogleCloud, Preferences.Load(file).Engine);
            picker.SelectedItem = Engine.MyMemory;
            Assert.True(Preferences.Load(file).HasAccepted(Engine.GoogleCloud));
        }
        finally { again.Close(); }
    }

    [AvaloniaFact]
    public void QuickProviderKeepsThePreviousSelectionWhenSavingFails()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        string file = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(file);
        Directory.CreateDirectory(file + ".tmp");
        var home = new MainWindow(platform, file);
        try
        {
            home.Show();
            var picker = Find<ComboBox>(home, "QuickProvider");
            Assert.NotNull(picker);
            picker.SelectedItem = Engine.Local;
            Assert.Equal(Engine.MyMemory, picker.SelectedItem);
            Assert.Equal(Engine.MyMemory, Preferences.Load(file).Engine);
            Assert.True(Find<Border>(home, "UsagePanel").IsVisible);
            Assert.True(Find<TextBlock>(home, "QuickProviderError").IsEffectivelyVisible);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void ProviderConsentSurvivesSwitchingAndRestartWithoutAuthorizingOtherServices()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        string file = Path.Combine(folder.Path, "settings.json");
        // Settings from 3.16.0 only have an acceptance for the active provider.
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(file);
        var home = new MainWindow(platform, file);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            var consent = Find<CheckBox>(home, "Consent");
            Assert.True(consent.IsChecked);
            ChooseProvider(home, Engine.GoogleCloud);
            Assert.False(consent.IsChecked);
            Find<TextBox>(home, "ApiKey").Text = "test-key";
            Accept(home);
            Press(home, "SaveButton");
            Assert.Equal(Engine.GoogleCloud, Preferences.Load(file).Engine);
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.MyMemory);
            Assert.True(consent.IsChecked);
            Press(home, "SaveButton");
            Assert.Equal(Engine.MyMemory, Preferences.Load(file).Engine);
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.Local);
            Press(home, "SaveButton");
            home.Close();

            home = new MainWindow(platform, file);
            home.Show();
            Press(home, "ModePicker");
            Assert.Equal(Engine.Local, Find<ComboBox>(home, "ProviderPicker").SelectedItem);
            foreach (var mode in new[] { Engine.MyMemory, Engine.GoogleCloud, Engine.OpenAI, Engine.OpenRouter })
            {
                ChooseProvider(home, mode);
                Assert.Equal(mode is Engine.MyMemory or Engine.GoogleCloud, Find<CheckBox>(home, "Consent").IsChecked);
            }
            ChooseProvider(home, Engine.GoogleCloud);
            Press(home, "SaveButton");
            Assert.Equal(Engine.GoogleCloud, Preferences.Load(file).Engine);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void ProviderConsentIgnoresOutdatedAndUnrelatedModelRevisions()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        string file = Path.Combine(folder.Path, "settings.json");
        new Preferences(8, Engine.Local, AcceptedTerms: Engine.OpenAI.Revision(),
            OtherAcceptedTerms: ["1/OpenRouter/obsolete-model", Engine.MyMemory.Revision()!]).Save(file);
        var home = new MainWindow(platform, file);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            var consent = Find<CheckBox>(home, "Consent");
            ChooseProvider(home, Engine.MyMemory);
            Assert.True(consent.IsChecked);
            ChooseProvider(home, Engine.OpenRouter);
            Assert.False(consent.IsChecked);
            ChooseProvider(home, Engine.OpenAI);
            Assert.False(consent.IsChecked);
            ChooseProvider(home, Engine.MyMemory);
            Press(home, "SaveButton");
            Assert.Equal(Engine.MyMemory, Preferences.Load(file).Engine);
            Assert.DoesNotContain("obsolete-model", File.ReadAllText(file));
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void ProviderConsentDraftsRespectUncheckingCancelAndFailedSave()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        string file = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(file);
        var original = File.ReadAllText(file);
        var home = new MainWindow(platform, file);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            var consent = Find<CheckBox>(home, "Consent");
            consent.IsChecked = false;
            ChooseProvider(home, Engine.Groq);
            Assert.False(consent.IsChecked);
            Accept(home);
            ChooseProvider(home, Engine.MyMemory);
            Assert.False(consent.IsChecked);
            Press(home, "SaveButton");
            Assert.Contains("condiciones", Find<TextBlock>(home, "SettingsError").Text);
            ChooseProvider(home, Engine.Groq);
            Assert.True(consent.IsChecked);
            Press(home, "SaveButton");
            Assert.Contains("clave", Find<TextBlock>(home, "SettingsError").Text);
            Press(home, "CancelButton");
            Assert.Equal(original, File.ReadAllText(file));
            Press(home, "ModePicker");
            Assert.True(consent.IsChecked);
            ChooseProvider(home, Engine.Groq);
            Assert.False(consent.IsChecked);
            ChooseProvider(home, Engine.MyMemory);
            consent.IsChecked = false;
            ChooseProvider(home, Engine.Local);
            Press(home, "SaveButton");
            Assert.Equal(Engine.Local, Assert.Single(Find<ComboBox>(home, "QuickProvider").Items.Cast<Engine>()));
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.MyMemory);
            Assert.False(consent.IsChecked);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void ProviderConsentKeyRemovalRevokesOnlyThatProviderAndDoesNotSaveDrafts()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        string file = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.GoogleCloud, platform.Protect("google-test"))).Save(file);
        var home = new MainWindow(platform, file);
        try
        {
            home.Show();
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.MyMemory);
            Accept(home);
            Press(home, "SaveButton");
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.OpenAI);
            Accept(home);
            ChooseProvider(home, Engine.GoogleCloud);
            var consent = Find<CheckBox>(home, "Consent");
            Assert.True(consent.IsChecked);
            PressRemoval(home, "Borrar clave");
            Press(home, "ConfirmRemoval");
            Assert.False(consent.IsChecked);
            Press(home, "CancelButton");
            Press(home, "ModePicker");
            Assert.True(consent.IsChecked);
            ChooseProvider(home, Engine.GoogleCloud);
            Assert.False(consent.IsChecked);
            ChooseProvider(home, Engine.OpenAI);
            Assert.False(consent.IsChecked);
        }
        finally { home.Close(); }
    }
}
