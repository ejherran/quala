// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Quala.Core;
using Quala.Desktop;
using SkiaSharp;
using Xunit;

namespace Quala.Tests;

public partial class UiTests
{
    sealed class MonitorPlatform : FakePlatform
    {
        public SKBitmap? LastFrame { get; private set; }
        public int CancelAt { get; init; }

        public override Task<SKBitmap> CaptureAsync(PixelRect bounds, CancellationToken token)
        {
            Captures++;
            if (Captures == CancelAt) throw new OperationCanceledException();
            LastFrame = new SKBitmap(bounds.Width, bounds.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            LastFrame.Erase(new SKColor(23, 46, 89));
            return Task.FromResult(LastFrame);
        }
    }

    [AvaloniaFact]
    public async Task SelectorReleasesOriginal4KBufferWhileWaitingForTheDrag()
    {
        using var folder = new TestFolder();
        using var platform = new MonitorPlatform();
        await using var pipeline = new Pipeline(folder.Path);
        var capture = Coordinator(platform, pipeline, 3840, 2160);
        try
        {
            await capture.CaptureAsync(false);
            Assert.True(capture.Busy);
            Assert.NotNull(platform.LastFrame);
            Assert.Equal(0, platform.LastFrame.Handle);
            await capture.CaptureAsync(false);
            Assert.False(capture.Busy);
            Assert.Equal(2, platform.Captures);
        }
        finally { capture.Cancel(); }
    }

    static CaptureCoordinator Coordinator(MonitorPlatform platform, Pipeline pipeline, int width, int height) =>
        new(() => [new(new(0, 0, width, height), 1), new(new(-width, -120, width, height), 1.5)],
            platform, pipeline, _ => throw new InvalidOperationException("Unexpected selection"),
            Assert.Fail, TestContext.Current.CancellationToken);

    [AvaloniaFact]
    public async Task NativeCancellationOnSecondMonitorClearsTheFirstBeforeRetry()
    {
        using var folder = new TestFolder();
        using var platform = new MonitorPlatform { CancelAt = 2 };
        await using var pipeline = new Pipeline(folder.Path);
        var capture = Coordinator(platform, pipeline, 640, 360);
        try
        {
            await capture.CaptureAsync(false);
            Assert.False(capture.Busy);
            Assert.Equal(0, platform.LastFrame!.Handle);
            await capture.CaptureAsync(false);
            Assert.True(capture.Busy);
            Assert.Equal(4, platform.Captures);
        }
        finally { capture.Cancel(); }
    }

    [AvaloniaFact]
    public async Task FreshAndRepeatedRegionsStillTranslateAfterRapidCancellation()
    {
        var series = Environment.GetEnvironmentVariable("QUALA_TEST_CAPTURE_SERIES");
        int count = series switch { "500" => 500, "1" => 50, _ => 2 };
        bool measure = count > 2;
        var token = TestContext.Current.CancellationToken;
        using var folder = new TestFolder();
        using var platform = new PracticeScreen(changeCorner: true);
        await using var pipeline = new Pipeline(folder.Path);
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"), pipeline);
        try
        {
            home.Show();
            using var process = Process.GetCurrentProcess();
            var elapsed = new List<double>();
            var closed = new List<long>();
            for (int i = 0; i < count; i++)
            {
                home.Capture(false);
                var cancelled = platform.Card!;
                cancelled.Close();
                long start = Stopwatch.GetTimestamp();
                home.Capture(i % 2 == 1);
                var card = platform.Card!;
                Assert.NotSame(cancelled, card);
                var translated = Find<StackPanel>(card, "Translated");
                for (int j = 0; !translated.IsVisible && j < 1000; j++) await Task.Delay(5, token);
                elapsed.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                Assert.True(translated.IsVisible);
                Assert.Equal("Find the key to the castle.", Find<TextBox>(card, "Original").Text);
                Assert.Equal("Encuentra la llave del castillo.", Find<TextBox>(card, "Spanish").Text);
                Assert.False(Find<StackPanel>(cancelled, "Translated").IsVisible);
                card.Close();
                if (measure)
                {
                    process.Refresh();
                    closed.Add(process.WorkingSet64);
                }
            }
            if (measure)
            {
                var stats = new { DisplayMs = elapsed, ClosedBytes = closed, process.PeakWorkingSet64 };
                TestContext.Current.TestOutputHelper!.WriteLine("Series " + System.Text.Json.JsonSerializer.Serialize(stats));
            }
        }
        finally { home.Close(); }
    }

