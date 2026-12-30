// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Quala.Core;

public static class MyMemory
{
    public static bool ValidEmail(string email) => email.Length == 0 ||
        (email.Length <= 254 && !email.Any(char.IsWhiteSpace) && MailAddress.TryCreate(email, out var address)
        && address.Address == email && address.Host.Contains('.') && !address.Host.EndsWith('.'));

    public static int DailyLimit(string email)
    {
        email = email.Trim();
        return email.Length > 0 && ValidEmail(email) ? 50_000 : 5_000;
    }

    // MyMemory's q limit applies to UTF-8 bytes before URL encoding. Prefer
    // whitespace boundaries, and never cut a surrogate pair in a long word.
    static IEnumerable<(string Text, bool SpaceAfter)> Chunks(string line)
    {
        int start = 0;
        while (start < line.Length)
        {
            int bytes = 0, end = start, space = -1;
            while (end < line.Length)
            {
                Rune rune = Rune.GetRuneAt(line, end);
                if (bytes + rune.Utf8SequenceLength > 500) break;
                bytes += rune.Utf8SequenceLength;
                if (Rune.IsWhiteSpace(rune)) space = end;
                end += rune.Utf16SequenceLength;
            }
            if (end < line.Length && !char.IsWhiteSpace(line[end]) && space > start) end = space;
            string text = line[start..end].TrimEnd();
            start = end;
            while (start < line.Length && char.IsWhiteSpace(line[start])) start++;
            if (text.Length > 0) yield return (text, start != end || char.IsWhiteSpace(line[end - 1]));
        }
    }

    // Meter the exact q values. Spaces restored between chunks cost nothing.
    internal sealed class Segments(string[] phrases)
    {
        // One paragraph per request, including for callers outside the OCR UI.
        readonly (string Text, bool SpaceAfter)[][] lines = phrases
            .SelectMany(p => p.ReplaceLineEndings("\n").Split('\n'))
            .Select(p => Chunks(p).ToArray()).ToArray();
        public IEnumerable<string> Texts => lines.SelectMany(line => line.Select(part => part.Text));

        public string Assemble(IReadOnlyDictionary<string, string> translations)
        {
            var result = new StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) result.Append('\n');
                bool addSpace = false;
                foreach (var (text, space) in lines[i])
                {
                    if (addSpace) result.Append(' ');
                    result.Append(translations[text]);
                    addSpace = space;
                }
            }
            return result.ToString();
        }
    }

    internal static async Task<string> GetAsync(string text, string email, HttpClient client, CancellationToken cancel)
    {
        var uri = "https://api.mymemory.translated.net/get?langpair=en%7Ces&q=" + Uri.EscapeDataString(text);
        if (email.Length > 0) uri += "&de=" + Uri.EscapeDataString(email);
        using var response = await client.GetAsync(uri, cancel).ConfigureAwait(false);
        ProviderHttp.ThrowIfOutcomeUnknown((int)response.StatusCode);
        string body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new ProviderHttp.QuotaExceeded(response, RetryDelay(body));
        if (!response.IsSuccessStatusCode)
            throw new ProviderHttp.Rejected("MyMemory no pudo traducir el texto. Inténtalo más tarde.");

        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
        string Field(string name) => root.TryGetProperty(name, out var value) ? value.ToString() : "";
        string status = Field("responseStatus");
        if (int.TryParse(status, out int code)) ProviderHttp.ThrowIfOutcomeUnknown(code);
        string translated = root.TryGetProperty("responseData", out var data) && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("translatedText", out var value) && value.ValueKind == JsonValueKind.String
            ? WebUtility.HtmlDecode(value.GetString())!.Trim() : "";
        if (status == "429" || Field("quotaFinished").Equals("true", StringComparison.OrdinalIgnoreCase)
            || Field("quotaFinished") == "1" || QuotaMessage(Field("responseDetails")) || QuotaMessage(translated))
            throw new ProviderHttp.QuotaExceeded(response, RetryDelay(body));
        if (status != "200" || translated.Length == 0)
            throw new ProviderHttp.Rejected("MyMemory no devolvió una traducción válida. Revisa el correo opcional.");
        return translated;
    }

    static bool QuotaMessage(string text) =>
        text.Contains("USED ALL AVAILABLE FREE TRANSLATIONS", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("QUOTA EXCEEDED", StringComparison.OrdinalIgnoreCase);

    static TimeSpan RetryDelay(string body)
    {
        var match = Regex.Match(body, @"NEXT AVAILABLE IN\s+([0-9]{1,2})\s+HOURS?\s+([0-9]{1,2})\s+MINUTES?\s+([0-9]{1,2})\s+SECONDS?",
                                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        int Part(int n) => int.Parse(match.Groups[n].Value, System.Globalization.CultureInfo.InvariantCulture);
        return match.Success ? new TimeSpan(Part(1), Part(2), Part(3)) + TimeSpan.FromSeconds(1)
                             : TimeSpan.FromMinutes(15);
    }
}
