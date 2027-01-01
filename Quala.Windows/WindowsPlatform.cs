// SPDX-License-Identifier: GPL-3.0-or-later
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Quala.Desktop;
using SkiaSharp;

namespace Quala.Windows;

sealed class WindowsPlatform : DesktopPlatform
{
    nint handle;
    int key;
    Action<bool>? request;
    public override bool StoresSecret => true;
    public override bool MinimizeToTray => true;
    // The Store and the portable ZIP use the same executable. With an empty
    // buffer, Windows reports ERROR_INSUFFICIENT_BUFFER only for a package.
    public override bool IsMicrosoftStore { get; } = HasPackageIdentity();
    static bool HasPackageIdentity()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, 0) == 122;
    }
    [DllImport("kernel32", ExactSpelling = true)]
    static extern int GetCurrentPackageFullName(ref uint length, nint packageFullName);
    public override string ShortcutHelp => "Atajos ocupados. Usa el botón para seleccionar el texto.";
    public override string Protect(string value) => value == "" ? "" : Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
    public override string Unprotect(string secret)
    {
        if (secret == "") return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(secret), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is FormatException or CryptographicException) { return ""; }
    }
    public override nint Foreground() => GetForegroundWindow();
    public override PixelSize? SourceWindowSize(PixelPoint center)
    {
        var child = WindowFromPoint(new NativePoint(center.X, center.Y));
        if (child == 0) return null;
        var window = GetAncestor(child, 2); // GA_ROOT, e.g. the browser rather than its document view
        if (window == 0 || window == GetDesktopWindow() || window == GetShellWindow()) return null;
        // DWM excludes invisible resize borders. Both APIs use device pixels in this DPI-aware process.
        if (DwmGetWindowAttribute(window, 9, out var bounds, Marshal.SizeOf<NativeRect>()) != 0 &&
            !GetWindowRect(window, out bounds)) return null;
        int width = bounds.Right - bounds.Left, height = bounds.Bottom - bounds.Top;
        return width > 0 && height > 0 ? new PixelSize(width, height) : null;
    }
    public override void Focus(nint window) { if (window != 0) SetForegroundWindow(window); }
    public override void Prepare(Window window)
    {
        var hwnd = window.TryGetPlatformHandle()!.Handle;
        // The result draws its own configurable frame, including the fully transparent case.
        bool overlay = window is ResultWindow;
        int corners = overlay ? 1 : 2; // DWMWCP_DONOTROUND / DWMWCP_ROUND
        // Window cosmetics are optional on older versions of DWM.
        _ = DwmSetWindowAttribute(hwnd, 33, ref corners, sizeof(int));
        if (overlay)
        {
            int noBorder = -2; // DWMWA_COLOR_NONE
            _ = DwmSetWindowAttribute(hwnd, 34, ref noBorder, sizeof(int));
        }
    }
    public override void Attach(Window home, Action<bool> onHotkey)
    {
        handle = home.TryGetPlatformHandle()!.Handle;
        request = onHotkey;
        Win32Properties.AddWndProcHookCallback(home, Receive);
    }
    nint Receive(nint hwnd, uint message, nint id, nint data, ref bool handled)
    {
        if (message == 0x312 && key != 0 && (id == key || id == key + 100))
        {
            handled = true;
            bool repeat = id != key;
            Dispatcher.UIThread.Post(() => request?.Invoke(repeat));
        }
        return 0;
    }
    public override bool SetHotkey(int next)
    {
        if (key == next) return true;
        if (next != 0)
        {
            uint vk = (uint)(0x70 + next - 1);
            if (!RegisterHotKey(handle, next, 0x4000, vk)) return false;
            if (!RegisterHotKey(handle, next + 100, 0x4004, vk))
            {
                if (!UnregisterHotKey(handle, next)) NativeFailure();
                return false;
            }
        }
        if (key != 0)
        {
            if (!UnregisterHotKey(handle, key)) NativeFailure();
            if (!UnregisterHotKey(handle, key + 100)) NativeFailure();
        }
        key = next;
        return true;
    }

    public override Task<SKBitmap> CaptureAsync(PixelRect bounds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        nint source = GetDC(0), dc = 0, image = 0, old = 0;
        int width = bounds.Width, height = bounds.Height;
        try
        {
            if (source == 0 || (dc = CreateCompatibleDC(source)) == 0 ||
                (image = CreateCompatibleBitmap(source, width, height)) == 0)
                throw new Win32Exception();
            old = SelectObject(dc, image);
            if (old == 0 || !BitBlt(dc, 0, 0, width, height, source, bounds.X, bounds.Y, 0x00CC0020))
                throw new Win32Exception();
            if (SelectObject(dc, old) == 0) throw new Win32Exception();
            old = 0;
            var header = new BitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            try
            {
                if (GetDIBits(dc, image, 0, height, bitmap.GetPixels(), ref header, 0) != height)
                    throw new Win32Exception();
                token.ThrowIfCancellationRequested();
                return Task.FromResult(bitmap);
            }
            catch { bitmap.Dispose(); throw; }
        }
        finally
        {
            if (old != 0 && SelectObject(dc, old) == 0) NativeFailure();
            if (dc != 0 && !DeleteDC(dc)) NativeFailure();
            if (image != 0 && !DeleteObject(image)) NativeFailure();
            if (source != 0 && ReleaseDC(0, source) == 0) NativeFailure();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader
    {
        public int Size, Width, Height;
        public ushort Planes, Bits;
        public int Compression, ImageSize, XResolution, YResolution, Used, Important;
    }
    [StructLayout(LayoutKind.Sequential)]
    readonly record struct NativePoint(int X, int Y);
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32")] static extern nint WindowFromPoint(NativePoint point);
    [DllImport("user32")] static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32")] static extern nint GetDesktopWindow();
    [DllImport("user32")] static extern nint GetShellWindow();
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int attr, out NativeRect rect, int size);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint handle);
    [DllImport("user32")] static extern bool RegisterHotKey(nint window, int id, uint flags, uint vk);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attr, ref int value, int size);
    [DllImport("user32")] static extern nint GetDC(nint window);
    [DllImport("user32")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint source);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint source, int width, int height);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] static extern bool BitBlt(nint dc, int x, int y, int w, int h, nint source, int sx, int sy, int rop);
    [DllImport("gdi32")] static extern int GetDIBits(nint dc, nint bitmap, int start, int height, nint pixels, ref BitmapHeader header, uint usage);
}
