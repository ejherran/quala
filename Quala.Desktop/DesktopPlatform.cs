// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using SkiaSharp;
using Quala.Core;

namespace Quala.Desktop;

/// <summary>Adapters provide OS integration. All positions use Avalonia screen coordinates.</summary>
public abstract class DesktopPlatform : IDisposable, ICredentialStore
{
    internal SessionDiagnostics Diagnostics { get; } = new();
    protected void NativeFailure() => Diagnostics.Record(Stage.Native);
    public virtual void Attach(Window home, Action<bool> onHotkey) { }
    public virtual bool SetHotkey(int key) => false;
    public virtual string ShortcutHelp => "Usa el botón de captura o configura atajos con --capture y --repeat.";
    public virtual nint Foreground() => 0;
    public virtual PixelSize? SourceWindowSize(PixelPoint center) => null;
    public virtual void Focus(nint handle) { }
    public virtual void Prepare(Window window) { }
    public virtual bool MinimizeToTray => false;
    public virtual bool IsMicrosoftStore => false;
    public abstract Task<SKBitmap> CaptureAsync(PixelRect bounds, CancellationToken token);
    // On Wayland the compositor handles selection, positioning and permission.
    public virtual bool NativeSelection => false;
    public virtual Task<Capture?> SelectAsync(CancellationToken token) => throw new NotSupportedException();

    // Never write a plaintext key to disk on platforms without a credential store.
    public virtual bool StoresSecret => false;
    public virtual string Protect(string value) => "";
    public virtual string Unprotect(string secret) => "";
    public virtual void Dispose() => GC.SuppressFinalize(this);
}

public record Capture(PixelRect Area, SKBitmap Image);

public sealed class CaptureException(string message) : InvalidOperationException(message);

public static class Geometry
{
    // The 122 × 16 Google result badge has 5 × 2 padding and a 2-unit gap above it.
    public const double CreditWidth = 132;
    public const double CreditHeight = 22;
    // Convert the source pixels only once, using the scale of the display on which
    // the overlay will be shown. Keep room for its close button and a readable line.
    public static Size OverlayLimit(OverlayOptions options, PixelSize? source, PixelRect work, double scale,
                                    bool googleBadge)
    {
        var reference = source is { Width: > 0, Height: > 0 } size ? size : work.Size;
        double Limit(int pixels, int percent, int screen, double minimum) =>
            Math.Max(1, Math.Floor(Math.Min((screen - 16) / scale, Math.Max(minimum, pixels * (double)percent / 100 / scale))));
        var padding = options.ActiveFrame().Insets(options.Subtitles);
        double minWidth = 207 + padding.Left + padding.Right;
        double minHeight = 123 + padding.Top + padding.Bottom;
        if (options.Subtitles)
        {
            double content = Math.Max(18 + 2 * options.Size, googleBadge ? CreditWidth : 0);
            minWidth = Math.Max(165, padding.Left + padding.Right + content);
            minHeight = Math.Max(60, SubtitleText.LineHeightFor(options) + padding.Top + padding.Bottom
                + (googleBadge ? CreditHeight : 0));
        }
        return new Size(Limit(reference.Width, options.MaxWidthPercent, work.Width, minWidth),
                        Limit(reference.Height, options.MaxHeightPercent, work.Height, minHeight));
    }

    public static PixelRect Drag(PixelPoint a, PixelPoint b, PixelRect clip) =>
        new PixelRect(Math.Min(a.X,b.X), Math.Min(a.Y,b.Y),
                      Math.Abs(a.X-b.X)+1, Math.Abs(a.Y-b.Y)+1).Intersect(clip);

    public static PixelPoint Position(PixelRect target, PixelRect work, int width, int height,
                                      OverlayPlacement placement = OverlayPlacement.Floating, PixelPoint? floating = null)
    {
        int left = work.X + 8, top = work.Y + 8;
        int right = Math.Max(left, work.Right - width - 8), bottom = Math.Max(top, work.Bottom - height - 8);
        int centerX = left + (right - left) / 2, centerY = top + (bottom - top) / 2;
        return placement switch
        {
            OverlayPlacement.Top => new(centerX, top),
            OverlayPlacement.Bottom => new(centerX, bottom),
            OverlayPlacement.Left => new(left, centerY),
            OverlayPlacement.Right => new(right, centerY),
            _ => new(Math.Clamp(floating?.X ?? target.X + (target.Width - width) / 2, left, right),
                     Math.Clamp(floating?.Y ?? (target.Bottom + 12 <= bottom ? target.Bottom + 12 : target.Y - height - 12),
                                top, bottom))
        };
    }

    internal static PixelRect FrameArea(PixelSize frame, PixelRect screen, PixelRect selection)
    {
        if (!screen.Contains(selection) || selection.Width <= 0 || selection.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(selection));
        int X(int x) => (int)Math.Round((x - screen.X) * (double)frame.Width / screen.Width);
        int Y(int y) => (int)Math.Round((y - screen.Y) * (double)frame.Height / screen.Height);
        var crop = new PixelRect(new PixelPoint(X(selection.X), Y(selection.Y)),
            new PixelPoint(X(selection.Right), Y(selection.Bottom)));
        if (crop.Width <= 0 || crop.Height <= 0) throw new ArgumentOutOfRangeException(nameof(selection));
        return crop;
    }

    public static SKBitmap Crop(SKBitmap frame, PixelRect screen, PixelRect selection)
    {
        var crop = FrameArea(new PixelSize(frame.Width, frame.Height), screen, selection);
        // Copy only the selected pixels. The full monitor buffer can then be freed.
        var output = new SKBitmap(crop.Width, crop.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var pixels = frame.PeekPixels();
        if (pixels.ReadPixels(output.Info, output.GetPixels(), output.RowBytes, crop.X, crop.Y)) return output;
        output.Dispose();
        throw new InvalidDataException("No se pudo extraer el área marcada.");
    }
}
