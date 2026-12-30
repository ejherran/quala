// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Web;
using Quala.Core;
using Xunit;

namespace Quala.Tests;

public class MyMemoryTests
{
    sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2027,1,1,7,30,0,TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone { get; } =
            TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(-5), "Test", "Test");
    }
    const string Email = "user+games@example.org";
    static CancellationToken Cancel => TestContext.Current.CancellationToken;
    static Task<TranslationResult> Send(Pipeline pipe, string[] phrases, string email = "") =>
        pipe.TranslateAsync(phrases, Engine.MyMemory, "google-secret", 1, Cancel, email);

    [Fact]
    public async Task ParagraphBoundariesNeverReachTheQuery()
    {
        using var folder = new TestFolder();
        var received = new List<string>();
        using var http = new HttpClient(new ProviderStub(request =>
        {
            received.Add(HttpUtility.ParseQueryString(request.RequestUri!.Query)["q"]!);
            return ProviderStub.Translation("Texto");
        }));
        await using var pipe = new Pipeline(folder.Path, http);
        var result = await Send(pipe, ["One\r\nTwo\u2029Three"]);
        Assert.Equal(["One", "Two", "Three"], received);
        Assert.Equal("Texto\nTexto\nTexto", result.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Email)]
    public async Task OnlySelectedProviderReceivesItsParameters(string email)
    {
        using var folder = new TestFolder();
        const string line = "Does A & B win? #1+";
        using var stub = new ProviderStub(req =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal("https://api.mymemory.translated.net/get", req.RequestUri!.GetLeftPart(UriPartial.Path));
            var args = HttpUtility.ParseQueryString(req.RequestUri.Query);
            Assert.Equal("en|es", args["langpair"]);
            Assert.Equal(line, args["q"]);
            Assert.Equal(email.Length == 0 ? null : email, args["de"]);
            Assert.Equal(email.Length == 0 ? 2 : 3, args.Count);
            Assert.DoesNotContain("google-secret", req.ToString());
            Assert.False(req.Headers.Contains("X-Goog-Api-Key"));
            return ProviderStub.Translation("¿Ganan A &amp; B?");
        });
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http);
        var first = await Send(pipe, [line,line], email);
        Assert.Equal("¿Ganan A & B?\n¿Ganan A & B?", first.Text);
        Assert.Equal(Engine.MyMemory, first.Provider);
        Assert.Equal(new UsageSnapshot(line.Length, email.Length == 0 ? 5_000 : 50_000), first.Usage);
        Assert.False(first.Cached);
        Assert.True((await Send(pipe,[line],email)).Cached);
        Assert.Equal(1, stub.Calls);
        await pipe.ClearCacheAsync(Cancel);
        Assert.Equal(line.Length, pipe.MyMemoryUsage(email)?.Used);
        Assert.False((await Send(pipe,[line],email)).Cached);
        Assert.Equal(2, stub.Calls);
        Assert.Equal(2 * line.Length, pipe.MyMemoryUsage(email)?.Used);
        var file = Assert.Single(Directory.GetFiles(folder.Path));
        Assert.Equal("mymemory-usage.json", Path.GetFileName(file));
        using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal(["Day", "Used"], saved.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(0, pipe.Usage(100)?.Used);
    }

    [Fact]
    public async Task LongTextFitsFiveHundredUtf8BytesWithNoMissingCharacters()
    {
        using var folder = new TestFolder();
        string[] text = [new string('a',500), new string('b',499) + "🌟" + new string('c',503),
                         string.Join(' ', Enumerable.Range(0,160).Select(i => $"táctica{i}"))];
        int sent = 0;
        using var stub = new ProviderStub(req =>
        {
            var part = HttpUtility.ParseQueryString(req.RequestUri!.Query)["q"]!;
            sent += part.EnumerateRunes().Count();
            Assert.InRange(Encoding.UTF8.GetByteCount(part),1,500);
            Assert.DoesNotContain("�",part);
            return ProviderStub.Translation(part);
        });
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http);
        Assert.Equal(string.Join('\n', text), (await Send(pipe, text)).Text);
        Assert.True(stub.Calls > text.Length);
        Assert.Equal(sent, pipe.MyMemoryUsage("")?.Used);
    }

    [Theory]
    [InlineData(429, "Too many requests")]
    [InlineData(200, """{"responseStatus":"429","responseData":{"translatedText":"warning"}}""")]
    [InlineData(200, """{"responseStatus":200,"quotaFinished":true}""")]
    [InlineData(200, """{"responseStatus":200,"responseDetails":"QUOTA EXCEEDED"}""")]
    [InlineData(200, """{"responseStatus":200,"responseData":{"translatedText":"MYMEMORY WARNING: YOU USED ALL AVAILABLE FREE TRANSLATIONS FOR TODAY"}}""")]
    public async Task MyMemoryQuotaStopsImmediatelyAndUsesOnlyLocal(int code, string body)
    {
        using var folder = new TestFolder();
        using var stub = new ProviderStub(req =>
        {
            Assert.Equal("api.mymemory.translated.net", req.RequestUri!.Host);
            return new((HttpStatusCode)code) { Content = new StringContent(body) };
        });
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http);
        var result = await Send(pipe, ["NEW GAME","EXIT"]);
        Assert.Equal(Engine.Local, result.Provider);
        Assert.Equal(Engine.MyMemory, result.LimitedProvider);
        Assert.Equal("Nueva partida\nSalir",result.Text);
        Assert.Equal(Engine.Local, (await Send(pipe, ["Continue"])).Provider);
        Assert.Equal(1,stub.Calls);
        Assert.Equal(0, pipe.MyMemoryUsage("")?.Used);
    }

    [Fact]
    public async Task MidSelectionExhaustionProducesOneLocalTranslation()
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        using var stub = new ProviderStub(req => req.RequestUri!.Query.Contains("Continue")
            ? ProviderStub.Translation("A different result")
            : ProviderStub.Translation("MYMEMORY WARNING: NEXT AVAILABLE IN 02 HOURS 00 MINUTES 01 SECONDS"));
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        var result = await Send(pipe, ["Continue","NEW GAME","EXIT"]);
        Assert.Equal(Engine.Local, result.Provider);
        Assert.Equal("Continuar\nNueva partida\nSalir", result.Text);
        Assert.Equal(2, stub.Calls);
        Assert.Equal("Continue".Length, pipe.MyMemoryUsage("")?.Used);
        clock.Now = clock.Now.AddHours(1);
        Assert.True(pipe.QuotaPaused(Engine.MyMemory, "", ""));
        clock.Now = clock.Now.AddHours(2);
        Assert.False(pipe.QuotaPaused(Engine.MyMemory, "", ""));
    }

    [Fact]
    public async Task QuotaFallbackLoadsOnDemandAndReleasesAfterProviderRecovery()
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        bool exhausted = false;
        using var stub = new ProviderStub(_ => exhausted
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(2)) } }
            : ProviderStub.Translation("Traducción remota"));
        using var http = new HttpClient(stub);
        int loads = 0;
        await using var pipe = new Pipeline(folder.Path, http, clock, localFactory: () =>
        {
            Interlocked.Increment(ref loads);
            return new LocalTranslator();
        });
        Assert.Equal(Engine.MyMemory, (await Send(pipe, ["Hello"])).Provider);
        Assert.Equal(0, loads);
        exhausted = true;
        // Use phrases that require inference. Built-in labels skip model loading.
        Assert.Equal(Engine.Local, (await Send(pipe, ["Continue reading."])).Provider);
        Assert.Equal(Engine.Local, (await Send(pipe, ["Leave the room."])).Provider);
        Assert.Equal(1, loads);
        Assert.Equal(2, stub.Calls);

        clock.Now = clock.Now.AddMinutes(3);
        exhausted = false;
        Assert.Equal(Engine.MyMemory, (await Send(pipe, ["Welcome back"])).Provider);
        exhausted = true;
        Assert.True((await Send(pipe, ["Continue reading."])).Cached);
        Assert.Equal(1, loads);
        Assert.Equal(Engine.Local, (await Send(pipe, ["Save the file."])).Provider);
        Assert.Equal(2, loads);
        Assert.Equal(4, stub.Calls);
    }

    [Fact]
    public async Task PauseUsesTheSameNormalizedAccountAsTheTranslation()
    {
        using var folder = new TestFolder();
        using var http = new HttpClient(new ProviderStub(_ => new(HttpStatusCode.TooManyRequests)));
        await using var pipe = new Pipeline(folder.Path, http);
        var result = await Send(pipe, ["Hello"], $" {Email} ");
        Assert.Equal(Engine.Local, result.Provider);
        Assert.True(pipe.QuotaPaused(Engine.MyMemory, "", $" {Email} "));
        Assert.True(pipe.QuotaPaused(Engine.MyMemory, "", Email));
        Assert.False(pipe.QuotaPaused(Engine.MyMemory, "", "other@example.org"));
    }

    [Fact]
    public async Task RetryAfterExpiresAndNeverCachesQuotaMessage()
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        using var stub = new ProviderStub(_ =>
        {
            if (clock.Now.Minute != 30) return ProviderStub.Translation("Iniciar juego");
            var refusal = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            refusal.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(3));
            return refusal;
        });
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        Assert.Equal(Engine.Local, (await Send(pipe, ["NEW GAME"])).Provider);
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal(Engine.Local, (await Send(pipe, ["NEW GAME"])).Provider);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal("Iniciar juego", (await Send(pipe, ["NEW GAME"])).Text);
        Assert.Equal(2,stub.Calls);
    }

    [Theory]
    [InlineData(429, "RESOURCE_EXHAUSTED")]
    [InlineData(403, "Daily Limit Exceeded")]
    [InlineData(403, "userRateLimitExceeded")]
    public async Task GoogleQuotaRefundsAndUsesDeviceWithoutContactingMyMemory(int code, string error)
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        using var stub = new ProviderStub(req =>
        {
            Assert.Equal("translation.googleapis.com", req.RequestUri!.Host);
            Assert.DoesNotContain(Email, req.ToString());
            return new((HttpStatusCode)code) { Content = JsonContent.Create(new { error = new { message = error } }) };
        });
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        var result = await pipe.TranslateAsync(["NEW GAME"], Engine.GoogleCloud, "sample", 100, Cancel, Email);
        Assert.Equal("Nueva partida", result.Text);
        Assert.Equal(Engine.Local, result.Provider);
        Assert.Equal(Engine.GoogleCloud, result.LimitedProvider);
        Assert.Equal(0, pipe.Usage(100)?.Used);
        Assert.False(pipe.QuotaPaused(Engine.MyMemory, "", Email));
        Assert.True(pipe.QuotaPaused(Engine.GoogleCloud, "sample", Email));
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal(error == "Daily Limit Exceeded",pipe.QuotaPaused(Engine.GoogleCloud, "sample", Email));
        clock.Now = clock.Now.AddMinutes(30);
        Assert.False(pipe.QuotaPaused(Engine.GoogleCloud, "sample", Email));
        Assert.Equal(1, stub.Calls);
    }

    [Fact]
    public async Task CountSurvivesRestartAndEmailChangesThenResetsAtLocalMidnight()
    {
        using var folder = new TestFolder();
        var clock = new Clock { Now = new(2027, 2, 1, 4, 59, 59, TimeSpan.Zero) };
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Continuar"));
        using var http = new HttpClient(stub);
        await using (var pipe = new Pipeline(folder.Path, http, clock))
        {
            var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Send(pipe, ["A 🌟", "A 🌟"])));
            Assert.Single(results, x => !x.Cached);
            Assert.Equal(new UsageSnapshot(3, 5000), pipe.MyMemoryUsage(""));
        }
        await using var restarted = new Pipeline(folder.Path, http, clock);
        Assert.Equal(new UsageSnapshot(3, 50000), restarted.MyMemoryUsage(Email));
        Assert.Equal(11, (await Send(restarted, ["Continue"], Email)).Usage?.Used);
        Assert.Equal(new UsageSnapshot(11, 5000), restarted.MyMemoryUsage(""));
        clock.Now = clock.Now.AddSeconds(1);
        Assert.Equal(new UsageSnapshot(0, 50000), restarted.MyMemoryUsage(Email));
        Assert.True((await Send(restarted, ["Continue"])).Cached);
        Assert.Equal(0, restarted.MyMemoryUsage("")?.Used);
        Assert.Equal(4, (await Send(restarted, ["EXIT"])).Usage?.Used);
        Assert.Equal(3, stub.Calls);
    }

    [Theory]
    [InlineData("", 5000)]
    [InlineData(Email, 50000)]
    public async Task WarnsOnceThenChecksWholeSelectionBeforeSending(string email, int limit)
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        string path = Path.Combine(folder.Path, "mymemory-usage.json");
        void Seed(int used) => File.WriteAllText(path, $$"""{"Day":"2027-01-01","Used":{{used}}}""");
        Seed(limit * 4 / 5 - 8);
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Continuar"));
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        var warning = await Send(pipe, ["Continue"], email);
        Assert.Equal(80, warning.Usage?.Percent);
        Assert.True(warning.CrossedWarning);
        Assert.False((await Send(pipe, ["Continue"], email)).CrossedWarning);
        Seed(limit - 4);
        var tooLong = await Send(pipe, ["EXIT", "NEW GAME"], email);
        Assert.Equal(Engine.Local, tooLong.Provider);
        Assert.Equal(4, tooLong.Usage?.Remaining);
        Assert.Equal(1, stub.Calls);
        var last = await Send(pipe, ["Continue", "EXIT", "EXIT"], email);
        Assert.Equal(Engine.MyMemory, last.Provider);
        Assert.True(last.Usage?.Exhausted);
        Assert.Equal(limit, last.Usage?.Used);
        Assert.True((await Send(pipe, ["EXIT"], email)).Cached);
        Assert.Equal(Engine.Local, (await Send(pipe, ["NEW GAME"], email)).Provider);
        Assert.Equal(2, stub.Calls);
        Assert.Equal(0, pipe.Usage(1)?.Used);
    }

    [Fact]
    public async Task NewDayDoesNotOverrideServerRetryTimeOrChangeGoogleUsage()
    {
        using var folder = new TestFolder();
        var clock = new Clock { Now = new(2027, 1, 2, 4, 59, 0, TimeSpan.Zero) };
        File.WriteAllText(Path.Combine(folder.Path, "cloud-usage.json"), """{"Month":"2027-01","Used":147}""");
        File.WriteAllText(Path.Combine(folder.Path, "mymemory-usage.json"), """{"Day":"2027-01-01","Used":4900}""");
        using var stub = new ProviderStub(_ =>
        {
            if (clock.Now.Hour == 5) return ProviderStub.Translation("Continuar");
            var refusal = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            refusal.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(2));
            return refusal;
        });
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        Assert.Equal(Engine.Local, (await Send(pipe, ["Continue"])).Provider);
        Assert.Equal(4900, pipe.MyMemoryUsage("")?.Used);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(0, pipe.MyMemoryUsage("")?.Used);
        Assert.Equal(Engine.Local, (await Send(pipe, ["Continue"])).Provider);
        Assert.Equal(1, stub.Calls);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(Engine.MyMemory, (await Send(pipe, ["Continue"])).Provider);
        Assert.Equal(8, pipe.MyMemoryUsage("")?.Used);
        Assert.Equal(147, pipe.Usage(450000)?.Used);
        Assert.Equal(2, stub.Calls);
    }

    [Fact]
    public async Task RemovingEmailAboveAnonymousLimitProtectsTheBalance()
    {
        using var folder = new TestFolder();
        var clock = new Clock();
        File.WriteAllText(Path.Combine(folder.Path, "mymemory-usage.json"), """{"Day":"2027-01-01","Used":5001}""");
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Continuar"));
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http, clock);
        Assert.Equal(Engine.Local, (await Send(pipe, ["Continue"], "  ")).Provider);
        Assert.Equal(0, stub.Calls);
        var added = await Send(pipe, ["Continue"], "  " + Email + "  ");
        Assert.Equal(new UsageSnapshot(5009, 50000), added.Usage);
        Assert.Equal(Engine.Local, (await Send(pipe, ["NEW GAME"])).Provider);
        Assert.Equal(100, pipe.MyMemoryUsage("")?.Percent);
        Assert.Equal(1, stub.Calls);
    }

    [Fact]
    public async Task UnusableDailyMeterFallsBackWithoutSending()
    {
        using var folder = new TestFolder();
        using var stub = new ProviderStub(_ => throw new InvalidOperationException());
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http, new Clock());
        string path = Path.Combine(folder.Path,"mymemory-usage.json");
        Directory.CreateDirectory(path + ".tmp");
        Assert.Equal(Engine.Local, (await Send(pipe, ["Continue"])).Provider);
        File.WriteAllText(path, """{"Day":"2027-01-01"}""");
        Assert.Null(pipe.MyMemoryUsage(Email));
        Assert.Equal(Engine.Local, (await Send(pipe, ["NEW GAME"], Email)).Provider);
        Assert.Equal(0, stub.Calls);
    }

    [Fact]
    public async Task InvalidEmailNeverEntersTheRequest()
    {
        using var folder = new TestFolder();
        using var stub = new ProviderStub(_ => throw new InvalidOperationException());
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Send(pipe, ["Exit"],"wrong@email"));
        Assert.Equal(0, stub.Calls);
    }
}
