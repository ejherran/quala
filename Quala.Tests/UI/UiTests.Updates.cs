// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Quala.Core;
using Quala.Desktop;
using Xunit;

namespace Quala.Tests;

public partial class UiTests
{
    sealed class PendingUpdate : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public CancellationToken Pending { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Pending = token;
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        }
    }

    [AvaloniaFact]
    public void PendingUpdateIsNotDuplicatedAndStopsWhenTheWindowCloses()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        string path = Path.Combine(folder.Path, "settings.json");
        new Preferences(CheckUpdatesOnStartup: true).Save(path);
        using var stub = new PendingUpdate();
        using var http = new HttpClient(stub);
        var home = new MainWindow(platform, path, updates: new GitHubUpdates(http));
        try
        {
            home.Show();
            Assert.True(Find<Button>(home, "CaptureButton").IsEnabled);
            Press(home, "SettingsButton");
            Assert.False(Find<Button>(home, "CheckUpdatesButton").IsEnabled);
            Press(home, "CheckUpdatesButton");
            Assert.Equal(1, stub.Calls);
            Assert.False(stub.Pending.IsCancellationRequested);
        }
        finally { home.Close(); }
        Assert.True(stub.Pending.IsCancellationRequested);
    }

    static HttpResponseMessage StableRelease(string tag) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($$"""{"tag_name":"{{tag}}","prerelease":false,"draft":false}""")
    };

    [AvaloniaFact]
    public void StoreSkipsEvenPreviouslyEnabledGitHubChecksAndProtectsEmail()
    {
        using var folder = new TestFolder();
        using var platform = new FakeVault { Store = true };
        string path = Path.Combine(folder.Path, "settings.json");
        new Preferences(CheckUpdatesOnStartup: true).Save(path);
        using var stub = new ProviderStub(_ => StableRelease("v99.0.1"));
        using var http = new HttpClient(stub);
        var home = new MainWindow(platform, path, updates: new GitHubUpdates(http));
        try
        {
            home.Show();
            Press(home, "SettingsButton");
            Assert.True(Find<Border>(home, "StoreUpdates").IsEffectivelyVisible);
            Assert.False(Find<Button>(home, "CheckUpdatesButton").IsEffectivelyVisible);
            Assert.False(Find<CheckBox>(home, "CheckOnStartup").IsEffectivelyVisible);
            Press(home, "CheckUpdatesButton");
            Assert.Equal(0, stub.Calls);
            Press(home, "AboutButton");
            Assert.Equal("https://github.com/ejherran/quala/issues",
                Find<HyperlinkButton>(home, "SupportLink").NavigateUri!.AbsoluteUri);
            Press(home, "ProviderButton");
            ChooseProvider(home, Engine.MyMemory);
            const string email = "test@example.org";
            Find<TextBox>(home, "MemoryEmail").Text = email;
            Accept(home);
            Press(home, "SaveButton");
            Press(home, "SettingsButton");
            Press(home, "SaveGeneralButton");
            Assert.DoesNotContain(email, File.ReadAllText(path));
            var restored = new PreferenceFile(path, platform);
            Assert.Equal(email, restored.Saved.MyMemoryEmail);
            Assert.Equal(Engine.MyMemory, restored.Saved.Engine);
            new ProviderSession(restored, platform, ProviderPolicy.Unavailable).RemoveCredential(Engine.MyMemory);
            Assert.Empty(new PreferenceFile(path, platform).Saved.MyMemoryEmail);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void UpdatesAreOptInAndDoNotSaveATemporaryShortcut()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        string path = Path.Combine(folder.Path, "settings.json");
        File.WriteAllText(path, """{"Key":7}""");
        using var stub = new ProviderStub(_ => StableRelease("v99.0.1"));
        using var http = new HttpClient(stub);
        var updates = new GitHubUpdates(http);
        var home = new MainWindow(platform, path, updates: updates);
        try
        {
            home.Show();
            Press(home, "SettingsButton");
            var automatic = Find<CheckBox>(home, "CheckOnStartup");
            Assert.False(automatic.IsChecked);
            Assert.Equal(0, stub.Calls);
            automatic.IsChecked = true;
            Press(home, "SaveGeneralButton");
            Assert.True(Preferences.Load(path).CheckUpdatesOnStartup);
            Assert.Equal(7, Preferences.Load(path).Key);
            Assert.Equal(8, platform.Key);
            Assert.Equal(0, stub.Calls);
        }
        finally { home.Close(); }

        home = new MainWindow(platform, path, updates: updates);
        try
        {
            home.Show();
            Assert.Equal(1, stub.Calls);
            var notice = Find<Border>(home, "UpdateNotice");
            Assert.True(notice.IsEffectivelyVisible);
            Assert.Contains("99.0.1", Find<TextBlock>(home, "UpdateTitle").Text);
            Assert.Equal("https://github.com/ejherran/quala/releases/tag/v99.0.1",
                Find<HyperlinkButton>(home, "UpdateLink").NavigateUri!.AbsoluteUri);
            Snapshot(home, "update-notice");
            Press(home, "DismissUpdateButton");
            Assert.False(notice.IsVisible);
            Press(home, "SettingsButton");
            Assert.True(Find<HyperlinkButton>(home, "ReleaseLink").IsEffectivelyVisible);
            Assert.True(Find<CheckBox>(home, "CheckOnStartup").IsChecked);
            Snapshot(home, "updates-general");
            Find<CheckBox>(home, "CheckOnStartup").IsChecked = false;
            Press(home, "SaveGeneralButton");
            Assert.False(Preferences.Load(path).CheckUpdatesOnStartup);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public void UpdateCheckCanRetryWithoutChangingPreferences()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        string path = Path.Combine(folder.Path, "settings.json");
        int calls = 0;
        using var stub = new ProviderStub(_ => ++calls switch
        {
            1 => throw new HttpRequestException(),
            2 => StableRelease("v1.0.0"),
            _ => StableRelease("v99.0.0")
        });
        using var http = new HttpClient(stub);
        var home = new MainWindow(platform, path, updates: new GitHubUpdates(http));
        try
        {
            home.Show();
            Press(home, "SettingsButton");
            var status = Find<TextBlock>(home, "UpdateStatus");
            Press(home, "CheckUpdatesButton");
            Assert.Contains("No se pudo", status.Text);
            Assert.True(Find<Button>(home, "CheckUpdatesButton").IsEnabled);
            Press(home, "CheckUpdatesButton");
            Assert.Contains("No hay", status.Text);
            Assert.False(Find<Border>(home, "UpdateNotice").IsVisible);
            Press(home, "CheckUpdatesButton");
            Assert.Contains("99.0.0", status.Text);
            Assert.True(Find<HyperlinkButton>(home, "ReleaseLink").IsEffectivelyVisible);
            Assert.Equal(3, stub.Calls);
            Assert.False(File.Exists(path));
        }
        finally { home.Close(); }
    }
}
