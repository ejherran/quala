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
    static async Task ExpectUsage(Window window, string expected)
    {
        var summary = Find<TextBlock>(window, "UsageText");
        for (int i = 0; i < 300 && summary.Text?.Contains(expected) != true; i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Contains(expected, summary.Text);
    }

    [AvaloniaFact]
    public async Task SlowMeterLeavesDashboardResponsiveAndCannotReplaceNewProvider()
    {
        var token = TestContext.Current.CancellationToken;
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        using var clock = new PausedClock(Environment.CurrentManagedThreadId);
        var file = Path.Combine(folder.Path, "settings.json");
        new Preferences(8, Secret: platform.Protect("sample"))
            .WithConsents(Engine.GoogleCloud, new HashSet<Engine> { Engine.GoogleCloud, Engine.MyMemory }).Save(file);
        await using var pipeline = new Pipeline(folder.Path, clock: clock);
        var home = new MainWindow(platform, file, pipeline);
        try
        {
            home.Show();
            Assert.False(await clock.Entered.WaitAsync(TimeSpan.FromSeconds(5), token));
            var picker = Find<ComboBox>(home, "QuickProvider");
            picker.SelectedItem = Engine.MyMemory;
            await ExpectUsage(home, "0 de 5.000");
            clock.Resume();
            await Task.Run(() => pipeline.Usage(450000), token);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            Assert.Equal("MyMemory · Hoy", Find<TextBlock>(home, "UsageTitle").Text);
            Assert.Contains("0 de 5.000", Find<TextBlock>(home, "UsageText").Text);
            Assert.False(Find<Image>(home, "GoogleAction").IsVisible);
        }
        finally { clock.Resume(); home.Close(); }
    }

    [AvaloniaFact]
    public async Task ChangingTheLimitDuringReadNeverPublishesTheOldBalance()
    {
        var token = TestContext.Current.CancellationToken;
        using var folder = new TestFolder();
        using var platform = new FakeVault();
        using var clock = new PausedClock(Environment.CurrentManagedThreadId);
        var file = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.GoogleCloud, platform.Protect("sample"), 12000)).Save(file);
        await using var pipeline = new Pipeline(folder.Path, clock: clock);
        var home = new MainWindow(platform, file, pipeline);
        try
        {
            home.Show();
            Assert.False(await clock.Entered.WaitAsync(TimeSpan.FromSeconds(5), token));
            Press(home, "ModePicker");
            Find<TextBox>(home, "LimitInput").Text = "32000";
            Press(home, "SaveButton");
            var summary = Find<TextBlock>(home, "UsageText");
            bool showedOldLimit = false;
            summary.PropertyChanged += (_, _) => showedOldLimit |= summary.Text?.Contains("12.000") == true;
            clock.Resume();
            await ExpectUsage(home, "0 de 32.000");
            Assert.False(showedOldLimit);
        }
        finally { clock.Resume(); home.Close(); }
    }

    [AvaloniaFact]
    public async Task DailyMeterReflectsWarningAndLimitOnBothWindows()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Continuar"));
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http);
        string path = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(path);
        string day = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        void Seed(int used) => File.WriteAllText(Path.Combine(folder.Path, "mymemory-usage.json"),
            $$"""{"Day":"{{day}}","Used":{{used}}}""");
        Seed(3992);
        var card = new ResultWindow(new PixelRect(40,60,490,90), Engine.MyMemory, "", platform, pipeline);
        var home = new MainWindow(platform, path);
        try
        {
            card.Show();
            await card.Display("Continue");
            Assert.Contains("80 %", Find<TextBlock>(card,"Provider").Text);
            Assert.Contains("diario de MyMemory", Find<TextBlock>(card,"NoticeText").Text);
            Snapshot(card,"daily-warning");
            home.Show();
            await ExpectUsage(home, "4.000 de 5.000");
            Assert.Equal("80 %", Find<TextBlock>(home,"UsagePercent").Text);
            Assert.Contains("1.000", Find<TextBlock>(home,"UsageAlert").Text);
            Snapshot(home, "daily");
            Seed(5000);
            await card.Display("NEW GAME");
            Assert.Contains("MyMemory al 100 %", Find<TextBlock>(card,"Provider").Text);
            Assert.Contains("Límite diario", Find<TextBlock>(card,"NoticeText").Text);
            Snapshot(card,"daily-local");
            Press(home, "ModePicker");
            Press(home, "SaveButton");
            Assert.Equal(Engine.MyMemory, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            await ExpectUsage(home, "5.000 de 5.000");
            Assert.Contains("Modo local", Find<TextBlock>(home,"UsageAlert").Text);
            Assert.Contains("medianoche", Find<TextBlock>(home,"UsageAlert").Text);
            Press(home, "ModePicker");
            Find<TextBox>(home,"MemoryEmail").Text = "test@example.org";
            Press(home, "SaveButton");
            Assert.Equal(Engine.MyMemory, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            await ExpectUsage(home, "5.000 de 50.000");
            Assert.Equal("10 %", Find<TextBlock>(home,"UsagePercent").Text);
            Press(home, "ModePicker");
            PressRemoval(home, "Borrar correo");
            Press(home, "ConfirmRemoval");
            Assert.Equal(Confirmed(new Preferences(8, Engine.MyMemory)), Preferences.Load(path));
            await ExpectUsage(home, "5.000 de 5.000");
            Assert.Equal(1, stub.Calls);
        }
        finally { card.Close(); home.Close(); }
    }

    [AvaloniaFact]
    public async Task DefaultMonthlyMeterAtWarningThreshold()
    {
        using var folder = new TestFolder();
        var month = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles"))
            .ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(folder.Path, "cloud-usage.json"), $$"""{"Month":"{{month}}","Used":360000}""");
        string path = Path.Combine(folder.Path, "settings.json");
        using var platform = new FakeVault();
        Confirmed(new Preferences(8, Engine.GoogleCloud, platform.Protect("sample"))).Save(path);
        var home = new MainWindow(platform, path);
        try
        {
            home.Show();
            await ExpectUsage(home, "360.000 de 450.000");
            Assert.Equal("80 %", Find<TextBlock>(home,"UsagePercent").Text);
            Assert.Contains("90.000", Find<TextBlock>(home,"UsageAlert").Text);
            Snapshot(home, "monthly");
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task DashboardAndCardReflectQuota()
    {
        using var folder = new TestFolder();
        string settings = Path.Combine(folder.Path, "settings.json");
        using var platform = new FakeVault();
        using var client = new HttpClient(new SimulatedGoogle());
        await using var pipeline = new Pipeline(folder.Path, client);
        Confirmed(new Preferences(8, Engine.GoogleCloud, platform.Protect("sample"), 10)).Save(settings);
        var card = new ResultWindow(new PixelRect(40,60,490,90), Engine.GoogleCloud, "sample", platform, pipeline, 10);
        try
        {
            card.Show();
            await card.Display("Continue");
            Assert.True(Find<Border>(card,"Notice").IsVisible);
            Assert.Contains("80 %", Find<TextBlock>(card,"NoticeText").Text);
            var badge = Find<Image>(card, "GoogleAttribution");
            Assert.True(badge.IsEffectivelyVisible);
            Assert.NotNull(badge.Source);
            Snapshot(card,"warning");
            await card.Display("Continue");
            Assert.False(Find<Border>(card,"Notice").IsVisible);
            Assert.Contains("Caché", Find<TextBlock>(card,"Provider").Text);
            Assert.True(badge.IsEffectivelyVisible);
            await card.Display("Go");
            Assert.Contains("Límite mensual", Find<TextBlock>(card,"NoticeText").Text);
            await card.Display("NEW GAME");
            Assert.Contains("Modo local", Find<TextBlock>(card,"Provider").Text);
            Assert.Equal("Nueva partida", Find<TextBox>(card,"Spanish").Text);
            Assert.False(badge.IsEffectivelyVisible);
            Snapshot(card,"fallback");
        }
        finally { card.Close(); }
        var home = new MainWindow(platform, settings);
        try
        {
            home.Show();
            Assert.Equal(Engine.GoogleCloud, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            await ExpectUsage(home, "10 de 10");
            Assert.Contains("Modo local", Find<TextBlock>(home,"UsageAlert").Text);
            Assert.Equal("100 %", Find<TextBlock>(home,"UsagePercent").Text);
            Assert.True(Find<TextBlock>(home,"UsageAlert").IsVisible);
            Snapshot(home,"full");
            var picker = Find<ComboBox>(home, "QuickProvider");
            picker.SelectedItem = Engine.Local;
            picker.SelectedItem = Engine.GoogleCloud;
            Assert.Equal(Engine.GoogleCloud, Preferences.Load(settings).Engine);
            await ExpectUsage(home, "10 de 10");
            Assert.Equal("100 %", Find<TextBlock>(home,"UsagePercent").Text);
            Press(home,"ModePicker");
            Find<TextBox>(home,"ApiKey").Text = "sample";
            Find<TextBox>(home,"LimitInput").Text = "12";
            Press(home,"SaveButton");
            Assert.Equal(Engine.GoogleCloud, Find<ComboBox>(home, "QuickProvider").SelectedItem);
            await ExpectUsage(home, "10 de 12");
            Assert.Equal("83 %", Find<TextBlock>(home,"UsagePercent").Text);
            Snapshot(home,"meter");
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task MissingCloudKeyOffersLocalTranslationOnSameCard()
    {
        using var platform = new FakePlatform();
        using var folder = new TestFolder();
        await using var pipeline = new Pipeline(folder.Path);
        var card = new ResultWindow(new PixelRect(40,60,490,90),Engine.GoogleCloud,"",platform,pipeline);
        try
        {
            card.Show();
            await card.Display("NEW GAME");
            Assert.Equal("Google Translate", Find<TextBlock>(card,"Provider").Text);
            Assert.Contains("clave", Find<TextBlock>(card,"Status").Text);
            Assert.Equal("NEW GAME", Find<TextBox>(card,"Original").Text);
            Assert.True(Find<Button>(card,"LocalButton").IsVisible);
            Press(card, "LocalButton");
            for (int i = 0; i < 200 && !Find<StackPanel>(card,"Translated").IsVisible; i++)
                await Task.Delay(15, TestContext.Current.CancellationToken);
            Assert.Equal("Modo local", Find<TextBlock>(card,"Provider").Text);
            Assert.Equal("Nueva partida", Find<TextBox>(card,"Spanish").Text);
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public async Task TranslationAndCorrection()
    {
        using var platform = new FakePlatform();
        await using var pipeline = new Pipeline();
        var card = new ResultWindow(new PixelRect(40,60,490,90),Engine.Local,"",platform,pipeline);
        try
        {
            card.Show();
            await card.Display("[Victory Condition] Defeat all enemies\n[Defeat Condition] All allies defeated");
            Assert.Contains("Condición de derrota", Find<TextBox>(card,"Spanish").Text);
            Snapshot(card,"translation");
            Find<TextBox>(card,"Original").Text = "NEW GAME";
            Assert.True(Find<Button>(card,"RetryButton").IsVisible);
            Press(card,"RetryButton");
            for (int i = 0; i < 100 && !Find<StackPanel>(card,"Translated").IsVisible; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.Equal("Nueva partida", Find<TextBox>(card,"Spanish").Text);
        }
        finally { card.Close(); }
    }
}
