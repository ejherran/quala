// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static Quala.Core.ProviderHttp;

namespace Quala.Core;

internal static class GoogleCloud
{
    static TimeSpan? GoogleQuota(string error, DateTimeOffset now)
    {
        // Google also returns 403 for invalid credentials. Only pause for quota errors.
        bool Has(string value) => error.Contains(value, StringComparison.OrdinalIgnoreCase);
        if (Has("dailyLimitExceeded") || Has("daily limit exceeded") || Has("per day"))
        {
            var pacific = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
            var midnight = TimeZoneInfo.ConvertTime(now, pacific).Date.AddDays(1);
            return TimeZoneInfo.ConvertTimeToUtc(midnight, pacific) - now.UtcDateTime;
        }
        return Has("quotaExceeded") || Has("quota exceeded") || Has("rateLimitExceeded") ||
               Has("rate limit exceeded") || Has("RESOURCE_EXHAUSTED") || Has("RATE_LIMIT_EXCEEDED")
            ? TimeSpan.FromMinutes(1) : null;
    }

    internal static async Task<string[]> SendBatchAsync(string[] batch, string key, HttpClient? client,
                                                         TimeProvider clock, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            "https://translation.googleapis.com/language/translate/v2");
        request.Headers.Add("X-Goog-Api-Key", key);
        request.Content = JsonContent.Create(new { q = batch, source = "en", target = "es", format = "text" });
        using var response = await (client ?? Client).SendAsync(request, cancel).ConfigureAwait(false);
        ThrowIfOutcomeUnknown((int)response.StatusCode);
        if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden)
        {
            var retry = GoogleQuota(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false), clock.GetUtcNow());
            if (retry.HasValue || response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new QuotaExceeded(response, retry ?? TimeSpan.FromMinutes(1));
        }
        if (!response.IsSuccessStatusCode)
            throw new Rejected(response.StatusCode switch
            {
                HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest =>
                    "Comprueba la clave, los permisos y la activación de Cloud Translation API.",
                _ => "Google Translate no pudo traducir el texto. Inténtalo más tarde."
            });
        // Validate the entire batch before publishing any segment to the cache.
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false));
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("translations", out var items) ||
                items.ValueKind != JsonValueKind.Array || items.GetArrayLength() != batch.Length)
                throw new InvalidDataException();
            var translations = new string[batch.Length];
            for (int i = 0; i < translations.Length; i++)
            {
                var item = items[i];
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("translatedText", out var text) ||
                    text.ValueKind != JsonValueKind.String) throw new InvalidDataException();
                var decoded = WebUtility.HtmlDecode(text.GetString()) ?? "";
                if (!string.IsNullOrWhiteSpace(batch[i]) && string.IsNullOrWhiteSpace(decoded))
                    throw new InvalidDataException();
                translations[i] = decoded;
            }
            return translations;
        }
        catch (JsonException) { throw new InvalidDataException(); }
    }
}
