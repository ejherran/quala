// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Quala.Core;
using Xunit;

namespace Quala.Tests;

public class AiTests
{
    sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2027, 1, 2, 23, 59, 59, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone { get; } =
            TimeZoneInfo.CreateCustomTimeZone("UTC-05", TimeSpan.FromHours(-5), "Test", "Test");
    }

    sealed class ChatStub : HttpMessageHandler
    {
        public readonly List<(string Url, string Key, JsonElement Json)> Calls = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.False(request.Headers.Contains("X-Goog-Api-Key"));
            Assert.Equal("application/json", request.Content?.Headers.ContentType?.MediaType);
            var json = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
            Calls.Add((request.RequestUri!.AbsoluteUri, request.Headers.Authorization!.Parameter!, json));
            return Success();
        }
    }

    static HttpResponseMessage Success(string finish = "stop") => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new { choices = new[] { new { finish_reason = finish,
            message = new { content = "Continuar\nSalir", reasoning = "ignored" } } } })
    };

    static CancellationToken Cancel => TestContext.Current.CancellationToken;
    static Task<TranslationResult> Send(Pipeline pipe, Engine mode, string text = "Continue", int limit = 5,
                                        string key = "test-token") =>
        pipe.TranslateAsync([text], mode, key, limit, Cancel, "hidden@example.org");

    [Theory]
    [InlineData(Engine.Gemini, "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", "gemini-3.1-flash-lite")]
    [InlineData(Engine.Groq, "https://api.groq.com/openai/v1/chat/completions", "openai/gpt-oss-20b")]
    [InlineData(Engine.OpenRouter, "https://openrouter.ai/api/v1/chat/completions", "google/gemma-4-26b-a4b-it:free")]
    [InlineData(Engine.OpenAI, "https://api.openai.com/v1/chat/completions", "gpt-6-luna")]
    public async Task OneRequestPerSelectionUsesOnlyChosenEndpointAndCredential(Engine mode, string url, string model)
    {
        using var folder = new TestFolder();
        using var api = new ChatStub();
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http);
        string[] lines = ["Continue", "Exit"];
        var result = await pipe.TranslateAsync(lines, mode, "chosen-key", 5, Cancel, "hidden@example.org");
        Assert.Equal(mode, result.Provider);
        Assert.Equal("Continuar\nSalir", result.Text);
        Assert.Equal(new UsageSnapshot(1,5), result.Usage);
        Assert.True((await pipe.TranslateAsync(lines, mode, "chosen-key", 5, Cancel)).Cached);
        var request = Assert.Single(api.Calls);
        Assert.Equal(url, request.Url);
        Assert.Equal("chosen-key", request.Key);
        Assert.Equal(model, request.Json.GetProperty("model").GetString());
        Assert.DoesNotContain("hidden@example.org", request.Json.GetRawText());
        Assert.DoesNotContain("chosen-key", request.Json.GetRawText());
        var messages = request.Json.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        var instructions = messages[0].GetProperty("content").GetString();
        Assert.Contains("Spanish", instructions);
        Assert.DoesNotContain("game", instructions, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("formality", instructions);
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Equal("Continue\nExit", messages[1].GetProperty("content").GetString());
        if (mode == Engine.OpenRouter)
        {
            var provider = request.Json.GetProperty("provider");
            Assert.True(provider.GetProperty("allow_fallbacks").GetBoolean());
            Assert.Equal(3, provider.GetProperty("max_price").EnumerateObject().Count());
            foreach (var price in provider.GetProperty("max_price").EnumerateObject())
                Assert.Equal(0, price.Value.GetInt32());
        }
        if (mode == Engine.Groq) Assert.False(request.Json.GetProperty("include_reasoning").GetBoolean());
        if (mode == Engine.OpenAI)
        {
            Assert.False(request.Json.GetProperty("store").GetBoolean());
            Assert.Equal("none", request.Json.GetProperty("reasoning_effort").GetString());
            Assert.True(request.Json.GetProperty("max_completion_tokens").GetInt32() > 0);
            Assert.False(request.Json.TryGetProperty("max_tokens", out _));
            Assert.False(request.Json.TryGetProperty("provider", out _));
        }
        var persisted = File.ReadAllText(Assert.Single(Directory.GetFiles(folder.Path)));
        Assert.DoesNotContain("chosen-key", persisted);
        Assert.DoesNotContain("Continue", persisted);
        Assert.Equal(0, pipe.Usage(100)?.Used);
        Assert.Equal(0, pipe.MyMemoryUsage("")?.Used);
    }

    [Fact]
    public async Task PerProviderBudgetsPersistAcrossRestartCacheClearAndKeyChange()
    {
        using var folder = new TestFolder();
        using var api = new ChatStub();
        using var http = new HttpClient(api);
        var clock = new Clock();
        await using (var pipe = new Pipeline(folder.Path, http, clock))
        {
            foreach (var mode in AiTranslation.Engines)
            {
                Assert.False((await Send(pipe, mode)).Cached);
                Assert.True((await Send(pipe, mode)).Cached);
            }
            Assert.Equal(4, api.Calls.Count);
            await pipe.ClearCacheAsync(Cancel);
            Assert.Equal(2, (await Send(pipe, Engine.Gemini)).Usage?.Used);
            Assert.Equal(3, (await Send(pipe, Engine.Gemini, key: "replacement")).Usage?.Used);
            Assert.True((await Send(pipe, Engine.Gemini, "Exit")).CrossedWarning);
            Assert.False((await Send(pipe, Engine.Gemini, "Exit")).CrossedWarning);
            Assert.True((await Send(pipe, Engine.Gemini, "New Game")).Usage?.Exhausted);
            Assert.True((await Send(pipe, Engine.Gemini, "Exit")).Cached);
        }
        await using var restarted = new Pipeline(folder.Path, http, clock);
        Assert.Equal(1, restarted.AiUsage(Engine.Groq, 5)?.Used);
        Assert.Equal(1, restarted.AiUsage(Engine.OpenRouter, 5)?.Used);
        Assert.Equal(1, restarted.AiUsage(Engine.OpenAI, 5)?.Used);
        var local = await Send(restarted, Engine.Gemini, "EXIT");
        Assert.Equal(Engine.Local, local.Provider);
        Assert.Equal("Salir", local.Text);
        Assert.Equal(5, local.Usage?.Used);
        Assert.Equal(8, api.Calls.Count);
        clock.Now = clock.Now.AddSeconds(1);
        Assert.Equal(0, restarted.AiUsage(Engine.OpenRouter, 5)?.Used);
        Assert.Equal(1, restarted.AiUsage(Engine.Groq, 5)?.Used);
        clock.Now = clock.Now.AddHours(5);
        Assert.Equal(0, restarted.AiUsage(Engine.Groq, 5)?.Used);
        Assert.Equal(0, restarted.AiUsage(Engine.OpenAI, 5)?.Used);
        Assert.Equal(5, restarted.AiUsage(Engine.Gemini, 5)?.Used);
        clock.Now = clock.Now.AddHours(3);
        Assert.Equal(0, restarted.AiUsage(Engine.Gemini, 5)?.Used);
        Assert.Equal(1, (await Send(restarted, Engine.Gemini, "Exit")).Usage?.Used);
    }

    [Theory]
    [InlineData(Engine.Gemini, 429)]
    [InlineData(Engine.Groq, 429)]
    [InlineData(Engine.OpenRouter, 402)]
    [InlineData(Engine.OpenRouter, 403)]
    [InlineData(Engine.OpenRouter, 200)]
    [InlineData(Engine.OpenAI, 429)]
    public async Task QuotaFallsDirectlyToDeviceAndRespectsServerDelay(Engine mode, int status)
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        using var api = new ProviderStub(req =>
        {
            Assert.Equal(mode.Provider().Endpoint, req.RequestUri!.AbsoluteUri);
            var response = new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent(status == 403
                    ? """{"error":{"code":403,"metadata":{"limit_source":"openrouter_guardrail_budget"}}}"""
                    : """{"error":{"code":429,"details":[{"retryDelay":"8.5s"}]}}""")
            };
            if (mode != Engine.Gemini)
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(9));
            return response;
        });
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        var result = await Send(pipe, mode, "NEW GAME");
        Assert.Equal(Engine.Local, result.Provider);
        Assert.Equal(mode, result.LimitedProvider);
        Assert.Equal("Nueva partida", result.Text);
        Assert.Equal(0, pipe.AiUsage(mode, 5)?.Used);
        clock.Now = clock.Now.AddSeconds(8);
        Assert.Equal(Engine.Local, (await Send(pipe, mode, "EXIT")).Provider);
        Assert.False(pipe.QuotaPaused(Engine.GoogleCloud, "test-token", ""));
        Assert.False(pipe.QuotaPaused(mode, "other", ""));
        Assert.Equal(1, api.Calls);
        clock.Now = clock.Now.AddSeconds(1);
        Assert.False(pipe.QuotaPaused(mode, "test-token", ""));
    }

    [Fact]
    public async Task OpenRouterBusyThenRecoveryPreservesTheSelectionAndCounter()
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        int calls = 0;
        using var api = new ProviderStub(_ => ++calls == 1 ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Content = new StringContent("""{"error":{"message":"Provider returned error","code":429}}""")
        } : Success());
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        var busy = await Send(pipe, Engine.OpenRouter);
        Assert.Equal(Engine.Local, busy.Provider);
        Assert.Contains("temporalmente", busy.LimitReason);
        Assert.Equal(0, pipe.AiUsage(Engine.OpenRouter, 50)?.Used);
        Assert.Equal(Engine.Local, (await Send(pipe, Engine.OpenRouter)).Provider);
        Assert.Equal(1, calls);
        clock.Now = clock.Now.AddSeconds(3);
        var translated = await Send(pipe, Engine.OpenRouter);
        Assert.Equal(Engine.OpenRouter, translated.Provider);
        Assert.Equal(1, translated.Usage?.Used);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ExplicitDailyRouterLimitWaitsForUtcMidnight()
    {
        using var folder = new TestFolder();
        var clock = new Clock { Now = new(2027, 1, 2, 23, 45, 0, TimeSpan.Zero) };
        using var api = new ProviderStub(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            { Content = new StringContent("""{"error":{"message":"Rate limit exceeded: free-models-per-day"}}""") });
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        var result = await Send(pipe, Engine.OpenRouter);
        Assert.Contains("cuota diaria", result.LimitReason);
        Assert.Equal(TimeSpan.FromMinutes(15), pipe.GetPause(Engine.OpenRouter, "test-token", "")?.Remaining);
        clock.Now = clock.Now.AddMinutes(15);
        Assert.Null(pipe.GetPause(Engine.OpenRouter, "test-token", ""));
    }

    [Fact]
    public async Task OpenRouterUsesResetInMillisecondsAndHonorsNonRetryableErrors()
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        int attempts = 0;
        using var api = new ProviderStub(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                { Content = new StringContent("""{"error":{"message":"free-models-per-minute"}}""") };
            if (++attempts == 1)
                response.Headers.Add("X-RateLimit-Reset", clock.Now.AddSeconds(27).ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
            else response.Headers.Add("X-Should-Retry", "false");
            return response;
        });
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        var limit = await Send(pipe, Engine.OpenRouter);
        Assert.Contains("frecuencia", limit.LimitReason);
        Assert.Equal(TimeSpan.FromSeconds(27), pipe.GetPause(Engine.OpenRouter, "test-token","")?.Remaining);
        clock.Now = clock.Now.AddSeconds(27);
        var error = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Send(pipe, Engine.OpenRouter));
        Assert.Contains("menos texto", error.Message);
        Assert.False(pipe.QuotaPaused(Engine.OpenRouter, "test-token",""));
    }

    [Fact]
    public async Task OpenRouterFreeQuotaIsReadOnlyAndIndependentOfLocalLimit()
    {
        using var folder = new TestFolder();
        using var api = new ProviderStub(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://openrouter.ai/api/v1/key", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("router-test", request.Headers.Authorization?.Parameter);
            Assert.Null(request.Content);
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":{"free_model_daily_requests":{"used":2,"limit":50,"remaining":48}}}""")
            };
        });
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http);
        Assert.Equal((48,50), await pipe.OpenRouterQuotaAsync("router-test", Cancel));
        Assert.Equal(new UsageSnapshot(0,12), pipe.AiUsage(Engine.OpenRouter,12));
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task OpenAiBillingRefusalUsesOnlyLocalAndExplainsTheProblem()
    {
        using var folder = new TestFolder();
        using var api = new ProviderStub(req =>
        {
            Assert.Equal("api.openai.com", req.RequestUri!.Host);
            return new(HttpStatusCode.TooManyRequests)
                { Content = new StringContent("""{"error":{"code":"insufficient_quota","message":"secret test-token"}}""") };
        });
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http);
        var result = await Send(pipe, Engine.OpenAI, "EXIT");
        Assert.Equal(Engine.Local, result.Provider);
        Assert.Contains("saldo", result.LimitReason);
        Assert.DoesNotContain("test-token", result.LimitReason);
        Assert.Equal(0, pipe.AiUsage(Engine.OpenAI,50)?.Used);
        Assert.False(pipe.QuotaPaused(Engine.OpenRouter, "test-token", ""));
        Assert.Equal(1,api.Calls);
    }

    [Fact]
    public async Task InvalidKeyAndTruncatedOutputNeverLeakOrEnterCache()
    {
        using var folder = new TestFolder();
        int n = 0;
        using var api = new ProviderStub(_ => ++n switch
        {
            1 => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("secret test-token") },
            2 => Success("length"),
            _ => Success()
        });
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http);
        const Engine mode = Engine.Groq;
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Send(pipe, mode, key: "x\ny"));
        Assert.Equal(0, api.Calls);
        var denial = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Send(pipe, mode));
        Assert.DoesNotContain("test-token", denial.Message);
        Assert.Equal(0, pipe.AiUsage(mode, 5)?.Used);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Send(pipe, mode));
        Assert.False((await Send(pipe, mode)).Cached);
        Assert.Equal(2, pipe.AiUsage(mode, 5)?.Used);
        Assert.Equal(3, api.Calls);
    }

    [Fact]
    public async Task UnreadableCounterAndCancellationSendNothing()
    {
        using var folder = new TestFolder();
        using var api = new ChatStub();
        using var http = new HttpClient(api);
        await using var pipe = new Pipeline(folder.Path, http);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            pipe.TranslateAsync(["Exit"], Engine.Groq, "test", 5, new CancellationToken(true)));
        File.WriteAllText(Path.Combine(folder.Path, "groq-usage.json"), "{");
        Assert.Equal(Engine.Local, (await Send(pipe, Engine.Groq, "EXIT")).Provider);
        Assert.Empty(api.Calls);
    }
}
