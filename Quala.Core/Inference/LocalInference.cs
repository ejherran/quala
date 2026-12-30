// SPDX-License-Identifier: GPL-3.0-or-later
using System.Security.Cryptography;
using SkiaSharp;

namespace Quala.Core;

// OCR and translation use independent sessions. Pipeline waits for both before
// disposal. localLoad also protects active inference from the idle timer.
internal sealed class LocalInference(Func<LocalTranslator>? localFactory, Func<Ocr>? ocrFactory,
                                    TimeProvider clock) : IAsyncDisposable
{
    static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(2);
    ITimer? idleTimer;
    long lastInference;
    readonly TranslationCache localCache = new();
    // A weak reference permits reuse while the result still exists. Do not
    // keep the image or prolong the lifetime of the original text.
    sealed record LastRead(int Width, int Height, byte[] Hash, long At, WeakReference<string> Text);
    LastRead? lastRead;
    Ocr? ocr;
    readonly SemaphoreSlim localLoad = new(1);
    LocalTranslator? local;
    volatile bool keepLocalLoaded;
    bool disposed;

    public void PreloadOcr(CancellationToken token) => GetOcr(token);
    public void ForgetLastRead() => lastRead = null;

    public string Read(SKBitmap crop, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var previous = lastRead;
        lastRead = null;
        byte[]? hash = null;
        // Only compare canonical, tightly packed capture pixels. A fresh grab
        // is mandatory even when the same screen rectangle was requested.
        if (crop.ColorType == SKColorType.Bgra8888 && crop.AlphaType == SKAlphaType.Opaque &&
            crop.RowBytes == crop.Width * 4 && crop.Info.ColorSpace == null && crop.ByteCount <= 4 * 1024 * 1024)
        {
            hash = SHA256.HashData(crop.GetPixelSpan());
            if (previous != null && previous.Width == crop.Width && previous.Height == crop.Height &&
                clock.GetElapsedTime(previous.At) < TimeSpan.FromSeconds(15) &&
                hash.AsSpan().SequenceEqual(previous.Hash) && previous.Text.TryGetTarget(out var cached))
            {
                token.ThrowIfCancellationRequested();
                lastRead = previous;
                return cached;
            }
        }
        var text = string.Join('\n', GetOcr(token).Read(crop, token).Select(l => l.Text));
        token.ThrowIfCancellationRequested();
        if (hash != null && text.Length > 0)
            lastRead = new(crop.Width, crop.Height, hash, clock.GetTimestamp(), new(text));
        return text;
    }

    Ocr GetOcr(CancellationToken token) => ocr ??= ocrFactory?.Invoke() ?? new Ocr(token);

    public Task PreloadLocalAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        keepLocalLoaded = true;
        return Task.Run(() =>
        {
            localLoad.Wait(token);
            try
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (keepLocalLoaded) LoadLocal(token);
            }
            finally { localLoad.Release(); }
        }, token);
    }

    public void RequestUnload() => keepLocalLoaded = false;

    // Always called under the translation gate. Recheck the latest selection
    // after waiting for startup, in case the user already selected Local again.
    public void ReleaseLocalIfUnused(CancellationToken token)
    {
        if (keepLocalLoaded) return;
        localLoad.Wait(token);
        try
        {
            if (!keepLocalLoaded) ReleaseLocal();
        }
        finally { localLoad.Release(); }
    }

    void ReleaseLocal()
    {
        idleTimer?.Dispose();
        idleTimer = null;
        local?.Dispose();
        local = null;
    }

    // Only a model loaded on demand expires. Keep the small translation cache
    // and the OCR sessions. An older callback may already be queued on reuse.
    void ScheduleRelease()
    {
        if (keepLocalLoaded || local == null) return;
        lastInference = clock.GetTimestamp();
        idleTimer ??= clock.CreateTimer(static state => ((LocalInference)state!).ReleaseIdle(),
            this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        idleTimer.Change(IdleLimit, Timeout.InfiniteTimeSpan);
    }

    void ReleaseIdle()
    {
        // An active translation will schedule a new deadline when it finishes.
        if (!localLoad.Wait(0)) return;
        try
        {
            if (disposed || keepLocalLoaded || idleTimer == null) return;
            var remaining = IdleLimit - clock.GetElapsedTime(lastInference);
            if (remaining <= TimeSpan.Zero) ReleaseLocal();
            else idleTimer.Change(remaining, Timeout.InfiniteTimeSpan);
        }
        finally { localLoad.Release(); }
    }

    // Only publish a fully constructed translator. A failed preload can be retried.
    LocalTranslator LoadLocal(CancellationToken token) => local ??= localFactory?.Invoke() ?? new LocalTranslator(token);

    public TranslationResult Translate(string[] phrases, CancellationToken token, UsageSnapshot? usage = null)
    {
        bool cached = true;
        string Translate(string phrase)
        {
            token.ThrowIfCancellationRequested();
            if (localCache.Find(phrase) is { } hit) return hit;
            cached = false;
            if (LocalTranslator.WithoutModel(phrase) is { } immediate)
            {
                localCache.Add(phrase, immediate);
                return immediate;
            }
            string text;
            localLoad.Wait(token);
            try { text = LoadLocal(token).TranslateWithModel(phrase, token); }
            finally
            {
                try { ScheduleRelease(); }
                finally { localLoad.Release(); }
            }
            localCache.Add(phrase, text);
            return text;
        }
        return new(string.Join('\n', phrases.Select(Translate)), Engine.Local, cached, usage);
    }

    public void ClearCache() => localCache.Clear();

    public async ValueTask DisposeAsync()
    {
        await localLoad.WaitAsync().ConfigureAwait(false);
        try
        {
            disposed = true;
            ReleaseLocal();
            ForgetLastRead();
            ocr?.Dispose();
            ocr = null;
        }
        finally { localLoad.Release(); }
    }
}