    [AvaloniaFact]
    public async Task DualMonitorSelectionsCanBeCancelledAndReopened()
    {
        var series = Environment.GetEnvironmentVariable("QUALA_TEST_DUAL_4K");
        bool large = series is "1" or "500";
        int count = series == "500" ? 500 : 50;
        using var folder = new TestFolder();
        using var platform = new MonitorPlatform();
        await using var pipeline = new Pipeline(folder.Path);
        var capture = Coordinator(platform, pipeline, large ? 3840 : 640, large ? 2160 : 360);
        using var process = Process.GetCurrentProcess();
        var elapsed = new List<double>(count);
        var active = new List<long>(count);
        var closed = new List<long>(count);
        long Resident()
        {
            process.Refresh();
            return process.WorkingSet64;
        }
        try
        {
            for (int i = 0; i < count; i++)
            {
                long start = Stopwatch.GetTimestamp();
                await capture.CaptureAsync(false);
                elapsed.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                Assert.True(capture.Busy);
                if (large) active.Add(Resident());
                if (i % 2 == 0) capture.Cancel();
                else await capture.CaptureAsync(false);
                Assert.False(capture.Busy);
                Assert.Equal(0, platform.LastFrame!.Handle);
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
                if (large) closed.Add(Resident());
            }
            Assert.Equal(2 * count, platform.Captures);
            if (large)
            {
                var stats = new { OpenMs = elapsed, ActiveBytes = active, ClosedBytes = closed, process.PeakWorkingSet64 };
                TestContext.Current.TestOutputHelper!.WriteLine("Dual4K " + System.Text.Json.JsonSerializer.Serialize(stats));
            }
        }
        finally { capture.Cancel(); }
    }

    [AvaloniaTheory]
    [InlineData(1, 1, SKColorType.Bgra8888)]
    [InlineData(1.5, 1, SKColorType.Bgra8888)]
    [InlineData(1, 2, SKColorType.Rgba8888)]
    public void DragOnLeftDisplayCopiesOnlySelectedPixels(double scale, int backing, SKColorType format)
    {
        var display = new CaptureDisplay(new PixelRect(-960, -120, 960, 600), scale);
        using var frame = new SKBitmap(960 * backing, 600 * backing, format, SKAlphaType.Opaque);
        frame.Erase(SKColors.Black);
        bool scaled = scale == 1.5;
        int left = (scaled ? 150 : 100) * backing;
        int top = (scaled ? 90 : 60) * backing;
        int width = (scaled ? 61 : 41) * backing;
        int height = (scaled ? 31 : 21) * backing;
        frame.SetPixel(left, top, SKColors.Crimson);
        frame.SetPixel(left + width - 1, top + height - 1, SKColors.DodgerBlue);
        var selector = new SelectionWindow(display, frame);
        frame.Dispose(); // The coordinator releases the source before showing the selector.
        Capture? selected = null;
        selector.Selected += region => selected = region;
        try
        {
            selector.SetRenderScaling(scale);
            selector.Show();
            selector.MouseDown(new Point(140, 80), MouseButton.Left);
            selector.MouseMove(new Point(100, 60));
            selector.MouseUp(new Point(100, 60), MouseButton.Left);
            selector.Close();
            Assert.NotNull(selected);
            Assert.Equal(scaled ? new PixelRect(-810, -30, 61, 31) : new PixelRect(-860, -60, 41, 21), selected.Area);
            Assert.Equal(new SKSizeI(width, height), selected.Image.Info.Size);
            Assert.Equal(SKColors.Crimson, selected.Image.GetPixel(0, 0));
            Assert.Equal(SKColors.DodgerBlue, selected.Image.GetPixel(width - 1, height - 1));
            Assert.Equal(SKColors.Black, selected.Image.GetPixel(1, 1));
        }
        finally
        {
            if (selector.IsVisible) selector.Close();
            selected?.Image.Dispose();
        }
    }
}
