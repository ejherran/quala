// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Text.Json;
using Quala.Core;
using Xunit;

namespace Quala.Tests;

public class LocalServerTests
{
    static CancellationToken Cancel => TestContext.Current.CancellationToken;
    static HttpResponseMessage Json(string data) => new(HttpStatusCode.OK) { Content = new StringContent(data) };

    sealed class Stub(Func<string, string, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public readonly List<(string Path, string? Key, string Body)> Calls = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Assert.Equal("127.0.0.1", request.RequestUri!.Host);
            Assert.Equal("http", request.RequestUri.Scheme);
            Assert.False(request.Headers.Contains("X-Goog-Api-Key"));
            string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancel);
            string path = request.RequestUri.AbsolutePath;
            Calls.Add((path, request.Headers.Authorization?.Parameter, body));
            return reply(path, body);
        }
    }

    const string Tags = """
        {"models":[{"name":"first:latest","capabilities":["completion"]},{"name":"other:q4"},
          {"name":"test:cloud"},{"name":"remote-alias","remote_model":"xyz"},
          {"name":"vector","capabilities":["embedding"]},{"name":"other:q4"}]}
        """;
    const string Studio = """
        {"models":[{"key":"first","type":"llm"},{"key":"vector","type":"embedding"},
          {"key":"decision","type":"decision"},{"key":"other:q4","type":"llm","display_name":"Other",
           "loaded_instances":[{"id":"other:q4"}],"capabilities":{"reasoning":{"allowed_options":["off","on"]}}}]}
        """;

    [Fact]
    public async Task OllamaUsesSelectedModelWithoutCloudCredentialsOrUsage()
    {
        using var folder = new TestFolder();
        using var mock = new Stub((path, _) => path switch
        {
            "/api/tags" => Json(Tags),
            "/api/show" => Json("""{"capabilities":["completion","thinking"],"thinking":{"values":[false,true]}}"""),
            "/api/chat" => Json("""{"message":{"content":"Hola","thinking":"ignored"},"done":true}"""),
            _ => throw new InvalidOperationException()
        });
        using var client = new HttpClient(mock);
        await using var pipeline = new Pipeline(folder.Path, client);
        var models = await pipeline.ListModelsAsync(Engine.Ollama, 11435, "", Cancel);
        Assert.Equal(["first:latest", "other:q4"], models.Select(m => m.Id));
        Assert.Single(mock.Calls);
        Task<TranslationResult> Send(string id, int port = 11435) =>
            pipeline.TranslateAsync(["Hello"], Engine.Ollama, "unrelated", 0, Cancel, server: new(port, id));
        var result = await Send("other:q4");
        Assert.Equal("Hola", result.Text);
        Assert.Equal(Engine.Ollama, result.Provider);
        Assert.Null(result.Usage);
        var payload = JsonSerializer.Deserialize<JsonElement>(mock.Calls.Last().Body);
        Assert.Equal("other:q4", payload.GetProperty("model").GetString());
        Assert.False(payload.GetProperty("stream").GetBoolean());
        Assert.False(payload.GetProperty("think").GetBoolean());
        Assert.Equal("Hello", payload.GetProperty("messages")[1].GetProperty("content").GetString());
        Assert.All(mock.Calls, c => Assert.Null(c.Key));
        Assert.True((await Send("other:q4")).Cached);
        Assert.False((await Send("first:latest")).Cached);
        Assert.False((await Send("other:q4", 11436)).Cached);
        await pipeline.ClearCacheAsync(Cancel);
        Assert.False((await Send("other:q4")).Cached);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task OllamaCudaFailureReportsTheDeviceProblemWithoutLeakingTheRawError()
    {
        using var mock = new Stub((path, _) => path switch
        {
            "/api/tags" => Json(Tags),
            "/api/show" => Json("""{"capabilities":["completion"]}"""),
            "/api/chat" => new(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("""{"error":"private info: llama-server process has terminated: CUDA error: shared object initialization failed"}""")
            },
            _ => throw new InvalidOperationException()
        });
        using var client = new HttpClient(mock);
        await using var pipeline = new Pipeline(client: client);
        var error = await Assert.ThrowsAsync<ProviderException>(() =>
            pipeline.TranslateAsync(["Hello"], Engine.Ollama, "", 0, Cancel, server: new(11434, "other:q4")));
        Assert.Contains("CUDA", error.Message);
        Assert.DoesNotContain("puerto", error.Message);
        Assert.DoesNotContain("private", error.Message);
    }

    [Fact]
    public async Task StudioOnlyUsesTextModelsAndDoesNotStoreConversations()
    {
        using var folder = new TestFolder();
        using var mock = new Stub((path, _) => path switch
        {
            "/api/v1/models" => Json(Studio),
            "/api/v1/chat" => Json("""{"output":[{"type":"reasoning","content":"hidden"},{"type":"message","content":"Buenos días"}]}"""),
            _ => throw new InvalidOperationException()
        });
        using var client = new HttpClient(mock);
        await using var pipeline = new Pipeline(folder.Path, client);
        var list = await pipeline.ListModelsAsync(Engine.LmStudio, 1234, "local-token", Cancel);
        Assert.Equal(["other:q4", "first"], list.Select(m => m.Id));
        Assert.True(list[0].Loaded);
        var result = await pipeline.TranslateAsync(["Good", "morning"], Engine.LmStudio, "local-token", 0, Cancel,
            server: new(1234, list[0].Id));
        Assert.Equal("Buenos días", result.Text);
        Assert.Null(result.Usage);
        Assert.All(mock.Calls, c => Assert.Equal("local-token", c.Key));
        var payload = JsonSerializer.Deserialize<JsonElement>(mock.Calls.Last().Body);
        Assert.Equal("other:q4", payload.GetProperty("model").GetString());
        Assert.Equal("off", payload.GetProperty("reasoning").GetString());
        Assert.False(payload.GetProperty("store").GetBoolean());
        Assert.Equal("Good\nmorning", payload.GetProperty("input").GetString());
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task LegacyStudioDiscoversOpenAiCompatibleModels()
    {
        using var mock = new Stub((path, _) => path switch
        {
            "/api/v1/models" => new(HttpStatusCode.NotFound),
            "/v1/models" => Json("""{"data":[{"id":"first"},{"id":"text-embedding"},{"id":"my-choice"}]}"""),
            "/v1/chat/completions" => Json("""{"choices":[{"message":{"content":"Continuar"}}]}"""),
            _ => throw new InvalidOperationException()
        });
        using var client = new HttpClient(mock);
        await using var pipeline = new Pipeline(client: client);
        var list = await pipeline.ListModelsAsync(Engine.LmStudio, 1234, "", Cancel);
        Assert.Equal(["first", "my-choice"], list.Select(m => m.Id));
        var result = await pipeline.TranslateAsync(["Continue"], Engine.LmStudio, "", 0, Cancel, server: new(1234, "my-choice"));
        Assert.Equal("Continuar", result.Text);
        Assert.Contains("my-choice", mock.Calls.Last().Body);
        Assert.All(mock.Calls, c => Assert.Null(c.Key));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("test:cloud")]
    [InlineData("other:q4")]
    [InlineData("")]
    public async Task MissingOrRemoteOllamaModelNeverReceivesText(string id)
    {
        using var mock = new Stub((path, _) => path == "/api/tags" ? Json(Tags) :
            Json("""{"remote_host":"https://example.org","capabilities":["completion"]}"""));
        using var client = new HttpClient(mock);
        await using var pipeline = new Pipeline(client: client);
        await Assert.ThrowsAsync<ProviderException>(() =>
            pipeline.TranslateAsync(["private"], Engine.Ollama, "", 0, Cancel, server: new(11434, id)));
        Assert.DoesNotContain(mock.Calls, c => c.Path == "/api/chat" || c.Body.Contains("private"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public async Task InvalidPortIsNotContacted(int port)
    {
        using var mock = new Stub((_, _) => Json(Studio));
        using var client = new HttpClient(mock);
        await using var pipeline = new Pipeline(client: client);
        await Assert.ThrowsAsync<ProviderException>(() => pipeline.ListModelsAsync(Engine.LmStudio, port, "", Cancel));
        Assert.Empty(mock.Calls);
    }

    [Theory]
    [InlineData(Engine.Ollama, "QUALA_TEST_OLLAMA_MODEL")]
    [InlineData(Engine.LmStudio, "QUALA_TEST_LM_STUDIO_MODEL")]
    public async Task OptionalInstalledModel(Engine mode, string variable)
    {
        string? model = Environment.GetEnvironmentVariable(variable);
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(model), "Se necesita un modelo local de prueba.");
        var settings = new Preferences().Server(mode) with { Model = model };
        using var folder = new TestFolder();
        await using var pipeline = new Pipeline(folder.Path);
        var result = await pipeline.TranslateAsync(["The door is closed."], mode, "", 0, Cancel, server: settings);
        TestContext.Current.TestOutputHelper?.WriteLine($"{mode.Name()} ({model}) → {result.Text}");
        Assert.Equal(mode, result.Provider);
        Assert.Contains("puerta", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<think>", result.Text);
    }
}
