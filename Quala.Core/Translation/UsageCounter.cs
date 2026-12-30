// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Quala.Core;

public readonly record struct UsageSnapshot(int Used, int Limit)
{
    public const int DefaultMonthlyLimit = 450_000;
    public int Remaining => Math.Max(0, Limit - Used);
    public int Percent => (int)Math.Min(100, Used * 100L / Limit);
    public bool Warning => Percent >= 80;
    public bool Exhausted => Used >= Limit;
}

// Windows and cards in this process can share a file through different pipelines.
// The registry protects only the gates, never a period lookup or disk operation.
internal sealed class UsageCounter(string folder, TimeProvider clock, Engine engine)
{
    sealed class FileGate { public int Users; }
    static readonly Dictionary<string, FileGate> Active = new(StringComparer.OrdinalIgnoreCase);
    readonly string path = Path.GetFullPath(Path.Combine(folder, engine switch
    {
        Engine.GoogleCloud => "cloud-usage.json",
        Engine.MyMemory => "mymemory-usage.json",
        Engine.Gemini => "gemini-usage.json",
        Engine.Groq => "groq-usage.json",
        Engine.OpenRouter => "openrouter-usage.json",
        Engine.OpenAI => "openai-usage.json",
        _ => throw new ArgumentOutOfRangeException(nameof(engine))
    }));

    readonly string format = engine == Engine.GoogleCloud ? "yyyy-MM" : "yyyy-MM-dd";
    // Keep the existing Google file format. Neither file contains credentials.
    sealed record State([property: JsonRequired] int Used,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Month = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Day = null);

    T? WithFile<T>(Func<int, string, T> operation)
    {
        FileGate gate;
        lock (Active)
        {
            if (!Active.TryGetValue(path, out gate!)) Active.Add(path, gate = new());
            gate.Users++;
        }
        try
        {
            lock (gate)
            {
                int used = Read(out string period);
                return operation(used, period);
            }
        }
        catch (Exception ex) when (Unavailable(ex)) { return default; }
        finally
        {
            lock (Active)
                if (--gate.Users == 0) Active.Remove(path);
        }
    }

    string CurrentPeriod()
    {
        var now = engine switch
        {
            Engine.Gemini or Engine.GoogleCloud => TimeZoneInfo.ConvertTime(clock.GetUtcNow(),
                TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles")),
            Engine.OpenRouter => clock.GetUtcNow(),
            _ => clock.GetLocalNow()
        };
        return now.ToString(format, CultureInfo.InvariantCulture);
    }

    int Read(out string current)
    {
        current = CurrentPeriod();
        string json;
        try { json = File.ReadAllText(path); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return 0; }
        var state = JsonSerializer.Deserialize<State>(json);
        string? saved = engine == Engine.GoogleCloud ? state?.Month : state?.Day;
        if (state == null || state.Used < 0 || !DateTime.TryParseExact(saved, format,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _) || string.CompareOrdinal(saved, current) > 0)
            throw new InvalidDataException();
        return saved == current ? state.Used : 0;
    }

    void Write(string current, int used)
    {
        var state = engine == Engine.GoogleCloud ? new State(used, Month: current) : new State(used, Day: current);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, state);
            stream.Flush(flushToDisk: true);
        }
        File.Move(path + ".tmp", path, overwrite: true);
    }

    static bool Unavailable(Exception ex) => ex is IOException or UnauthorizedAccessException or JsonException
        or InvalidDataException or TimeZoneNotFoundException or InvalidTimeZoneException;

    public UsageSnapshot? Get(int limit) => WithFile<UsageSnapshot?>((used, _) => new(used, limit));

    // Persist before dispatch. A crash or ambiguous timeout must not free a
    // reservation for text that the provider might already have processed.
    public (UsageSnapshot? Usage, string? Period) Reserve(int count, int limit, CancellationToken token) =>
        WithFile<(UsageSnapshot?, string?)>((used, period) =>
        {
            token.ThrowIfCancellationRequested();
            if (count > limit - used) return (new(used, limit), null);
            Write(period, used + count);
            return (new(used + count, limit), period);
        });

    public bool Refund(string reservedPeriod, int count) => WithFile((used, period) =>
    {
        if (period != reservedPeriod || used < count) return false;
        Write(period, used - count);
        return true;
    });
}
