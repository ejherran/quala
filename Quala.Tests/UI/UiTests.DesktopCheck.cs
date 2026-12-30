// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Headless.XUnit;
using Quala.Core;
using Quala.Desktop;
using SkiaSharp;
using Xunit;

namespace Quala.Tests;

public partial class UiTests
{
    sealed class BlankDesktop(bool shortcuts) : FakePlatform
    {
        public override bool SetHotkey(int key) => (shortcuts || key == 0) && base.SetHotkey(key);
        public override Task<SKBitmap> CaptureAsync(PixelRect bounds, CancellationToken token)
        {
            Captures++;
            var frame = new SKBitmap(bounds.Width, bounds.Height);
            frame.Erase(SKColors.Black);
            return Task.FromResult(frame);
        }
    }

    [AvaloniaTheory]
    [InlineData(false, true, true, 0)]
    [InlineData(false, false, false, 0)]
    [InlineData(true, true, false, 1)]
    public async Task DesktopCheckRequiresShortcutsAndRejectsABlankCapture(
        bool capture, bool shortcuts, bool expected, int calls)
    {
        using var folder = new TestFolder();
        using var platform = new BlankDesktop(shortcuts);
        await using var pipeline = new Pipeline(folder.Path);
        var home = new MainWindow(platform, Path.Combine(folder.Path, "settings.json"), pipeline);
        try
        {
            home.Show();
            bool success = await DesktopCheck.VerifyAsync(home, platform, pipeline, capture,
                TestContext.Current.CancellationToken);
            Assert.Equal(expected, success);
            Assert.Equal(calls, platform.Captures);
        }
        finally { home.Close(); }
        await home.Shutdown;
        Assert.Equal(0, platform.Key);
    }
}
