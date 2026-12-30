// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Threading;
using System.Diagnostics;
using Quala.Core;

namespace Quala.Desktop;

internal readonly record struct CaptureDisplay(PixelRect Bounds, double Scaling);

// One owner for pending native requests, overlay windows and focus restoration.
// All operations run on the UI thread, including late completions after cancellation.
internal sealed class CaptureCoordinator(Func<CaptureDisplay[]> displaysForCapture, DesktopPlatform platform, ITextRecognizer recognizer,
    Func<PixelRect, ResultWindow> createCard, Action<string> onError, CancellationToken lifetime)
{
    readonly List<SelectionWindow> selectors = [];
    PixelRect? previousArea;
    ResultWindow? result;
    nint previousWindow;
    CancellationTokenSource? pendingCapture;
    bool HasOverlay => selectors.Count != 0 || result != null;
    public bool Busy => HasOverlay || pendingCapture != null;

    public void CloseResult()
    {
        if (result != null) Dismiss(false);
    }

    // The native selector can return a frame after cancellation. Never give a
    // previous selection to a newly activated provider, even after a switch back.
    public void Cancel(bool restore = false)
    {
        var pending = pendingCapture;
        pendingCapture = null;
        pending?.Cancel();
        if (HasOverlay) Dismiss(restore);
    }

    public async Task CaptureAsync(bool repeat)
    {
        if (pendingCapture != null || lifetime.IsCancellationRequested) return;
        if (selectors.Count > 0) { Dismiss(true); return; }
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        pendingCapture = request;
        var token = request.Token;
        long start = Stopwatch.GetTimestamp();
        try
        {
            if (result != null) { Dismiss(true); await Task.Delay(90, token); }
            token.ThrowIfCancellationRequested();
            previousWindow = platform.Foreground();
            var displays = displaysForCapture();
            if (repeat && previousArea is { } last &&
                (platform.NativeSelection || displays.Any(s => s.Bounds.Contains(last))))
            {
                var frame = await platform.CaptureAsync(last, token);
                if (token.IsCancellationRequested) frame.Dispose();
                else _ = ProcessAsync(new Capture(last, frame));
                return;
            }
            if (platform.NativeSelection)
            {
                if (await platform.SelectAsync(token) is { } capture)
                {
                    if (token.IsCancellationRequested) capture.Image.Dispose();
                    else _ = ProcessAsync(capture);
                }
                return;
            }
            foreach (var screen in displays)
            {
                using var frame = await platform.CaptureAsync(screen.Bounds, token);
                if (token.IsCancellationRequested) return;
                var selector = new SelectionWindow(screen, frame);
                selector.Selected += capture =>
                {
                    if (selectors.Contains(selector)) _ = ProcessAsync(capture);
                    else capture.Image.Dispose();
                };
                selector.Cancelled += () => Dismiss(true);
                selector.Closing += (_, _) =>
                {
                    Dispatcher.UIThread.Post(() => { if (selectors.Contains(selector)) Dismiss(true); });
                };
                selector.Deactivated += async (_, _) =>
                {
                    await Task.Delay(140);
                    if (selectors.Contains(selector) && !selectors.Any(x => x.IsActive)) Dismiss(false);
                };
                selectors.Add(selector);
            }
            if (selectors.Count == 0) throw new CaptureException("No hay una pantalla disponible.");
            foreach (var s in selectors) s.Show();
            selectors[0].Activate();
            platform.Focus(selectors[0].TryGetPlatformHandle()?.Handle ?? 0);
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            platform.Diagnostics.Record(Stage.Capture, Outcome.Cancelled, start);
        }
        // A native grab can abort by itself after earlier displays were prepared.
        // A superseded request is handled above and must leave its successor alone.
        catch (OperationCanceledException)
        {
            platform.Diagnostics.Record(Stage.Capture, Outcome.Cancelled, start);
            Dismiss(true);
        }
        catch (Exception ex)
        {
            Dismiss(true);
            platform.Diagnostics.Record(Stage.Capture, Outcome.Failed, start);
            onError(ex is CaptureException ? ex.Message :
                "No se pudo capturar. Comprueba los permisos de pantalla o usa ventana sin bordes.");
        }
        finally { if (pendingCapture == request) pendingCapture = null; }
    }

    void ClearFrames()
    {
        var windows = selectors.ToArray();
        selectors.Clear();
        foreach (var window in windows)
        {
            // An earlier monitor may have been prepared but never shown.
            using (window) window.Close();
        }
    }

    void Dismiss(bool restore)
    {
        ClearFrames();
        var old = result;
        result = null;
        old?.Close();
        if (restore) platform.Focus(previousWindow);
        previousWindow = 0;
    }

    async Task ProcessAsync(Capture capture)
    {
        previousArea = capture.Area;
        // The selection windows obscure the source window until they are dismissed.
        ClearFrames();
        ResultWindow card;
        try { card = createCard(capture.Area); }
        catch
        {
            capture.Image.Dispose();
            platform.Diagnostics.Record(Stage.Display);
            Dismiss(true);
            onError("No se pudo abrir la ventana de traducción.");
            return;
        }
        result = card;
        card.Closed += (_, _) =>
        {
            if (card != result) return;
            result = null;
            if (card.RestoreFocus) platform.Focus(previousWindow);
            previousWindow = 0;
        };
        var token = card.Lifetime;
        try
        {
            card.Show();
            card.Activate();
            platform.Focus(card.TryGetPlatformHandle()?.Handle ?? 0);
        }
        catch
        {
            capture.Image.Dispose();
            platform.Diagnostics.Record(Stage.Display);
            Dismiss(true);
            onError("No se pudo mostrar la ventana de traducción.");
            return;
        }
        long start = Stopwatch.GetTimestamp();
        string text;
        try
        {
            text = await ReadAndReleaseAsync(capture, token);
            token.ThrowIfCancellationRequested();
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            platform.Diagnostics.Record(Stage.Ocr, Outcome.Cancelled, start);
            return;
        }
        catch
        {
            platform.Diagnostics.Record(Stage.Ocr, Outcome.Failed, start);
            card.Error("No se pudo leer la imagen. Comprueba la carpeta Models de Quala.");
            return;
        }
        platform.Diagnostics.Record(Stage.Ocr, text.Length == 0 ? Outcome.Empty : Outcome.Ok, start);
        try
        {
            if (text.Length == 0) card.Error("No pude leer el texto. Selecciona las letras con un pequeño margen.");
            else await card.Display(text);
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch
        {
            platform.Diagnostics.Record(Stage.Display);
            card.Error("No se pudo presentar la traducción.");
        }
    }

    async Task<string> ReadAndReleaseAsync(Capture capture, CancellationToken token)
    {
        // Releasing the native pixels must not need a running UI dispatcher.
        using (capture.Image)
            return await recognizer.ReadAsync(capture.Image, token).ConfigureAwait(false);
    }
}
