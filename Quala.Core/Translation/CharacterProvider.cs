// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text;

namespace Quala.Core;

// Meter uncached Unicode characters. Google persists its encrypted cache,
// whereas MyMemory splits long phrases and keeps all results in memory.
internal sealed class CharacterProvider(Engine mode, string folder, TimeProvider clock, HttpClient? client)
    : OnlineProvider(mode, folder, clock)
{
    readonly string? cachePath = mode == Engine.GoogleCloud ? Path.Combine(folder, "cloud-cache.bin") : null;
    readonly TimeProvider time = clock;
    string? cacheKeyId;

    protected override async Task<OnlineAttempt> TranslateCoreAsync(string[] phrases, TranslationTarget target,
                                                                   UsageSnapshot usage, CancellationToken token)
    {
        bool memory = target.Mode == Engine.MyMemory;
        string credential = target.Credential;
        if (cachePath != null)
        {
            if (string.IsNullOrWhiteSpace(credential))
            {
                if (usage.Exhausted) return new(null, usage);
                throw new ProviderException("Añade tu clave de Google Cloud en Ajustes.");
            }
            string keyId = TranslationCache.Id(credential);
            if (cacheKeyId != keyId)
            {
                Cache.Load(cachePath, credential);
                cacheKeyId = keyId;
            }
        }

        var segments = memory ? new MyMemory.Segments(phrases) : null;
        // Keep an independent map for this capture so eviction never changes its result.
        var found = new Dictionary<string, string>();
        var missing = new List<string>();
        long needed = 0;
        foreach (string phrase in (segments?.Texts ?? phrases).Distinct(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (Cache.Find(phrase) is { } hit) found[phrase] = hit;
            else
            {
                missing.Add(phrase);
                needed += phrase.EnumerateRunes().Count();
            }
        }
        // Never send half a selection when the balance is insufficient.
        if (needed > usage.Remaining) return new(null, usage);
        UsageSnapshot? current = usage;
        foreach (string[] batch in missing.Chunk(memory ? 1 : 128))
        {
            int count = batch.Sum(s => s.EnumerateRunes().Count());
            async Task<string[]> TranslateBatchAsync() => memory
                ? [await MyMemory.GetAsync(batch[0], credential, client ?? ProviderHttp.Client, token).ConfigureAwait(false)]
                : await GoogleCloud.SendBatchAsync(batch, credential, client, time, token).ConfigureAwait(false);
            var (translations, reserved) = await SendAsync(count, target.Limit, TranslateBatchAsync, token).ConfigureAwait(false);
            if (translations == null) return new(null, reserved);
            current = reserved;
            for (int i = 0; i < batch.Length; i++)
            {
                found[batch[i]] = translations[i];
                Cache.Add(batch[i], translations[i]);
            }
            if (cachePath != null) Cache.Save(cachePath, credential);
        }
        string text = segments?.Assemble(found) ?? string.Join('\n', phrases.Select(p => found[p]));
        return new(text, current, missing.Count == 0, !usage.Warning && current is { Warning: true });
    }

    public override void ClearCache()
    {
        if (cachePath != null && Directory.Exists(Path.GetDirectoryName(cachePath)))
        {
            File.Delete(cachePath);
            File.Delete(cachePath + ".tmp");
        }
        base.ClearCache();
    }
}
