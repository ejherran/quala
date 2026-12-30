// SPDX-License-Identifier: GPL-3.0-or-later
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.Tokenizers;

namespace Quala.Core;

public sealed class LocalTranslator : IDisposable
{
    readonly InferenceSession decoder;
    readonly InferenceSession encoder;
    readonly Tokenizer source;
    readonly Dictionary<string, int> vocab;
    readonly string[] pieces;
    readonly int start, end, unknown;
    readonly string[] decoderInputs, initialOutputs, cachedOutputs;

    // Only stand-alone, all-caps interface commands. Let the model disambiguate
    // ordinary words in context (e.g. "back", "save" or "resume").
    static readonly Dictionary<string, string> Commands = new(StringComparer.Ordinal)
    {
        ["SAVE"] = "Guardar", ["LOAD"] = "Cargar", ["CONTINUE"] = "Continuar",
        ["SETTINGS"] = "Ajustes", ["OPTIONS"] = "Opciones", ["EXIT"] = "Salir",
        ["QUIT"] = "Salir", ["BACK"] = "Volver", ["MAIN MENU"] = "Menú principal",
    };

    public LocalTranslator() : this(CancellationToken.None) { }

    internal LocalTranslator(CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        using var file = File.OpenRead(Models.FilePath("source.spm"));
        source = SentencePieceTokenizer.Create(file, false, false);
        cancel.ThrowIfCancellationRequested();
        using (var stream = File.OpenRead(Models.FilePath("vocab.json")))
            vocab = JsonSerializer.Deserialize<Dictionary<string, int>>(stream) ?? throw new InvalidDataException();
        pieces = new string[vocab.Count];
        foreach (var (piece, id) in vocab) pieces[id] = piece;
        start = vocab["<pad>"]; end = vocab["</s>"]; unknown = vocab["<unk>"];

        cancel.ThrowIfCancellationRequested();
        decoder = Models.OpenDecoder();
        try
        {
            cancel.ThrowIfCancellationRequested();
            var past = decoder.InputNames.Where(n => n.StartsWith("past_key_values.", StringComparison.Ordinal))
                .OrderBy(n => n.Contains(".encoder.")).ToArray();
            decoderInputs = ["input_ids", "encoder_attention_mask", "encoder_hidden_states", "use_cache_branch", .. past];
            initialOutputs = ["logits", .. past.Select(n => n.Replace("past_key_values.", "present."))];
            cachedOutputs = initialOutputs.Where(n => !n.Contains(".encoder.")).ToArray();
            encoder = Models.OpenEncoder();
        }
        catch
        {
            decoder.Dispose();
            throw;
        }
    }

    public string Translate(string text, CancellationToken cancel = default)
    {
        cancel.ThrowIfCancellationRequested();
        return WithoutModel(text) ?? TranslateWithModel(text, cancel);
    }

    internal static string? WithoutModel(string text)
    {
        if (Commands.TryGetValue(text, out var label)) return label;
        // Bracketed labels have their own formatting even when all digits.
        return (text.StartsWith('[') && text.IndexOf(']') > 1) || text.Any(char.IsLetter) ? null : text;
    }

    internal string TranslateWithModel(string text, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        int close = text.IndexOf(']');
        if (text.StartsWith('[') && close > 1)
        {
            var labelText = TranslateLabel(text[1..close].Trim(), cancel);
            var rest = Translate(text[(close + 1)..].Trim(), cancel);
            return $"[{labelText}] {rest}".TrimEnd();
        }
        var sentences = Regex.Split(text, @"(?<=[?!])\s+(?=[A-Z])|(?<=[a-z]{3}\.)\s+(?=[A-Z])");
        if (sentences.Length == 1) return TranslateSentence(text, cancel);

        // Keep a little context for pronouns and register. Never merge across a
        // question or exclamation: the model can drop short dialogue turns.
        List<string> translated = [];
        for (int i = 0; i < sentences.Length;)
        {
            int count = 1;
            while (count < 3 && i + count < sentences.Length && sentences[i + count - 1].EndsWith('.'))
                count++;
            if (count > 1 && TryTranslateTogether(sentences[i..(i + count)], cancel) is { } group)
                translated.Add(group);
            else
                for (int j = 0; j < count; j++) translated.Add(TranslateSentence(sentences[i + j], cancel));
            i += count;
        }
        return string.Join(' ', translated);
    }

