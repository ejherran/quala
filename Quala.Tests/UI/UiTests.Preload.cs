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
    public async Task LocalStartupSharesOneLoadWithFirstTranslationAndAllowsOcr()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var cancel = TestContext.Current.CancellationToken;
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ocrStarted = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        int calls = 0;
        await using var pipeline = new Pipeline(folder.Path, localFactory: () =>
        {
            Interlocked.Increment(ref calls);
            started.TrySetResult(Environment.CurrentManagedThreadId);
            if (!release.Wait(TimeSpan.FromSeconds(15), cancel)) throw new TimeoutException();
            return new LocalTranslator();
        }, ocrFactory: () =>
        {
            ocrStarted.TrySetResult(Environment.CurrentManagedThreadId);
            return new Ocr();
        });
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"), pipeline);
        int uiThread = Environment.CurrentManagedThreadId;
        try
        {
            home.Show();
            int worker = await started.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel);
            Assert.NotEqual(uiThread, worker);
            Assert.NotEqual(uiThread, await ocrStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel));
            Assert.True(Find<Button>(home, "CaptureButton").IsEnabled);
            using var frame = new SKBitmap(260, 60);
            frame.Erase(SKColors.Black);
            Assert.Empty(await pipeline.ReadAsync(frame, cancel).WaitAsync(TimeSpan.FromSeconds(8), cancel));
            using var dismissed = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            var abandoned = pipeline.TranslateAsync(["Cancel this request."], dismissed.Token);
            dismissed.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned.WaitAsync(TimeSpan.FromSeconds(5), cancel));
            var first = pipeline.TranslateAsync(["Find the key to the castle."], Engine.Local, "", 0, cancel);
            release.Set();
            var result = await first;
            Assert.False(result.Cached);
            Assert.Equal("Encuentra la llave del castillo.", result.Text);
            Assert.Equal(1, calls);
            Assert.Empty(Directory.GetFiles(folder.Path));
        }
        finally { release.Set(); home.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CloseDuringModelStartupDoesNotBlockTheWindow(bool blockOcr)
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var cancel = TestContext.Current.CancellationToken;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        void BlockLoad()
        {
            started.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(10), cancel)) throw new TimeoutException();
        }
        await using var pipeline = new Pipeline(folder.Path,
            localFactory: blockOcr ? null : () => { BlockLoad(); return new LocalTranslator(); },
            ocrFactory: blockOcr ? () => { BlockLoad(); return new Ocr(); } : null);
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"), pipeline);
        Task shutdown;
        try
        {
            home.Show();
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel);
            home.Close();
            Assert.Equal(0, platform.Key);
            shutdown = home.Shutdown;
            Assert.False(shutdown.IsCompleted);
        }
        finally { release.Set(); if (home.IsVisible) home.Close(); }
        await shutdown.WaitAsync(TimeSpan.FromSeconds(10), cancel);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => pipeline.PreloadLocalAsync(cancel));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => pipeline.PreloadOcrAsync(cancel));
    }

    [AvaloniaFact]
    public async Task OtherProvidersPreloadOcrAndLeaveLocalTranslationOnDemand()
    {
        using var folder = new TestFolder();
        string path = Path.Combine(folder.Path, "settings.json");
        int calls = 0;
        foreach (var provider in Enum.GetValues<Engine>().Where(e => e != Engine.Local))
        {
            using var platform = new FakeVault();
            using var stub = new ProviderStub(_ => new(System.Net.HttpStatusCode.ServiceUnavailable));
            using var http = new HttpClient(stub);
            var ocrStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var settings = new Preferences(8, provider, platform.Protect("google"),
                Ollama: new(11434, "model"), LmStudio: new(1234, "model"));
            if (provider.IsAi()) settings = settings.WithAi(provider, new(platform.Protect("ai"), 10));
            Confirmed(settings).Save(path);
            await using var pipeline = new Pipeline(folder.Path, http, localFactory: () =>
            {
                Interlocked.Increment(ref calls);
                throw new InvalidOperationException();
            }, ocrFactory: () =>
            {
                ocrStarted.TrySetResult();
                return new Ocr();
            });
            var home = new MainWindow(platform, path, pipeline);
            try
            {
                home.Show();
                await ocrStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                Assert.Equal(provider.Unavailable() == null ? provider : Engine.Local,
                    Find<ComboBox>(home, "QuickProvider").SelectedItem);
                Assert.Equal(0, platform.Captures);
                Assert.Equal(0, stub.Calls);
                Press(home, "ModePicker");
                ChooseProvider(home, Engine.Local);
                Press(home, "CancelButton");
                await Task.Yield();
            }
            finally { home.Close(); }
        }
        Assert.Equal(0, calls);
    }

    [AvaloniaFact]
    public async Task FirstCaptureReusesOcrStartupAndRetriesAFailedLoad()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        string path = Path.Combine(folder.Path, "settings.json");
        Confirmed(new Preferences(8, Engine.MyMemory)).Save(path);
        using var resource = typeof(Launcher).Assembly.GetManifestResourceStream("scene.png");
        using var image = SKBitmap.Decode(resource);
        using var crop = Geometry.Crop(image, new PixelRect(0,0,image.Width,image.Height), new PixelRect(65,118,318,37));
        var cancel = TestContext.Current.CancellationToken;
        foreach (bool failFirst in new[] { false, true })
        {
            int attempts = 0;
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var release = new ManualResetEventSlim();
            await using var pipeline = new Pipeline(folder.Path, ocrFactory: () =>
            {
                started.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10), cancel)) throw new TimeoutException();
                if (Interlocked.Increment(ref attempts) == 1 && failFirst) throw new IOException();
                return new Ocr();
            });
            var home = new MainWindow(platform, path, pipeline);
            try
            {
                home.Show();
                await started.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel);
                using var dismissed = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                var abandoned = pipeline.ReadAsync(crop, dismissed.Token);
                dismissed.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned.WaitAsync(TimeSpan.FromSeconds(5), cancel));
                var first = pipeline.ReadAsync(crop, cancel);
                release.Set();
                Assert.Equal("Find the key to the castle.", await first);
                Assert.Equal(failFirst ? 2 : 1, attempts);
            }
            finally { release.Set(); home.Close(); }
        }
    }

    [AvaloniaFact]
    public async Task SavingAProviderReleasesOnlyTheTranslatorAndReselectingLocalPreloadsIt()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var cancel = TestContext.Current.CancellationToken;
        string path = Path.Combine(folder.Path, "settings.json");
        int loads = 0, ocrLoads = 0;
        var reloaded = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var pipeline = new Pipeline(folder.Path, localFactory: () =>
        {
            if (Interlocked.Increment(ref loads) == 2) reloaded.TrySetResult(Environment.CurrentManagedThreadId);
            return new LocalTranslator();
        }, ocrFactory: () => { Interlocked.Increment(ref ocrLoads); return new Ocr(); });
        var home = new MainWindow(platform, path, pipeline);
        try
        {
            home.Show();
            var first = await pipeline.TranslateAsync(["The door is closed."], cancel);
            Press(home, "ModePicker");
            ChooseProvider(home, Engine.MyMemory);
            Press(home, "SaveButton"); // missing consent
            Press(home, "CancelButton");
            await pipeline.TranslateAsync(["Find the key to the castle."], cancel);
            Assert.Equal(1, loads);

            Press(home, "ModePicker");
            ChooseProvider(home, Engine.MyMemory);
            Accept(home);
            Press(home, "SaveButton");
            Assert.Equal(Engine.MyMemory, Preferences.Load(path).Engine);
            using var image = new SKBitmap(260, 60);
            image.Erase(SKColors.Black);
            Assert.Empty(await pipeline.ReadAsync(image, cancel));
            Assert.Equal(1, ocrLoads);
            var cached = await pipeline.TranslateAsync(["The door is closed."], Engine.Local, "", 0, cancel);
            Assert.True(cached.Cached);
            Assert.Equal(first, cached.Text);
            Assert.Equal(1, loads);

            Press(home, "ModePicker");
            ChooseProvider(home, Engine.Local);
            int uiThread = Environment.CurrentManagedThreadId;
            Press(home, "SaveButton");
            Assert.Equal(Engine.Local, Preferences.Load(path).Engine);
            Assert.NotEqual(uiThread, await reloaded.Task.WaitAsync(TimeSpan.FromSeconds(6), cancel));
            Assert.Equal("Continuar", await pipeline.TranslateAsync(["CONTINUE"], cancel));
            Assert.Equal(2, loads);
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task FailedLocalStartupDoesNotPreventRetryOnFirstRequest()
    {
        using var folder = new TestFolder();
        using var platform = new FakePlatform();
        var cancel = TestContext.Current.CancellationToken;
        var attempted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        await using var pipeline = new Pipeline(folder.Path, localFactory: () =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                attempted.TrySetResult();
                throw new IOException("Model unavailable during startup");
            }
            return new LocalTranslator();
        });
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"), pipeline);
        try
        {
            home.Show();
            await attempted.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel);
            Assert.Equal("La puerta está cerrada.", await pipeline.TranslateAsync(["The door is closed."], cancel));
            Assert.Equal(2, calls);
        }
        finally { home.Close(); }
    }
}
