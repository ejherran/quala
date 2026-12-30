// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text;
using Quala.Core;
using Xunit;

namespace Quala.Tests;

[Collection<BlockingWorkerTests>]
public sealed class UsageTests : IDisposable
{
    sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2027,1,1,7,59,0,TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    readonly TestFolder folder = new();
    readonly SimulatedGoogle google = new();
    readonly Clock clock = new();
    readonly HttpClient client;
    public UsageTests() => client = new HttpClient(google);
    public void Dispose() { client.Dispose(); folder.Dispose(); }
    Pipeline Create() => new(folder.Path, client, clock);
    static Task<TranslationResult> Send(Pipeline pipe, int limit, params string[] lines) =>
        pipe.TranslateAsync(lines, Engine.GoogleCloud, "test-key", limit, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SlowFileDoesNotBlockAnotherProviderOrAnotherFolder(bool otherFolder)
    {
        var token = TestContext.Current.CancellationToken;
        using var other = new TestFolder();
        using var paused = new PausedClock();
        await using var first = new Pipeline(folder.Path, clock: paused);
        await using var second = new Pipeline(otherFolder ? other.Path : folder.Path);
        var busy = Task.Run(() => first.Usage(45), token);
        try
        {
            await paused.Entered.WaitAsync(TimeSpan.FromSeconds(5), token);
            var free = Task.Run(() => otherFolder ? second.Usage(45) : second.MyMemoryUsage(""), token);
            Assert.Equal(0, (await free.WaitAsync(TimeSpan.FromSeconds(2), token))?.Used);
        }
        finally { paused.Resume(); await busy; }
    }

    [Fact]
    public async Task CancellingDuringReservationDoesNotChargeUnsentText()
    {
        var token = TestContext.Current.CancellationToken;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var paused = new PausedClock(pauseAt: 2); // check balance, then reserve
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Continuar"));
        using var http = new HttpClient(stub);
        await using var pipe = new Pipeline(folder.Path, http, paused);
        var work = pipe.TranslateAsync(["Continue"], Engine.MyMemory, "", 5000, cancel.Token);
        try
        {
            await paused.Entered.WaitAsync(TimeSpan.FromSeconds(5), token);
            await cancel.CancelAsync();
        }
        finally { paused.Resume(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        Assert.Equal(0, stub.Calls);
        Assert.Equal(0, pipe.MyMemoryUsage("")?.Used);
        Assert.Equal(Engine.MyMemory, (await pipe.TranslateAsync(["Continue"], Engine.MyMemory, "", 5000, token)).Provider);
        Assert.Equal(8, pipe.MyMemoryUsage("")?.Used);
    }

    [Fact]
    public async Task SimultaneousReservationsInIndependentPipelinesShareOneFileLimit()
    {
        var token = TestContext.Current.CancellationToken;
        using var stub = new ProviderStub(_ => ProviderStub.Translation("Guardar"));
        using var http = new HttpClient(stub);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<TranslationResult> Reserve(int i)
        {
            await using var pipe = new Pipeline(i % 2 == 0 ? folder.Path : Path.Combine(folder.Path, "."),
                http, clock);
            await start.Task;
            return await pipe.TranslateAsync(["SAVE"], Engine.MyMemory, "", 5000, token);
        }
        string day = clock.GetLocalNow().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(folder.Path, "mymemory-usage.json"), $$"""{"Day":"{{day}}","Used":4996}""");
        var requests = Enumerable.Range(0, 8).Select(Reserve).ToArray();
        start.SetResult();
        var results = await Task.WhenAll(requests);
        Assert.Single(results, result => result.Provider == Engine.MyMemory);
        Assert.Equal(1, stub.Calls);
        await using var reopened = Create();
        Assert.Equal(5000, reopened.MyMemoryUsage("")?.Used);
    }

    [Fact]
    public async Task WarnOnceAtEightyAndNeverOvershoot()
    {
        Assert.Equal(450000, new Preferences().MonthlyLimit);
        Assert.False(new UsageSnapshot(359999,450000).Warning);
        Assert.True(new UsageSnapshot(360000,450000).Warning);
        await using var pipe = Create();
        var initial = await Send(pipe,10,"Welcome");
        Assert.False(initial.CrossedWarning);
        var warning = await Send(pipe,10,"A");
        Assert.True(warning.CrossedWarning);
        Assert.Equal(80, warning.Usage?.Percent);
        Assert.False((await Send(pipe,10,"A")).CrossedWarning);
        var big = await Send(pipe,10,"B","NEW GAME");
        Assert.Equal(Engine.Local, big.Provider);
        Assert.Equal(2, big.Usage?.Remaining);
        Assert.Equal(2, google.Calls.Count);
        var full = await Send(pipe,10,"Go");
        Assert.True(full.Usage?.Exhausted);
        Assert.False(full.CrossedWarning);
        Assert.Equal(Engine.GoogleCloud, full.Provider);
        Assert.True((await Send(pipe,10,"Go")).Cached);
        var local = await Send(pipe,10,"NEW GAME");
        Assert.Equal(Engine.Local, local.Provider);
        Assert.Equal("Nueva partida", local.Text);
        Assert.Equal(3, google.Calls.Count);
        Assert.Equal(10, pipe.Usage(10)?.Used);
    }

    [Fact]
    public async Task CacheSurvivesRestartCountsOnlyDistinctMissesAndPreservesLayout()
    {
        await using (var pipe = Create())
        {
            var first = await Send(pipe,100,"A 🌟","B","A 🌟");
            Assert.Equal(4, first.Usage?.Used);
            Assert.Equal("ES A 🌟\nES B\nES A 🌟", first.Text);
            Assert.Equal(["A 🌟","B"], Assert.Single(google.Calls));
        }
        await using var restarted = Create();
        Assert.True((await Send(restarted,100,"B","A 🌟")).Cached);
        var partial = await Send(restarted,100,"B","Hi","B");
        Assert.Equal("ES B\nES Hi\nES B", partial.Text);
        Assert.Equal(["Hi"], google.Calls[1]);
        Assert.Equal(6, partial.Usage?.Used);
        var local = await restarted.TranslateAsync(["Hi"], Engine.Local,"",100,TestContext.Current.CancellationToken);
        Assert.False(local.Cached);
        Assert.True((await restarted.TranslateAsync(["Hi"], Engine.Local,"",100,TestContext.Current.CancellationToken)).Cached);
        Assert.Equal(6, restarted.Usage(100)?.Used);
        await restarted.ClearCacheAsync(TestContext.Current.CancellationToken);
        Assert.Equal(6, restarted.Usage(100)?.Used);
        Assert.False((await Send(restarted,100,"Hi")).Cached);
        Assert.Equal(8, restarted.Usage(100)?.Used);
    }

    [Fact]
    public async Task PacificMonthRollsOverAndRaisingLimitKeepsCounter()
    {
        await using var pipe = Create();
        Assert.True((await Send(pipe,8,"Continue")).Usage?.Exhausted);
        Assert.Equal(Engine.Local, (await Send(pipe,5,"NEW GAME")).Provider);
        Assert.Equal(Engine.GoogleCloud, (await Send(pipe,10,"Go")).Provider);
        Assert.Equal(10, pipe.Usage(10)?.Used);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(0, pipe.Usage(10)?.Used);
        Assert.True((await Send(pipe,10,"Go")).Cached);
        Assert.Equal(8, (await Send(pipe,10,"NEW GAME")).Usage?.Used);
    }

    [Fact]
    public async Task SamePhraseInParallelCostsOnceAndKeyChangesNeverResetUsage()
    {
        await using var pipe = Create();
        var results = await Task.WhenAll(Enumerable.Range(0,8).Select(_ => Send(pipe,100,"Continue")));
        Assert.Single(google.Calls);
        Assert.Single(results, r => !r.Cached);
        var result = await pipe.TranslateAsync(["Continue"],Engine.GoogleCloud,"another-key",100,
            TestContext.Current.CancellationToken);
        Assert.Equal(16, result.Usage?.Used);
        foreach (string name in Directory.GetFiles(folder.Path))
        {
            string content = Encoding.UTF8.GetString(File.ReadAllBytes(name));
            Assert.DoesNotContain("Continue", content);
            Assert.DoesNotContain("Continuar", content);
            Assert.DoesNotContain("another-key", content);
        }
    }

    [Fact]
    public async Task FailedBatchRefundsOnlyRejectedCharactersAndRetriesUseCache()
    {
        google.RejectCall = 2;
        await using var pipe = Create();
        string[] lines = Enumerable.Range(0,130).Select(i => $"x{i:D3}").ToArray();
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Send(pipe,1000,lines));
        Assert.Equal(512, pipe.Usage(1000)?.Used);
        Assert.Equal(520, (await Send(pipe,1000,lines)).Usage?.Used);
        Assert.Equal([128,2,2], google.Calls.Select(c => c.Length));
    }

    [Fact]
    public async Task NeverSendWhenCancelledOrCounterIsUnusable()
    {
        await using var pipe = Create();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pipe.TranslateAsync(
            ["Welcome"], Engine.GoogleCloud, "sample", 100, new CancellationToken(true)));
        Assert.Equal(0, pipe.Usage(100)?.Used);
        File.WriteAllText(Path.Combine(folder.Path, "cloud-usage.json"), "{");
        var result = await Send(pipe,100,"NEW GAME");
        Assert.Null(result.Usage);
        Assert.Equal(Engine.Local, result.Provider);
        Assert.Empty(google.Calls);
    }

