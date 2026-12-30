// SPDX-License-Identifier: GPL-3.0-or-later
using SkiaSharp;

namespace Quala.Core;

// Editors need discovery and quota lookups, never capture or translation.
public interface IProviderQueries
{
    Task<(int Remaining, int Limit)?> OpenRouterQuotaAsync(string key, CancellationToken token);
    Task<ServerModel[]> ListModelsAsync(Engine mode, int port, string token, CancellationToken cancel);
}

public interface ITextTranslator
{
    Task<TranslationResult> TranslateAsync(string[] phrases, TranslationTarget target, CancellationToken token);
}

public interface ITextRecognizer
{
    Task<string> ReadAsync(SKBitmap crop, CancellationToken token);
}

// A stalled provider must not block the next capture. Reads share one OCR
// session, while translations and cache mutations stay serialized separately.
public sealed class Pipeline : IAsyncDisposable, IProviderQueries, ITextTranslator, ITextRecognizer
{
    readonly SemaphoreSlim translationGate = new(1);
    readonly SemaphoreSlim ocrGate = new(1);
    readonly LocalInference local;
    readonly ServerTranslator servers;
    readonly HttpClient? client;
    readonly Dictionary<Engine, OnlineProvider> providers;
    readonly Lock shutdownLock = new();
    Task? shutdown;
    volatile bool closing;

    public Pipeline(string? folder = null, HttpClient? client = null, TimeProvider? clock = null,
                    Func<LocalTranslator>? localFactory = null, Func<Ocr>? ocrFactory = null)
    {
        this.client = client;
        clock ??= TimeProvider.System;
        local = new(localFactory, ocrFactory, clock);
        servers = new(client);
        folder ??= Preferences.Folder;
        providers = new();
        foreach (var mode in Enum.GetValues<Engine>().Where(e => e.IsOnline()))
            providers[mode] = mode.IsAi()
                ? new RequestProvider(mode, folder, clock, client)
                : new CharacterProvider(mode, folder, clock, client);
    }

