// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;

namespace Quala.Desktop;

internal static class WindowLifetime
{
    // Retain the token, not the source. A late completion can still check
    // cancellation after the window and the source have been disposed.
    public static CancellationToken UntilClosed(this Window window)
    {
        var stop = new CancellationTokenSource();
        window.Closed += (_, _) =>
        {
            try { stop.Cancel(); }
            finally { stop.Dispose(); }
        };
        return stop.Token;
    }
}