    string? TryTranslateTogether(string[] sentences, CancellationToken cancel)
    {
        // The dash is only a temporary separator. If the text already uses it,
        // or a boundary disappears in translation, translate each sentence alone.
        if (sentences.Any(s => s.Contains('—'))) return null;
        string passage = string.Join(" — ", sentences);
        if (source.CountTokens(passage) > 128) return null;
        string[] parts = TranslateSentence(passage, cancel).Split('—', StringSplitOptions.TrimEntries);
        if (parts.Length != sentences.Length) return null;

        // OPUS sometimes spells out or drops a quantity in prose. Numbered
        // segments encourage literal digits. Retry only when the digits changed.
        if (passage.Any(char.IsDigit) && !SameNumbers(sentences, parts))
        {
            if (passage.Contains('[') || passage.Contains(']')) return null;
            string numbered = string.Join(' ', sentences.Select((s, i) => $"[{i + 1}] {s}"));
            string[] fields = Regex.Split(TranslateSentence(numbered, cancel), @"\[(\d+)\]");
            if (fields.Length != sentences.Length * 2 + 1 || fields[0] != "") return null;
            for (int i = 0; i < sentences.Length; i++)
            {
                if (fields[i * 2 + 1] != (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)) return null;
                parts[i] = fields[i * 2 + 2].Trim();
            }
            if (!SameNumbers(sentences, parts)) return null;
        }
        for (int i = 0; i < parts.Length; i++)
        {
            char last = sentences[i][^1];
            if (!parts[i].Any(char.IsLetter) || (last is '.' or '?' or '!' && !parts[i].EndsWith(last)))
                return null;
        }
        return string.Join(' ', parts);
    }

    static bool SameNumbers(string[] source, string[] translated)
    {
        static IEnumerable<string> Digits(string s) => Regex.Matches(s, @"\d+").Select(m => m.Value);
        for (int i = 0; i < source.Length; i++)
            if (!Digits(source[i]).SequenceEqual(Digits(translated[i]))) return false;
        return true;
    }

    string TranslateLabel(string text, CancellationToken cancel)
    {
        // Title-case labels are usually noun phrases. Supply an article to
        // disambiguate a leading noun from an imperative, then remove it.
        if (!Regex.IsMatch(text, @"^[A-Z][a-z]+(?: [A-Z][a-z]+){1,4}$") ||
            text.StartsWith("The ", StringComparison.Ordinal) || text.StartsWith("An ", StringComparison.Ordinal))
            return Translate(text, cancel);
        string phrase = TranslateSentence("The " + text, cancel);
        string label = Regex.Replace(phrase, @"^(?:El|La|Los|Las) ", "");
        return label.Length == 0 ? Translate(text, cancel) : char.ToUpperInvariant(label[0]) + label[1..];
    }

    string TranslateSentence(string text, CancellationToken cancel)
    {
        if (text.Length > 5 && text.All(c => !char.IsLower(c)))
            text = text[..1] + text[1..].ToLowerInvariant();

        var words = source.EncodeToTokens(text, out _);
        List<string> translated = [];
        for (int i = 0; i < words.Count;)
        {
            int stop = Math.Min(words.Count, i + 160);
            if (stop < words.Count)
            {
                while (stop > i + 100 && !words[stop].Value.StartsWith('▁')) stop--;
            }
            long[] ids = new long[stop - i + 1];
            for (int j = i; j < stop; j++)
                ids[j - i] = vocab.GetValueOrDefault(words[j].Value, unknown);
            ids[^1] = end;
            translated.Add(Generate(ids, cancel));
            i = stop;
        }
        return string.Join(' ', translated);
    }

    string Generate(long[] ids, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        using var run = new RunOptions();
        using var sourceIds = OrtValue.CreateTensorValueFromMemory(ids, [1, ids.Length]);
        using var mask = OrtValue.CreateTensorValueFromMemory(Enumerable.Repeat(1L, ids.Length).ToArray(), [1, ids.Length]);
        using var encoded = encoder.Run(run, ["input_ids", "attention_mask"], [sourceIds, mask], encoder.OutputNames);
        long[] token = [start];
        bool[] cached = [false];
        using var tokenInput = OrtValue.CreateTensorValueFromMemory(token, [1, 1]);
        using var cacheFlag = OrtValue.CreateTensorValueFromMemory(cached, [1]);
        using var empty = OrtValue.CreateTensorValueFromMemory(Array.Empty<float>(), [1, 8, 0, 64]);
        OrtValue[] inputs = [tokenInput, mask, encoded[0], cacheFlag, .. Enumerable.Repeat(empty, initialOutputs.Length - 1)];
        var output = new StringBuilder();

        using var initial = decoder.Run(run, decoderInputs, inputs, initialOutputs);
        var current = initial;
        try
        {
            int limit = Math.Min(340, ids.Length * 3 + 14);
            for (int step = 0; step < limit; step++)
            {
                cancel.ThrowIfCancellationRequested();
                var scores = current[0].GetTensorMutableDataAsSpan<float>();
                scores[start] = float.NegativeInfinity; // Never emit padding.
                int best = TensorPrimitives.IndexOfMax(scores);
                if (best == end) break;
                output.Append(pieces[best]);
                if (step + 1 == limit) break;

                // First pass fills both caches. Later passes only replace the decoder
                // prefix, keeping the encoder tensors owned by initial alive.
                int i = 4;
                foreach (var tensor in current.Skip(1)) inputs[i++] = tensor;
                token[0] = best;
                cached[0] = true;
                var next = decoder.Run(run, decoderInputs, inputs, cachedOutputs);
                if (current != initial) current.Dispose();
                current = next;
            }
        }
        finally { if (current != initial) current.Dispose(); }
        return output.ToString().Replace('▁', ' ').Trim();
    }

    public void Dispose() { decoder.Dispose(); encoder.Dispose(); }
}
