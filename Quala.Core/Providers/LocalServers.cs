// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Quala.Core;

public sealed record ServerModel(string Id, string? DisplayName = null, bool Loaded = false)
{
    internal bool Legacy { get; init; }
    internal string? Reasoning { get; init; }
    public override string ToString() => Id;
}

// A local server is a separate trust boundary. Never use the cloud client,
// environment proxy, cookies, redirects, discovery URLs or OS credentials.
internal sealed class LocalServers(HttpClient? client)
{
    static readonly HttpClient Loopback = new(new HttpClientHandler
    {
        UseProxy = false, AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = 8 * 1024 * 1024 };

    static JsonElement Field(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var item) ? item : default;
    static string? Text(JsonElement value, string name) =>
        Field(value, name) is { ValueKind: JsonValueKind.String } item ? item.GetString() : null;
    static readonly JsonElement Empty = JsonSerializer.SerializeToElement(Array.Empty<int>());
    static JsonElement.ArrayEnumerator Items(JsonElement value) =>
        (value.ValueKind == JsonValueKind.Array ? value : Empty).EnumerateArray();
    static bool Has(JsonElement array, string name) =>
        Items(array).Any(item => item.ValueKind == JsonValueKind.String && item.GetString() == name);
    static bool Remote(JsonElement model) =>
        !string.IsNullOrWhiteSpace(Text(model, "remote_host")) || !string.IsNullOrWhiteSpace(Text(model, "remote_model"))
        || Field(model, "remote").ValueKind == JsonValueKind.True;
    static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && !id.Any(char.IsControl)
        && !id.EndsWith(":cloud", StringComparison.OrdinalIgnoreCase)
        && !id.EndsWith("-cloud", StringComparison.OrdinalIgnoreCase);

    static ProviderException Missing(Engine mode) =>
        new($"El modelo elegido ya no está disponible en {mode.Name()}. Actualiza la lista en Ajustes.");

    async Task<JsonElement> Request(Engine mode, int port, string key, string path, CancellationToken cancel,
                                    object? data = null, bool allowMissing = false)
    {
        if (!mode.IsLocalServer() || port is < 1 or > 65535)
            throw new ProviderException("El puerto debe estar entre 1 y 65535.");
        using var request = new HttpRequestMessage(data == null ? HttpMethod.Get : HttpMethod.Post,
            new Uri($"http://127.0.0.1:{port}/{path}"));
        if (mode == Engine.LmStudio && key.Length > 0)
        {
            if (!AiTranslation.ValidKey(key)) throw new ProviderException("Revisa el token de LM Studio.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }
        if (data != null) request.Content = JsonContent.Create(data);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(path is "api/chat" or "api/v1/chat" or "v1/chat/completions"
            ? TimeSpan.FromMinutes(3) : TimeSpan.FromSeconds(8));
        string name = mode.Name();
        try
        {
            using var response = await (client ?? Loopback).SendAsync(request, deadline.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound && allowMissing) return default;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ProviderException(mode == Engine.LmStudio ?
                    "LM Studio requiere autorización. Revisa el token en Ajustes." : "Ollama denegó el acceso local.");
            if (response.StatusCode == HttpStatusCode.NotFound && data != null) throw Missing(mode);
            if (mode == Engine.Ollama && path == "api/chat" && response.StatusCode == HttpStatusCode.InternalServerError)
            {
                // Ollama can include local paths and request data in errors. Only expose known causes.
                string body = await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);
                if (body.Contains("CUDA error", StringComparison.OrdinalIgnoreCase))
                    throw new ProviderException("Ollama falló en la GPU (CUDA, HTTP 500). Libera memoria de vídeo y vuelve a intentarlo o elige otro modelo.");
                throw new ProviderException("Ollama no pudo ejecutar el modelo (HTTP 500). Revisa el registro de Ollama o prueba otro modelo.");
            }
            if (!response.IsSuccessStatusCode)
                throw new ProviderException($"{name} devolvió HTTP {(int)response.StatusCode}. Revisa el puerto y la carga del modelo.");
            var root = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: deadline.Token)
                .ConfigureAwait(false);
            if (root.ValueKind != JsonValueKind.Object || Field(root, "error").ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
                throw new ProviderException($"{name} no completó la solicitud. Comprueba el modelo y la memoria disponible.");
            return root;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new ProviderException($"{name} tardó demasiado. Revisa el servidor y la carga del modelo.", TranslationFailure.Timeout);
        }
        catch (HttpRequestException)
        {
            throw new ProviderException($"No se pudo conectar a {name} en el puerto {port}. " +
                (mode == Engine.Ollama ? "Abre Ollama o ejecuta ollama serve." : "Inicia el servidor de LM Studio en Developer."),
                TranslationFailure.Connection);
        }
        catch (JsonException)
        {
            throw new ProviderException($"Respuesta incompatible con {name}. Revisa el puerto del servidor.", TranslationFailure.Protocol);
        }
    }

    public async Task<ServerModel[]> ListAsync(Engine mode, int port, string key, CancellationToken cancel)
    {
        bool ollama = mode == Engine.Ollama;
        var root = await Request(mode, port, key, ollama ? "api/tags" : "api/v1/models", cancel,
            allowMissing: !ollama).ConfigureAwait(false);
        bool legacy = root.ValueKind == JsonValueKind.Undefined;
        if (legacy) root = await Request(mode, port, key, "v1/models", cancel).ConfigureAwait(false);
        var models = Field(root, legacy ? "data" : "models");
        if (models.ValueKind != JsonValueKind.Array)
            throw new ProviderException($"No se reconoce la lista de {mode.Name()}. Comprueba el puerto.", TranslationFailure.Protocol);
        var result = new List<ServerModel>();
        foreach (var item in models.EnumerateArray())
        {
            string? id = ollama ? Text(item, "name") ?? Text(item, "model") : Text(item, legacy ? "id" : "key");
            if (id == null || !ValidId(id) || Remote(item) || Remote(Field(item, "details"))) continue;
            var caps = Field(item, "capabilities");
            if (ollama || legacy)
            {
                if (caps.ValueKind == JsonValueKind.Array ? !Has(caps, "completion")
                    : id.Contains("embed", StringComparison.OrdinalIgnoreCase)) continue;
                result.Add(new(id) { Legacy = legacy });
                continue;
            }
            if (Text(item, "type") != "llm") continue;
            var options = Field(Field(caps, "reasoning"), "allowed_options");
            string? reasoning = Has(options, "off") ? "off" : Has(options, "low") ? "low" : null;
            var loaded = Items(Field(item, "loaded_instances")).Select(x => Text(x, "id"))
                .Where(ValidId).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var variants = Items(Field(item, "variants")).Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString()).Where(ValidId).OfType<string>();
            foreach (string model in loaded.Concat(variants).Append(id).Distinct(StringComparer.Ordinal))
                result.Add(new(model, Text(item, "display_name"), loaded.Contains(model)) { Reasoning = reasoning });
        }
        return result.DistinctBy(m => m.Id).OrderByDescending(m => m.Loaded)
            .ThenBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<string> TranslateAsync(Engine mode, ServerOptions server, string key, string text,
                                             CancellationToken cancel)
    {
        // Check that the exact choice is still local before sending the captured text.
        var models = await ListAsync(mode, server.Port, key, cancel).ConfigureAwait(false);
        var model = models.FirstOrDefault(m => m.Id == server.Model) ?? throw Missing(mode);
        var payload = new Dictionary<string, object> { ["model"] = model.Id, ["stream"] = false };
        if (mode == Engine.Ollama || model.Legacy)
        {
            payload["messages"] = new[]
            {
                new { role = "system", content = AiTranslation.Instruction },
                new { role = "user", content = text }
            };
        }
        string path;
        if (mode == Engine.Ollama)
        {
            var info = await Request(mode, server.Port, "", "api/show", cancel, new { model = model.Id }).ConfigureAwait(false);
            var caps = Field(info, "capabilities");
            if (Remote(info) || Remote(Field(info, "details")) ||
                (caps.ValueKind == JsonValueKind.Array && !Has(caps, "completion"))) throw Missing(mode);
            if (Has(caps, "thinking"))
            {
                var levels = Field(Field(info, "thinking"), "values");
                if (Items(levels).Any(x => x.ValueKind == JsonValueKind.False)) payload["think"] = false;
                else if (Has(levels, "low")) payload["think"] = "low";
            }
            payload["options"] = new { temperature = 0.1, num_predict = 4096 };
            path = "api/chat";
        }
        else
        {
            payload["temperature"] = 0.1;
            if (model.Legacy)
            {
                payload["max_tokens"] = 4096;
                path = "v1/chat/completions";
            }
            else
            {
                payload["input"] = text;
                payload["system_prompt"] = AiTranslation.Instruction;
                payload["store"] = false;
                payload["max_output_tokens"] = 4096;
                if (model.Reasoning != null) payload["reasoning"] = model.Reasoning;
                path = "api/v1/chat";
            }
        }
        var response = await Request(mode, server.Port, key, path, cancel, payload).ConfigureAwait(false);
        string? answer;
        if (mode == Engine.Ollama)
        {
            answer = Text(response, "done_reason") == "length" || Field(response, "done").ValueKind == JsonValueKind.False
                ? null : Text(Field(response, "message"), "content");
        }
        else if (model.Legacy)
        {
            var choice = Items(Field(response, "choices")).FirstOrDefault();
            answer = Text(choice, "finish_reason") is null or "stop" ? Text(Field(choice, "message"), "content") : null;
        }
        else
        {
            answer = string.Join('\n', Items(Field(response, "output")).Where(x => Text(x, "type") == "message")
                .Select(x => Text(x, "content")));
        }
        if (string.IsNullOrWhiteSpace(answer))
            throw new ProviderException($"{mode.Name()} no devolvió una traducción completa. Prueba con menos texto u otro modelo.", TranslationFailure.Protocol);
        return answer.Trim();
    }
}
