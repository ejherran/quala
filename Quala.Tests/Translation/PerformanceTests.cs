// SPDX-License-Identifier: GPL-3.0-or-later
using Quala.Core;
using SkiaSharp;
using Xunit;

namespace Quala.Tests;

public class PerformanceTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    sealed class ManualClock : TimeProvider, IDisposable
    {
        long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        ManualTimer? timer;
        public void Dispose() => timer?.Dispose();
        public void Advance(TimeSpan elapsed)
        {
            ticks += elapsed.Ticks;
            timer?.Tick();
        }
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            timer = new ManualTimer(this, () => callback(state));
            timer.Change(dueTime, period);
            return timer;
        }
        sealed class ManualTimer(ManualClock clock, Action fire) : ITimer
        {
            long due;
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                due = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : clock.ticks + dueTime.Ticks;
                return true;
            }
            public void Tick()
            {
                if (clock.ticks < due) return;
                due = long.MaxValue;
                fire();
            }
            public void Dispose() => clock.timer = null;
            public ValueTask DisposeAsync() { Dispose(); return default; }
        }
    }

    [Fact]
    public async Task IdleFallbackReleasesWeightsButRetainsCacheAndExplicitLocalChoice()
    {
        using var folder = new TestFolder();
        using var clock = new ManualClock();
        int loads = 0;
        await using var pipeline = new Pipeline(folder.Path, clock: clock, localFactory: () =>
        {
            loads++;
            return new LocalTranslator();
        });
        Task<TranslationResult> Fallback(string phrase) =>
            pipeline.TranslateAsync([phrase], Engine.GoogleCloud, "test", 1, Stop);
        Assert.Equal(Engine.Local, (await Fallback("Keep reading.")).Provider);
        clock.Advance(TimeSpan.FromSeconds(80));
        await Fallback("Close the window.");
        clock.Advance(TimeSpan.FromSeconds(70));
        await Fallback("Save the document.");
        Assert.Equal(1, loads);
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.True((await Fallback("Keep reading.")).Cached);
        Assert.Equal(1, loads);
        await Fallback("I am ready.");
        Assert.Equal(2, loads);
        await pipeline.PreloadLocalAsync(Stop);
        clock.Advance(TimeSpan.FromMinutes(10));
        await pipeline.TranslateAsync(["Open the door."], Stop);
        Assert.Equal(2, loads);
    }

    [Fact]
    public async Task OnlyIdenticalFramesReuseTheLastLiveOcrResult()
    {
        using var folder = new TestFolder();
        using var clock = new ManualClock();
        await using var pipeline = new Pipeline(folder.Path, clock: clock);
        using var frame = new SKBitmap(360, 65, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(frame);
        using var ink = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var face = SKTypeface.FromFamilyName(OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial");
        using var font = new SKFont(face, 26);
        canvas.Clear(new SKColor(23, 25, 41));
        canvas.DrawText("I need a potion.", 10, 42, SKTextAlign.Left, font, ink);
        string first = await pipeline.ReadAsync(frame, Stop);
        Assert.Equal("I need a potion.", first);
        using var copy = frame.Copy();
        Assert.Same(first, await pipeline.ReadAsync(copy, Stop));
        await pipeline.ClearCacheAsync(Stop);
        string afterClear = await pipeline.ReadAsync(frame, Stop);
        Assert.Equal(first, afterClear);
        Assert.NotSame(first, afterClear);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.NotSame(afterClear, await pipeline.ReadAsync(frame, Stop));
        canvas.Clear(SKColors.Black);
        Assert.Empty(await pipeline.ReadAsync(frame, Stop));
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void RepeatedDetectionDoesNotAllocateManagedBuffersProportionalToTheFrame()
    {
        using var reader = new Ocr();
        using var frame = new SKBitmap(640, 320, SKColorType.Bgra8888, SKAlphaType.Opaque);
        frame.Erase(SKColors.White);
        Assert.Empty(reader.Read(frame, Stop));
        long before = GC.GetAllocatedBytesForCurrentThread();
        var result = reader.Read(frame, Stop);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Empty(result);
        // A single float plane at the detector resolution already exceeds 3 MiB.
        Assert.True(bytes < 512 * 1024, $"Se asignaron {bytes:N0} bytes administrados por lectura.");
    }

    [Fact]
    public async Task QuotaFallbackForCommandsAndNumbersDoesNotLoadTheModel()
    {
        using var folder = new TestFolder();
        using var stub = new ProviderStub(_ => throw new InvalidOperationException("Unexpected HTTP"));
        using var client = new HttpClient(stub);
        int loads = 0;
        await using var pipeline = new Pipeline(folder.Path, client, localFactory: () =>
        {
            loads++;
            return new LocalTranslator();
        });
        var result = await pipeline.TranslateAsync(["CONTINUE", "1234", "EXIT"], Engine.GoogleCloud, "test", 1, Stop);
        Assert.Equal(Engine.Local, result.Provider);
        Assert.Equal("Continuar\n1234\nSalir", result.Text);
        Assert.Equal(0, stub.Calls);
        Assert.Equal(0, loads);
    }

    sealed class SlowRequest : HttpMessageHandler
    {
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Started.TrySetResult();
            await Release.Task.WaitAsync(token);
            return ProviderStub.Translation("Hola");
        }
    }

    [Fact]
    public async Task ClosedPipelineCannotStartQueriesOrUseCredentials()
    {
        using var folder = new TestFolder();
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Hola"));
        using var client = new HttpClient(stub);
        var pipeline = new Pipeline(folder.Path, client);
        await pipeline.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => pipeline.ReadUsageAsync(Engine.MyMemory, 5000, Stop));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => pipeline.ListModelsAsync(Engine.Ollama, 11434, "", Stop));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => pipeline.OpenRouterQuotaAsync("sample", Stop));
        Assert.Equal(0, stub.Calls);
    }

    [Fact]
    public async Task ShutdownRejectsNewWorkWhileDrainingAnotherGate()
    {
        using var folder = new TestFolder();
        using var handler = new SlowRequest();
        using var client = new HttpClient(handler);
        var pipeline = new Pipeline(folder.Path, client, ocrFactory: () => throw new InvalidOperationException("unexpected load"));
        var pending = pipeline.TranslateAsync(["Hello"], Engine.MyMemory, "", 0, Stop);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), Stop);
        var closing = pipeline.DisposeAsync().AsTask();
        var again = pipeline.DisposeAsync().AsTask();
        try
        {
            Assert.False(closing.IsCompleted);
            Assert.False(again.IsCompleted);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => pipeline.PreloadOcrAsync(Stop));
            await Assert.ThrowsAsync<ObjectDisposedException>(() => pipeline.PreloadLocalAsync(Stop));
            await Assert.ThrowsAsync<ObjectDisposedException>(() =>
                pipeline.TranslateAsync(["Hello"], Stop).WaitAsync(TimeSpan.FromSeconds(2), Stop));
        }
        finally
        {
            handler.Release.TrySetResult();
            await pending;
            await Task.WhenAll(closing, again).WaitAsync(TimeSpan.FromSeconds(5), Stop);
        }
        Assert.Equal("Hola", (await pending).Text);
    }

    [Fact]
    public async Task ReadingTheNextFrameDoesNotWaitForTheNetwork()
    {
        using var folder = new TestFolder();
        using var handler = new SlowRequest();
        using var client = new HttpClient(handler);
        await using var pipeline = new Pipeline(folder.Path, client);
        using var frame = new SKBitmap(160, 40);
        frame.Erase(SKColors.Black);
        await pipeline.PreloadOcrAsync(Stop);
        var pending = pipeline.TranslateAsync(["Hello"], Engine.MyMemory, "", 0, Stop);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), Stop);
        var reading = pipeline.ReadAsync(frame, Stop);
        try
        {
            Assert.Empty(await reading.WaitAsync(TimeSpan.FromSeconds(3), Stop));
            Assert.False(pending.IsCompleted);
        }
        finally
        {
            handler.Release.TrySetResult();
            await reading;
            await pending;
        }
    }
}
