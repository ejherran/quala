// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

public sealed record AiOptions(string Secret, int DailyLimit)
{
    public override string ToString() => $"AiOptions (DailyLimit = {DailyLimit})";
}

public sealed record ServerOptions(int Port, string Model = "", string Secret = "", bool RequiresToken = false)
{
    public override string ToString() => $"ServerOptions (Port = {Port}, RequiresToken = {RequiresToken})";
}

public sealed record Preferences(int Key = 7, Engine Engine = Engine.Local, string Secret = "",
                                 int MonthlyLimit = UsageSnapshot.DefaultMonthlyLimit, string MyMemoryEmail = "",
                                 AiOptions? Gemini = null, AiOptions? Groq = null, AiOptions? OpenRouter = null,
                                 AiOptions? OpenAI = null, string? AcceptedTerms = null,
                                 ServerOptions? Ollama = null, ServerOptions? LmStudio = null,
                                 string[]? OtherAcceptedTerms = null, bool CheckUpdatesOnStartup = false)
{
    public override string ToString() => $"Preferences (Key = {Key}, Engine = {Engine})";

    public ServerOptions Server(Engine mode)
    {
        var saved = mode switch
        {
            Engine.Ollama => Ollama,
            Engine.LmStudio => LmStudio,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        return saved is { Port: >= 1 and <= 65535, Model: not null, Secret: not null }
            ? saved : new(mode == Engine.Ollama ? 11434 : 1234);
    }

    public AiOptions Ai(Engine mode)
    {
        var saved = mode switch
        {
            Engine.Gemini => Gemini, Engine.Groq => Groq, Engine.OpenRouter => OpenRouter, Engine.OpenAI => OpenAI,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        return saved is { Secret: not null, DailyLimit: > 0 } ? saved : new("", mode.Provider().DefaultLimit);
    }

    public Preferences WithAi(Engine mode, AiOptions options) => mode switch
    {
        Engine.Gemini => this with { Gemini = options },
        Engine.Groq => this with { Groq = options },
        Engine.OpenRouter => this with { OpenRouter = options },
        Engine.OpenAI => this with { OpenAI = options },
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Quala");
    public static Preferences Load(string? path = null) => new PreferenceFile(path).Saved;
    public void Save(string? path = null) => new PreferenceFile(path).Save(this);
}
