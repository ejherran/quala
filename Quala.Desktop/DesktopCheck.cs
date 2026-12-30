// SPDX-License-Identifier: GPL-3.0-or-later
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Quala.Core;

namespace Quala.Desktop;

internal static class DesktopCheck
{
    // Deliberately bypass single-instance forwarding. A probe must never ask
    // an existing instance to capture with the user's provider or credentials.
    public static int Run(DesktopPlatform platform, bool capture)
    {
        var folder = Directory.CreateTempSubdirectory("quala-desktop-");
        App? app = null;
        bool passed = false;
        try
        {
            MainWindow CreateHome(DesktopPlatform adapter)
            {
                var pipeline = new Pipeline(folder.FullName);
                var home = new MainWindow(adapter, Path.Combine(folder.FullName, "settings.json"), pipeline)
                    { ShowActivated = false, Topmost = true };
                var token = home.UntilClosed();
                home.Opened += async (_, _) =>
                {
                    try
                    {
                        // Wait for layout, composition and the native opening animation.
                        await Task.Delay(600, token);
                        if (home.TryGetPlatformHandle() is { Handle: not 0 } && home.Screens.All.Count > 0)
                            passed = await VerifyAsync(home, adapter, pipeline, capture, token);
                    }
                    catch (Exception ex) { Console.Error.WriteLine(ex.GetType().Name); }
                    finally { if (!token.IsCancellationRequested) home.Close(); }
                };
                return home;
            }

            int status = AppBuilder.Configure(() => app = new App(platform, 0) { CreateHome = CreateHome })
                .UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime([]);
            app?.Shutdown.GetAwaiter().GetResult();
            if (status != 0 || !passed || platform.Diagnostics.HasFailures)
            {
                Console.Error.WriteLine(platform.Diagnostics.Report());
                return 1;
            }
            string mode = capture ? "desktop" : "window";
            var version = typeof(DesktopCheck).Assembly.GetName().Version!.ToString(3);
            Console.WriteLine($"QUALA_NATIVE_OK {RuntimeInformation.RuntimeIdentifier} {mode} {version}");
            return 0;
        }
        finally { folder.Delete(recursive: true); }
    }

    internal static async Task<bool> VerifyAsync(MainWindow home, DesktopPlatform platform, Pipeline pipeline,
        bool capture, CancellationToken token)
    {
        if (!platform.NativeSelection && (home.RegisteredShortcut == 0 ||
            !platform.SetHotkey(0) || !platform.SetHotkey(home.RegisteredShortcut)))
        {
            Console.Error.WriteLine("No se pudo volver a registrar el atajo global.");
            return false;
        }
        if (platform.StoresSecret && platform.Unprotect(platform.Protect("Quala")) != "Quala") return false;
        if (!capture) return true;

        // Locate the built-in practice sentence after DPI scaling and window placement.
        var practice = home.FindControl<Image>("Practice")!;
        var area = new PixelRect(practice.PointToScreen(new Point(65, 118)),
                                 practice.PointToScreen(new Point(383, 155)));
        if (!practice.IsEffectivelyVisible || !home.Screens.All.Any(s => s.Bounds.Contains(area))) return false;
        using var frame = await platform.CaptureAsync(area, token);
        string line = await pipeline.ReadAsync(frame, token);
        if (line != "Find the key to the castle.")
        {
            Console.Error.WriteLine("La captura de la frase de práctica no coincide con el original.");
            return false;
        }
        return await pipeline.TranslateAsync([line], token) == "Encuentra la llave del castillo.";
    }
}
