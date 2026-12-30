// SPDX-License-Identifier: GPL-3.0-or-later
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Threading;
using Quala.Desktop;
using SkiaSharp;

namespace Quala.Linux;

// A dedicated X connection keeps shortcut events separate from Avalonia's queue.
sealed class X11 : IDisposable
{
    const string Xlib = "libX11.so.6";
    const string Xcb = "libxcb.so.1";
    nint display = XOpenDisplay(0);
    readonly nuint root;
    readonly DispatcherTimer timer;
    readonly Action<bool> callback;
    nint events = Marshal.AllocHGlobal(24 * IntPtr.Size);
    readonly Action nativeFailure;
    readonly List<(byte code, ushort modifiers)> grabs = [];
    byte activeCode;
    long pressed;

    public X11(Action<bool> callback, Action nativeFailure)
    {
        this.callback = callback;
        this.nativeFailure = nativeFailure;
        if (display != 0) root = XDefaultRootWindow(display);
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(24) };
        timer.Tick += (_, _) => Poll();
    }

    public bool SetHotkey(int key)
    {
        if (display == 0) return false;
        nint connection;
        try { connection = XGetXCBConnection(display); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
        if (connection == 0) return false;
        byte code = key == 0 ? (byte)0 : XKeysymToKeycode(display, (nuint)(0xffbd + key));
        if (code == 0 && key != 0) return false;
        if (code == activeCode) return true;
        List<(byte code, ushort modifiers)> next = [];
        if (code != 0)
        {
            // Shift plus optional Caps Lock and Num Lock. A checked request reports conflicts
            // without installing a process-wide error handler on Avalonia's connection.
            foreach (ushort mods in new ushort[] { 0, 1, 2, 3, 16, 17, 18, 19 })
            {
                uint cookie = xcb_grab_key_checked(connection, 0, (uint)root, mods, code, 1, 1);
                var error = xcb_request_check(connection, cookie);
                if (error != 0)
                {
                    Marshal.FreeHGlobal(error);
                    Release(connection, next);
                    return false;
                }
                next.Add((code, mods));
            }
        }
        Release(connection, grabs);
        grabs.Clear();
        grabs.AddRange(next);
        activeCode = code;
        if (code == 0) timer.Stop(); else timer.Start();
        return true;
    }
    void Release(nint connection, List<(byte code, ushort modifiers)> keys)
    {
        foreach (var (code, mods) in keys)
        {
            uint cookie = xcb_ungrab_key_checked(connection, code, (uint)root, mods);
            var error = xcb_request_check(connection, cookie);
            if (error == 0) continue;
            Marshal.FreeHGlobal(error);
            nativeFailure();
        }
    }
    void Poll()
    {
        while (XPending(display) > 0)
        {
            if (XNextEvent(display, events) != 0) { nativeFailure(); break; }
            if (Marshal.ReadInt32(events) != 2) continue; // KeyPress
            var key = Marshal.PtrToStructure<XKeyEvent>(events);
            var now = Environment.TickCount64;
            bool repeat = now - pressed < 350;
            pressed = now;
            if (!repeat && key.Keycode == activeCode) callback((key.State & 1) != 0);
        }
    }

    public SKBitmap Grab(PixelRect area)
    {
        if (display == 0) throw new CaptureException("No se pudo conectar a X11.");
        nint image = XGetImage(display, root, area.X, area.Y, (uint)area.Width, (uint)area.Height, nuint.MaxValue, 2);
        if (image == 0) throw new CaptureException("X11 no pudo capturar el área.");
        try
        {
            var info = Marshal.PtrToStructure<XImage>(image);
            if (info.Bits != 32 || info.Order != 0 || info.RedMask != 0xff0000 || info.BlueMask != 0xff)
                throw new CaptureException("Quala necesita un escritorio X11 con píxeles BGR de 32 bits.");
            var bmp = new SKBitmap(area.Width, area.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            try
            {
                var row = new byte[bmp.RowBytes];
                for (int y = 0; y < area.Height; y++)
                {
                    Marshal.Copy(info.Data + y * info.Stride, row, 0, row.Length);
                    Marshal.Copy(row, 0, bmp.GetPixels() + y * bmp.RowBytes, row.Length);
                }
                return bmp;
            }
            catch { bmp.Dispose(); throw; }
        }
        finally { if (XDestroyImage(image) == 0) nativeFailure(); }
    }

    public void Dispose()
    {
        timer.Stop();
        var connection = Interlocked.Exchange(ref display, 0);
        if (connection != 0 && XCloseDisplay(connection) != 0) nativeFailure();
        Marshal.FreeHGlobal(Interlocked.Exchange(ref events, 0));
    }
    [StructLayout(LayoutKind.Sequential)]
    struct XImage
    {
        public int Width, Height, Offset, Format;
        public nint Data;
        public int Order, Unit, BitOrder, Pad, Depth, Stride, Bits;
        public nuint RedMask, GreenMask, BlueMask;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct XKeyEvent
    {
        public int Type;
        public nuint Serial;
        public int Send;
        public nint Display, Window, Root, Subwindow, Time;
        public int X, Y, RootX, RootY;
        public uint State, Keycode;
    }
    [DllImport(Xlib)] static extern nint XOpenDisplay(nint name);
    [DllImport(Xlib)] static extern int XCloseDisplay(nint display);
    [DllImport(Xlib)] static extern nuint XDefaultRootWindow(nint display);
    [DllImport(Xlib)] static extern byte XKeysymToKeycode(nint display, nuint sym);
    [DllImport(Xcb)] static extern uint xcb_ungrab_key_checked(nint connection, byte key, uint window, ushort modifiers);
    [DllImport(Xlib)] static extern int XPending(nint display);
    [DllImport(Xlib)] static extern int XNextEvent(nint display, nint buffer);
    [DllImport(Xlib)] static extern nint XGetImage(nint display, nuint root, int x, int y, uint width, uint height, nuint planes, int format);
    [DllImport(Xlib)] static extern int XDestroyImage(nint image);
    [DllImport("libX11-xcb.so.1")] static extern nint XGetXCBConnection(nint display);
    [DllImport(Xcb)] static extern uint xcb_grab_key_checked(nint connection, byte ownerEvents, uint window, ushort modifiers, byte key, byte pointerMode, byte keyboardMode);
    [DllImport(Xcb)] static extern nint xcb_request_check(nint connection, uint cookie);
}
