// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Quala.Desktop;
using SkiaSharp;

namespace Quala.MacOS;

static class Program
{
    [STAThread]
    static int Main(string[] args) => Launcher.Start(new MacPlatform(), args);
}

sealed class MacPlatform : DesktopPlatform
{
    readonly MacHotkeys hotkeys;
    public MacPlatform() => hotkeys = new MacHotkeys(NativeFailure);
    public override void Attach(Window home, Action<bool> onHotkey) => hotkeys.Attach(onHotkey);
    public override bool SetHotkey(int key) => hotkeys.Set(key);
    public override void Dispose()
    {
        try { hotkeys.Dispose(); }
        finally { base.Dispose(); }
    }

    public override async Task<SKBitmap> CaptureAsync(PixelRect bounds, CancellationToken token)
    {
        // screencapture takes screen coordinates in points. Geometry.Crop maps the
        // actual pixel width and height of the returned image on Retina displays.
        var folder = Directory.CreateTempSubdirectory("quala-");
        string file = Path.Combine(folder.FullName, "capture.png");
        try
        {
            var options = new ProcessStartInfo("/usr/sbin/screencapture")
            {
                UseShellExecute = false,
                ArgumentList = { "-x", "-t", "png", $"-R{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}", file }
            };
            using var process = Process.Start(options) ?? throw new CaptureException("No se pudo iniciar la captura.");
            using var stop = token.Register(() => { try { process.Kill(); } catch (InvalidOperationException) { } });
            await process.WaitForExitAsync(token);
            if (process.ExitCode != 0 || !File.Exists(file))
                throw new CaptureException("Comprueba el permiso de grabación de pantalla de macOS.");
            return SKBitmap.Decode(file) ?? throw new InvalidDataException("No se pudo abrir la captura.");
        }
        finally
        {
            File.Delete(file);
            folder.Delete();
        }
    }
}