    [Fact]
    public async Task CannotPersistUsageOrReadAnIncompleteMeterFallsBackWithoutSending()
    {
        await using var pipe = Create();
        var path = Path.Combine(folder.Path, "cloud-usage.json");
        Directory.CreateDirectory(path + ".tmp");
        var fallback = await Send(pipe, 100, "NEW GAME");
        Assert.Equal(Engine.Local, fallback.Provider);
        Assert.Null(fallback.Usage);
        File.WriteAllText(path, """{"Month":"2026-12"}""");
        Assert.Null(pipe.Usage(100));
        Assert.Equal(Engine.Local, (await Send(pipe, 100, "Continue")).Provider);
        Assert.Empty(google.Calls);
    }

    [Fact]
    public async Task CorruptCacheIsAMissAndPreservesConsumption()
    {
        await using (var pipe = Create()) await Send(pipe, 100, "Continue");
        string path = Path.Combine(folder.Path, "cloud-cache.bin");
        var bytes = File.ReadAllBytes(path);
        bytes[^1] ^= 1;
        File.WriteAllBytes(path, bytes);
        await using var restart = Create();
        var result = await Send(restart, 100, "Continue");
        Assert.False(result.Cached);
        Assert.Equal(16, result.Usage?.Used);
        Assert.Equal(2, google.Calls.Count);
    }

    [Fact]
    public async Task AmbiguousTimeoutKeepsReservation()
    {
        await using var pipe = Create();
        google.Timeout = true;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Send(pipe,8,"Welcome"));
        Assert.Equal(7, pipe.Usage(8)?.Used);
        Assert.Equal(Engine.Local, (await Send(pipe,8,"Continue")).Provider);
        Assert.Single(google.Calls);
    }
}
