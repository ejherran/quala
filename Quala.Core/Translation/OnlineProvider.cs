// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

// An empty attempt requests on-device translation of the entire selection.
// No provider receives another provider's credentials or partial translations.
internal readonly record struct OnlineAttempt(string? Text, UsageSnapshot? Usage, bool Cached = false,
                                              bool CrossedWarning = false, string? PauseReason = null);

internal abstract class OnlineProvider(Engine mode, string folder, TimeProvider clock)
{
    readonly UsageCounter counter = new(folder, clock, mode);
    protected readonly TranslationCache Cache = new();
    sealed record Pause(string CredentialId, DateTimeOffset Until, string Reason);
    volatile Pause? pause;

    public virtual void ClearCache() => Cache.Clear();

    public UsageSnapshot? Usage(int limit) => counter.Get(limit);

    public ProviderPause? GetPause(string credential)
    {
        var current = pause;
        if (current == null) return null;
        var remaining = current.Until - clock.GetUtcNow();
        return remaining > TimeSpan.Zero && current.CredentialId == TranslationCache.Id(credential)
            ? new ProviderPause(current.Reason, remaining) : null;
    }

    public async Task<OnlineAttempt> TranslateAsync(string[] phrases, TranslationTarget target, CancellationToken token)
    {
        if (mode == Engine.MyMemory && !MyMemory.ValidEmail(target.Credential))
            throw new ProviderHttp.Rejected("Revisa el correo de MyMemory en Ajustes.");
        if (GetPause(target.Credential) is { } paused) return new(null, null, PauseReason: paused.Reason);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(target.Limit);
        if (counter.Get(target.Limit) is not { } usage) return new(null, null);
        try
        {
            return await TranslateCoreAsync(phrases, target, usage, token).ConfigureAwait(false);
        }
        catch (ProviderHttp.QuotaExceeded exhausted)
        {
            var now = clock.GetUtcNow();
            string reason = exhausted.Reason ?? $"{mode.Name()} indicó un límite de uso.";
            pause = new Pause(TranslationCache.Id(target.Credential), exhausted.RetryAt(now), reason);
            return new(null, null, PauseReason: reason);
        }
    }

    protected abstract Task<OnlineAttempt> TranslateCoreAsync(string[] phrases, TranslationTarget target,
                                                              UsageSnapshot usage, CancellationToken token);

    // After dispatch only a confirmed rejection releases the reservation.
    // Timeouts, cancellations in flight and incomplete replies keep the charge.
    protected async Task<(T? Value, UsageSnapshot? Usage)> SendAsync<T>(
        int units, int limit, Func<Task<T>> send, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        var (reserved, period) = counter.Reserve(units, limit, token);
        if (period == null) return (null, reserved);
        if (token.IsCancellationRequested)
        {
            // The write completed after cancellation. Nothing was sent yet.
            counter.Refund(period, units);
            token.ThrowIfCancellationRequested();
        }
        try { return (await send().ConfigureAwait(false), reserved); }
        catch (ProviderHttp.Rejected)
        {
            counter.Refund(period, units);
            throw;
        }
    }
}
