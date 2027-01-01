// SPDX-License-Identifier: GPL-3.0-or-later
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Threading;
using Quala.Core;
using SkiaSharp;

namespace Quala.Desktop;

public static class Launcher
{
    public static int Start(DesktopPlatform platform, string[] args)
    {
        using var adapter = platform;
        if (args is ["--self-test"]) return SelfTest();
        if (args is ["--test-window" or "--test-desktop"])
            return DesktopCheck.Run(platform, capture: args[0] == "--test-desktop");
        // OS shortcuts can run a second instance with --capture or --repeat.
        // Only the command byte crosses the local per-user pipe.
        byte request = args.FirstOrDefault() switch { "--capture" => 1, "--repeat" => 2, _ => 0 };
        var user = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName)))[..16];
        var pipe = (platform.IsMicrosoftStore ? "Quala3-Store-" : "Quala3-") + user;
        using var instance = new Mutex(false, pipe, out bool first);
        if (!first)
        {
            try
            {
                using var sender = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                sender.Connect(2000);
                sender.WriteByte(request);
                return 0;
            }
            catch (Exception e) when (e is TimeoutException or IOException) { return 1; }
        }
        using var stop = new CancellationTokenSource();
        var inbox = Listen(pipe, stop.Token);
        App? app = null;
        try
        {
            return AppBuilder.Configure(() => app = new App(platform, request))
                .UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            stop.Cancel();
            // The dispatcher has stopped. Neither cleanup task needs UI callbacks.
            Task.WhenAll(inbox, app?.Shutdown ?? Task.CompletedTask).GetAwaiter().GetResult();
        }
    }

    static async Task Listen(string name, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                var buffer = new byte[1];
                if (await server.ReadAsync(buffer, token).ConfigureAwait(false) == 1)
                    Dispatcher.UIThread.Post(() => (Application.Current as App)?.Handle(buffer[0]));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public static int SelfTest()
    {
        try
        {
            using var resource = typeof(Launcher).Assembly.GetManifestResourceStream("scene.png");
            using var frame = SKBitmap.Decode(resource);
            using var crop = Geometry.Crop(frame, new PixelRect(0,0,frame.Width,frame.Height),
                                         new PixelRect(65,118,318,37));
            using var ocr = new Ocr();
            using var local = new LocalTranslator();
            var line = ocr.Read(crop).Single().Text;
            var result = local.Translate(line);
            Console.WriteLine($"{line} → {result}");
            return line == "Find the key to the castle." && result == "Encuentra la llave del castillo." ? 0 : 1;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 2; }
    }
}
