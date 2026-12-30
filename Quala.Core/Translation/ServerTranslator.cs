// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

// Cache entries belong to a single loopback endpoint, model and token.
internal sealed class ServerTranslator(HttpClient? client)
{
    readonly LocalServers servers = new(client);
    readonly Dictionary<Engine, TranslationCache> caches = new()
    {
        [Engine.Ollama] = new(), [Engine.LmStudio] = new()
    };

    public Task<ServerModel[]> ListModelsAsync(Engine mode, int port, string token, CancellationToken cancel) =>
        servers.ListAsync(mode, port, token, cancel);

    public async Task<TranslationResult> TranslateAsync(string[] phrases, TranslationTarget target, CancellationToken token)
    {
        var mode = target.Mode;
        var server = target.Server;
        var key = target.Credential;
        if (server == null || string.IsNullOrWhiteSpace(server.Model))
            throw new ProviderException($"Elige un modelo de {mode.Name()} en Ajustes.");
        string text = string.Join('\n', phrases);
        var cache = caches[mode];
        string id = $"{server.Port}/{TranslationCache.Id(server.Model)}/{TranslationCache.Id(key)}/{text}";
        if (cache.Find(id) is { } hit) return new(hit, mode, true, null);
        string translated = await servers.TranslateAsync(mode, server, key, text, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        cache.Add(id, translated);
        return new(translated, mode, false, null);
    }

    public void ClearCache()
    {
        foreach (var cache in caches.Values) cache.Clear();
    }
}
