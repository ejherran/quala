// SPDX-License-Identifier: GPL-3.0-or-later
using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace Quala.MacOS;

sealed class MacHotkeys(Action nativeFailure) : IDisposable
{
    const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    const uint Signature = 0x51616c61; // Qala
    static readonly uint[] Codes = [0, 122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103];
    nint handler, plain, shifted, target;
    int current;
    Handler? onEvent;

    public void Attach(Action<bool> trigger)
    {
        target = GetApplicationEventTarget();
        onEvent = (_, ev, _) =>
        {
            int result = GetEventParameter(ev, 0x2D2D2D2D, 0x686B6964, 0, 8, 0, out var hotkey);
            if (result != 0 || hotkey.Signature != Signature || current == 0 ||
                (hotkey.Id != current && hotkey.Id != current + 100)) return -9874;
            Dispatcher.UIThread.Post(() => trigger(hotkey.Id >= 100));
            return 0;
        };
        var spec = new EventType(0x6B657962, 5);
        if (InstallEventHandler(target, onEvent, 1, ref spec, 0, out handler) != 0) handler = 0;
    }
    public bool Set(int key)
    {
        if (key == current) return true;
        if (key == 0) { Release(); return true; }
        if (handler == 0 || RegisterEventHotKey(Codes[key], 0, new(Signature, (uint)key), target, 0, out var a) != 0)
            return false;
        if (RegisterEventHotKey(Codes[key], 1 << 9, new(Signature, (uint)key + 100), target, 0, out var b) != 0)
        {
            if (UnregisterEventHotKey(a) != 0) nativeFailure();
            return false;
        }
        Release();
        (plain, shifted, current) = (a, b, key);
        return true;
    }
    void Release()
    {
        if (plain != 0 && UnregisterEventHotKey(plain) != 0) nativeFailure();
        if (shifted != 0 && UnregisterEventHotKey(shifted) != 0) nativeFailure();
        plain = shifted = 0;
        current = 0;
    }
    public void Dispose()
    {
        Release();
        if (handler != 0 && RemoveEventHandler(handler) != 0) nativeFailure();
        handler = 0;
        GC.KeepAlive(onEvent);
    }

    [StructLayout(LayoutKind.Sequential)] readonly record struct EventType(uint Class, uint Kind);
    [StructLayout(LayoutKind.Sequential)] readonly record struct HotKey(uint Signature, uint Id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Handler(nint call, nint ev, nint data);
    [DllImport(Carbon)] static extern nint GetApplicationEventTarget();
    [DllImport(Carbon)] static extern int InstallEventHandler(nint target, Handler callback, uint count, ref EventType spec, nint data, out nint handler);
    [DllImport(Carbon)] static extern int RemoveEventHandler(nint handler);
    [DllImport(Carbon)] static extern int RegisterEventHotKey(uint code, uint modifiers, HotKey id, nint target, uint flags, out nint reference);
    [DllImport(Carbon)] static extern int UnregisterEventHotKey(nint reference);
    [DllImport(Carbon)] static extern int GetEventParameter(nint ev, uint name, uint type, nint actualType, uint size, nint actualSize, out HotKey hotkey);
}
