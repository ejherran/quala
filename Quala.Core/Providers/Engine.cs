// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

// Saved preferences use numeric IDs. Retire 1 (the old browser) without enabling billing.
public enum Engine
{
    Local = 0, GoogleCloud = 2, MyMemory = 3, Gemini = 4, Groq = 5, OpenRouter = 6, OpenAI = 7,
    Ollama = 8, LmStudio = 9
}

public static class EngineInfo
{
    public static bool IsLocalServer(this Engine engine) => engine is Engine.Ollama or Engine.LmStudio;
    public static bool IsOnline(this Engine engine) => engine is Engine.MyMemory or Engine.GoogleCloud || engine.IsAi();

    public static string Name(this Engine engine) => engine switch
    {
        Engine.GoogleCloud => "Google Translate",
        Engine.MyMemory => "MyMemory",
        Engine.Gemini => "Gemini",
        Engine.Groq => "Groq",
        Engine.OpenRouter => "OpenRouter",
        Engine.OpenAI => "OpenAI",
        Engine.Ollama => "Ollama",
        Engine.LmStudio => "LM Studio",
        _ => "Modo local"
    };
}
