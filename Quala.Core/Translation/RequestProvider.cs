// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

// AI providers charge one request per selection. Keep the whole context.
internal sealed class RequestProvider(Engine mode, string folder, TimeProvider clock, HttpClient? client)
    : OnlineProvider(mode, folder, clock)
{
    protected override async Task<OnlineAttempt> TranslateCoreAsync(string[] phrases, TranslationTarget target,
                                                                   UsageSnapshot usage, CancellationToken token)
    {
        string text = string.Join('\n', phrases);
        string key = target.Credential;
        string id = TranslationCache.Id(key) + text;
        if (Cache.Find(id) is { } hit) return new(hit, usage, Cached: true);
        if (usage.Exhausted) return new(null, usage);
        if (!AiTranslation.ValidKey(key))
            throw new ProviderHttp.Rejected($"Revisa la clave de {target.Mode.Name()} en Ajustes.");
        var (translated, reserved) = await SendAsync(1, target.Limit,
            () => AiTranslation.SendAsync(target.Mode, key, text, client, token), token).ConfigureAwait(false);
        if (translated == null) return new(null, reserved);
        Cache.Add(id, translated);
        return new(translated, reserved, CrossedWarning: !usage.Warning && reserved is { Warning: true });
    }
}
