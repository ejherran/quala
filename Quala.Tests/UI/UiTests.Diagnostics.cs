// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Headless.XUnit;
using Quala.Core;
using Quala.Desktop;
using Xunit;

namespace Quala.Tests;

public partial class UiTests
{
    const string PrivateDetail = "private@example.org?key=secret";

    [AvaloniaFact]
    public async Task ClosingCardCancelsTheRequestAndRetainsAmbiguousUsage()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var stop = TestContext.Current.CancellationToken;
        using var stub = new ProviderStub(_ =>
        {
            entered.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(10), stop)) throw new TimeoutException();
            return ProviderStub.Translation("Tardía");
        });
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(40, 40, 240, 50), Engine.MyMemory, "", platform, pipeline);
        card.Show();
        var request = card.Display("Hello");
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), stop);
            card.Close();
        }
        finally { release.Set(); if (card.IsVisible) card.Close(); }
        await request.WaitAsync(TimeSpan.FromSeconds(5), stop);
        Assert.True(card.Lifetime.IsCancellationRequested);
        Assert.False(Find<StackPanel>(card, "Translated").IsVisible);
        Assert.Equal(5, pipeline.MyMemoryUsage("")?.Used);
        Assert.Contains("Traducción · Cancelado", platform.Diagnostics.Report());
    }

    [AvaloniaFact]
    public async Task OcrFailureIsIdentifiedWithoutReportingThePrivatePath()
    {
        using var folder = new TestFolder();
        using var platform = new PracticeScreen();
        await using var pipeline = new Pipeline(folder.Path, ocrFactory: () => throw new FileNotFoundException(PrivateDetail));
        var path = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(path);
        var home = new MainWindow(platform, path, pipeline);
        try
        {
            home.Show();
            home.Capture(false);
            var status = Find<TextBlock>(platform.Card!, "Status");
            for (int i = 0; i < 200 && status.Text?.Contains("Models", StringComparison.Ordinal) != true; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.Contains("Models", status.Text);
            string report = platform.Diagnostics.Report();
            Assert.Contains("OCR · Error", report);
            Assert.DoesNotContain("Conexión", report);
            Assert.DoesNotContain(PrivateDetail, report);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task UnreadableCounterIsRecordedAsStorageFailureAndKeepsLocalFallback()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        File.WriteAllText(Path.Combine(folder.Path, "cloud-usage.json"), PrivateDetail);
        using var stub = new ProviderStub(_ => throw new InvalidOperationException(PrivateDetail));
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(40, 40, 240, 50), Engine.GoogleCloud, "sample", platform, pipeline);
        try
        {
            card.Show();
            await card.Display("SAVE");
            Assert.Equal("Guardar", Find<TextBox>(card, "Spanish").Text);
            Assert.Contains("Almacenamiento · Error", platform.Diagnostics.Report());
            Assert.DoesNotContain(PrivateDetail, platform.Diagnostics.Report());
            Assert.Equal(0, stub.Calls);
        }
        finally { card.Close(); }
    }

    [Fact]
    public void SessionEventsAreBoundedAndIsolatedAcrossPlatforms()
    {
        using var first = new FakePlatform();
        using var next = new FakePlatform();
        first.Diagnostics.Record(Stage.Network, Outcome.Timeout);
        Parallel.For(0, 160, _ => first.Diagnostics.Record(Stage.Capture, Outcome.Cancelled));
        string report = first.Diagnostics.Report();
        Assert.DoesNotContain("Conexión", report);
        Assert.Equal(64, report.Split('\n').Count(line => line.Contains("Captura", StringComparison.Ordinal)));
        Assert.DoesNotContain("Captura", next.Diagnostics.Report());
    }

    [AvaloniaFact]
    public async Task GeneralShowsOnlyTechnicalEventsFromThisSession()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var stub = new ProviderStub(_ => throw new HttpRequestException(PrivateDetail));
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(40, 40, 240, 50), Engine.MyMemory, "", platform, pipeline,
            myMemoryEmail: "sample@example.org");
        var path = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(path);
        var home = new MainWindow(platform, path, pipeline);
        try
        {
            card.Show();
            await card.Display("A confidential sentence.");
            home.Show();
            Press(home, "SettingsButton");
            Press(home, "GeneralButton");
            var show = home.FindControl<Button>("ShowDiagnostics");
            Assert.NotNull(show);
            Press(home, "ShowDiagnostics");
            var report = Find<TextBox>(home, "DiagnosticsText");
            Assert.True(report.IsEffectivelyVisible);
            Assert.True(report.IsReadOnly);
            Assert.Contains("Conexión", report.Text);
            Assert.DoesNotContain("confidential", report.Text);
            Assert.DoesNotContain("example.org", report.Text);
            Assert.DoesNotContain("secret", report.Text);
            Assert.DoesNotContain(folder.Path, report.Text);
            home.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Snapshot(home, "session-diagnostics");
            var viewport = report.GetVisualAncestors().OfType<ScrollViewer>().First();
            var bottom = report.TranslatePoint(new Point(0, report.Bounds.Height), viewport);
            Assert.NotNull(bottom);
            Assert.InRange(bottom.Value.Y, 1, viewport.Bounds.Height + 1);
            Press(home, "ShowDiagnostics");
            Assert.False(report.IsVisible);
            Assert.DoesNotContain(Directory.EnumerateFiles(folder.Path), f => f.EndsWith(".log", StringComparison.Ordinal));
        }
        finally { card.Close(); home.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("malformed", "respuesta")]
    [InlineData("timeout", "tiempo")]
    [InlineData("transport", "conectar")]
    [InlineData("unexpected", "traducir")]
    public async Task DashboardExplainsFailuresWithoutExposingInputs(string failure, string expected)
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var stub = new ProviderStub(_ => failure switch
        {
            "timeout" => throw new TaskCanceledException(PrivateDetail),
            "transport" => throw new HttpRequestException(PrivateDetail),
            "unexpected" => throw new InvalidOperationException(PrivateDetail),
            _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(PrivateDetail) }
        });
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http);
        var card = new ResultWindow(new(40, 40, 240, 50), Engine.MyMemory, "", platform, pipeline);
        try
        {
            card.Show();
            await card.Display("A confidential sentence.");
            string status = Find<TextBlock>(card, "Status").Text!;
            Assert.DoesNotContain(PrivateDetail, status);
            Assert.Contains(expected, status, StringComparison.OrdinalIgnoreCase);
            Assert.True(Find<Button>(card, "LocalButton").IsVisible);
            Assert.Equal(1, stub.Calls);
        }
        finally { card.Close(); }
    }

    [AvaloniaFact]
    public async Task FailedLocalFallbackIdentifiesTheModelEvenWhenGoogleWasSelected()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        using var stub = new ProviderStub(_ => throw new InvalidOperationException(PrivateDetail));
        using var http = new HttpClient(stub);
        await using var pipeline = new Pipeline(folder.Path, http,
            localFactory: () => throw new FileNotFoundException(PrivateDetail));
        var card = new ResultWindow(new(40, 40, 240, 50), Engine.GoogleCloud, "sample", platform, pipeline, 1);
        try
        {
            card.Show();
            await card.Display("A confidential sentence.");
            string status = Find<TextBlock>(card, "Status").Text!;
            Assert.Contains("modelo local", status, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(PrivateDetail, status);
            Assert.False(Find<Button>(card, "LocalButton").IsVisible);
            Assert.Equal(0, stub.Calls);
        }
        finally { card.Close(); }
    }
}
