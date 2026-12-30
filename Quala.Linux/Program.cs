// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using Regex = System.Text.RegularExpressions.Regex;
using Avalonia;
using Avalonia.Controls;
using Quala.Desktop;
using SkiaSharp;

namespace Quala.Linux;

static class Program
{
    static int Main(string[] args) => Launcher.Start(new LinuxPlatform(), args);
}

sealed class LinuxPlatform : DesktopPlatform
{
    X11? x11;
    public override bool NativeSelection => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));

    public override void Attach(Window home, Action<bool> onHotkey)
    {
        if (!NativeSelection) x11 = new X11(onHotkey, NativeFailure);
    }
    public override bool SetHotkey(int key) => x11?.SetHotkey(key) ?? key == 0;
    public override void Dispose()
    {
        try { x11?.Dispose(); }
        finally { base.Dispose(); }
    }

    public override async Task<Capture?> SelectAsync(CancellationToken token)
    {
        using var output = await Run("slurp", [], token);
        if (output.Length == 0) return null;
        var text = System.Text.Encoding.UTF8.GetString(output.ToArray()).Trim();
        var match = Regex.Match(text, @"^(-?\d+),(-?\d+)\s+(\d+)x(\d+)$");
        if (!match.Success) throw new CaptureException("El compositor no devolvió un área válida.");
        int Part(int i) => int.Parse(match.Groups[i].Value, System.Globalization.CultureInfo.InvariantCulture);
        var area = new PixelRect(Part(1), Part(2), Part(3), Part(4));
        if (area.Width < 6 || area.Height < 6) return null;
        return new Capture(area, await CaptureAsync(area, token));
    }

    public override async Task<SKBitmap> CaptureAsync(PixelRect bounds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (x11 != null) return x11.Grab(bounds);
        string geometry = $"{bounds.X},{bounds.Y} {bounds.Width}x{bounds.Height}";
        using var image = await Run("grim", ["-g", geometry, "-"], token);
        return SKBitmap.Decode(image) ?? throw new CaptureException("No se pudo leer la captura de Wayland.");
    }

    static async Task<MemoryStream> Run(string tool, string[] args, CancellationToken token)
    {
        var options = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var arg in args) options.ArgumentList.Add(arg);
        using var child = new Process { StartInfo = options };
        try { child.Start(); }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new CaptureException("En Wayland se necesitan grim y slurp en un compositor compatible.");
        }
        using var registration = token.Register(() => { try { child.Kill(); } catch (InvalidOperationException) { } });
        var buffer = new MemoryStream();
        await child.StandardOutput.BaseStream.CopyToAsync(buffer, token);
        await child.WaitForExitAsync(token);
        if (child.ExitCode != 0 && tool != "slurp")
            throw new CaptureException("El compositor no permite capturas con grim.");
        buffer.Position = 0;
        return buffer;
    }
}
