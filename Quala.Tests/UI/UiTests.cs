// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Concurrent;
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

[assembly: AvaloniaTestApplication(typeof(Quala.Tests.UiTests))]
namespace Quala.Tests;

[Collection<BlockingWorkerTests>]
public sealed partial class UiTests : IAsyncDisposable
{
    // The native launcher drains MainWindow.Shutdown after the dispatcher exits.
    // Headless tests run in the same collection and share a dispatcher. Drain
    // each test's closed windows before xUnit can tear down the process.
    static readonly ConcurrentQueue<Task> Closing = new();

    public async ValueTask DisposeAsync()
    {
        while (Closing.TryDequeue(out var shutdown))
            await shutdown.WaitAsync(TimeSpan.FromSeconds(30));
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    class FakePlatform : DesktopPlatform
    {
        public bool Store { get; init; }
        public override bool IsMicrosoftStore => Store;
        public int Key, Captures;
        public override void Attach(Window home, Action<bool> onHotkey)
        {
            if (home is MainWindow main) main.Closed += (_, _) => Closing.Enqueue(main.Shutdown);
        }
        public override bool SetHotkey(int key)
        {
            if (key == 7 && !Store) return false;
            Key = key;
            return true;
        }
        public override Task<SKBitmap> CaptureAsync(PixelRect bounds, CancellationToken token)
        {
            Captures++;
            return Task.FromResult(new SKBitmap(bounds.Width,bounds.Height));
        }
    }
    sealed class FakeVault : FakePlatform
    {
        readonly Dictionary<string, string> secrets = new();
        public override bool StoresSecret => true;
        public override string Protect(string value)
        {
            if (value == "") return "";
            string id = Guid.NewGuid().ToString();
            secrets[id] = value;
            return id;
        }
        public override string Unprotect(string secret) => secrets.GetValueOrDefault(secret, "");
    }
    static T Find<T>(Window w, string name) where T : Control => w.FindControl<T>(name)!;
    static void Press(Window w, string name) => Find<Button>(w,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    static void ChooseProvider(Window w, Engine engine) => Find<ComboBox>(w, "ProviderPicker").SelectedItem = engine;
    static void Accept(Window w) => Find<CheckBox>(w, "Consent").IsChecked = true;
    static Preferences Confirmed(Preferences p) => p with { AcceptedTerms = p.Engine.Revision() };
    static void Snapshot(Window window, string filename)
    {
        using var image = window.CaptureRenderedFrame();
        Assert.NotNull(image);
        var folder = Environment.GetEnvironmentVariable("QUALA_PREVIEWS");
        if (folder != null) image.Save(Path.Combine(folder, filename + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    sealed class PracticeScreen(bool changeCorner = false) : FakePlatform
    {
        public ResultWindow? Card { get; private set; }
        public override bool NativeSelection => true;
        public override void Prepare(Window window)
        {
            if (window is ResultWindow card) Card = card;
        }
        public override async Task<Capture?> SelectAsync(CancellationToken token)
        {
            var area = new PixelRect(65,118,318,37);
            return new Capture(area, await CaptureAsync(area, token));
        }
        public override Task<SKBitmap> CaptureAsync(PixelRect bounds, CancellationToken token)
        {
            using var stream = typeof(Launcher).Assembly.GetManifestResourceStream("scene.png");
            using var scene = SKBitmap.Decode(stream);
            var frame = Geometry.Crop(scene, new(0,0,scene.Width,scene.Height), bounds);
            if (changeCorner) frame.SetPixel(0, 0, new SKColor((byte)++Captures, 20, 40));
            return Task.FromResult(frame);
        }
    }

    static UserControl OpenAppearance(MainWindow home)
    {
        Press(home, "ModePicker");
        Assert.NotNull(home.FindControl<Button>("AppearanceButton"));
        Press(home, "AppearanceButton");
        var editor = Find<UserControl>(home, "Appearance");
        Assert.True(editor.IsEffectivelyVisible);
        return editor;
    }
}