    async Task<T> Run<T>(SemaphoreSlim gate, Func<Task<T>> work, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(closing, this);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(closing, this);
            return await Task.Run(work, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    public Task PrepareAsync(Engine? selected, bool startup, CancellationToken token)
    {
        var ocr = startup ? PreloadOcrAsync(token) : ForgetReadAsync(token);
        var translator = selected == Engine.Local ? PreloadLocalAsync(token)
            : startup ? Task.CompletedTask : UnloadLocalAsync(token);
        return Task.WhenAll(ocr, translator);
    }

    public Task PreloadOcrAsync(CancellationToken token) => Run(ocrGate, () =>
    {
        local.PreloadOcr(token);
        return Task.FromResult(true);
    }, token);

    public Task<string> ReadAsync(SKBitmap crop, CancellationToken token) =>
        Run(ocrGate, () => Task.FromResult(local.Read(crop, token)), token);

    Task<bool> ForgetReadAsync(CancellationToken token) => Run(ocrGate, () =>
    {
        local.ForgetLastRead();
        return Task.FromResult(true);
    }, token);

    public Task PreloadLocalAsync(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(closing, this);
        return local.PreloadLocalAsync(token);
    }

    public Task UnloadLocalAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        local.RequestUnload();
        return Run(translationGate, () =>
        {
            local.ReleaseLocalIfUnused(token);
            return Task.FromResult(true);
        }, token);
    }

    public UsageSnapshot? Usage(int limit) => providers[Engine.GoogleCloud].Usage(limit);
    public UsageSnapshot? MyMemoryUsage(string email) => providers[Engine.MyMemory].Usage(MyMemory.DailyLimit(email));
    public UsageSnapshot? AiUsage(Engine mode, int limit)
    {
        if (!mode.IsAi()) throw new ArgumentOutOfRangeException(nameof(mode));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return providers[mode].Usage(limit);
    }
    public Task<(int Remaining, int Limit)?> OpenRouterQuotaAsync(string key, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(closing, this);
        return AiTranslation.OpenRouterQuotaAsync(key, client, token);
    }

    public Task<ServerModel[]> ListModelsAsync(Engine mode, int port, string token, CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(closing, this);
        return servers.ListModelsAsync(mode, port, token, cancel);
    }

    public UsageSnapshot? Usage(TranslationTarget target) =>
        providers.TryGetValue(target.Mode, out var provider) ? provider.Usage(target.Limit) : null;

    // Dashboard reads do not need credentials or the translation/OCR gates.
    public Task<UsageSnapshot?> ReadUsageAsync(Engine mode, int limit, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(closing, this);
        return providers.TryGetValue(mode, out var provider)
            ? Task.Run(() => provider.Usage(limit), token)
            : Task.FromResult<UsageSnapshot?>(null);
    }

    public ProviderPause? GetPause(TranslationTarget target) =>
        providers.GetValueOrDefault(target.Mode)?.GetPause(target.Credential);

    public ProviderPause? GetPause(Engine mode, string key, string email) =>
        providers.GetValueOrDefault(mode)?.GetPause(TranslationTarget.CredentialFor(mode, key, email));

    public bool QuotaPaused(Engine mode, string key, string email) => GetPause(mode, key, email) != null;

    public async Task<string> TranslateAsync(string[] phrases, CancellationToken token) =>
        (await TranslateAsync(phrases, TranslationTarget.Local, token).ConfigureAwait(false)).Text;

    public Task<TranslationResult> TranslateAsync(string[] phrases, Engine mode, string key, int limit,
                                                 CancellationToken token, string myMemoryEmail = "",
                                                 ServerOptions? server = null) =>
        TranslateAsync(phrases, new TranslationTarget(mode, key, limit, myMemoryEmail, server), token);

    public Task<TranslationResult> TranslateAsync(string[] phrases, TranslationTarget target, CancellationToken token) =>
        Run(translationGate, async () =>
        {
            TranslationResult result;
            if (target.Mode.IsLocalServer())
                result = await servers.TranslateAsync(phrases, target, token).ConfigureAwait(false);
            else if (providers.TryGetValue(target.Mode, out var provider))
            {
                var attempt = await provider.TranslateAsync(phrases, target, token).ConfigureAwait(false);
                if (attempt.Text == null)
                {
                    try
                    {
                        return local.Translate(phrases, token, attempt.Usage) with
                        {
                            LimitedProvider = attempt.PauseReason == null ? null : target.Mode,
                            LimitReason = attempt.PauseReason
                        };
                    }
                    catch (Exception) when (!token.IsCancellationRequested)
                    {
                        throw new ProviderException("No se pudo usar el modelo local de respaldo. Comprueba la carpeta Models.",
                            TranslationFailure.LocalModel);
                    }
                }
                result = new(attempt.Text, target.Mode, attempt.Cached, attempt.Usage, attempt.CrossedWarning);
            }
            else return local.Translate(phrases, token);

            // A cached response doesn't prove that the provider recovered.
            if (!result.Cached) local.ReleaseLocalIfUnused(token);
            return result;
        }, token);

    public Task ClearCacheAsync(CancellationToken token) => Task.WhenAll(
        ForgetReadAsync(token), Run(translationGate, () =>
        {
            foreach (var provider in providers.Values) provider.ClearCache();
            servers.ClearCache();
            local.ClearCache();
            return Task.FromResult(true);
        }, token));

    public ValueTask DisposeAsync()
    {
        lock (shutdownLock)
        {
            closing = true;
            return new(shutdown ??= Task.Run(DrainAsync));
        }
    }

    // Never release a model while a running operation owns it, or block the
    // UI thread on synchronous native disposal. All close paths share this task.
    async Task DrainAsync()
    {
        await translationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await ocrGate.WaitAsync().ConfigureAwait(false);
            try { await local.DisposeAsync().ConfigureAwait(false); }
            finally { ocrGate.Release(); }
        }
        finally { translationGate.Release(); }
    }
}
