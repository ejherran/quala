// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

// One immutable selection, including only the credential used by this provider.
// The public diagnostic representation never contains a key, email or token.
public sealed class TranslationTarget
{
    public static TranslationTarget Local { get; } = new(Engine.Local, "");
    public Engine Mode { get; }
    public int Limit { get; }
    public string? Model => Server?.Model;
    internal string Credential { get; }
    internal ServerOptions? Server { get; }

    public TranslationTarget(Engine mode, string key, int limit = UsageSnapshot.DefaultMonthlyLimit,
                             string myMemoryEmail = "", ServerOptions? server = null)
    {
        Mode = mode;
        Credential = CredentialFor(mode, key, myMemoryEmail);
        Limit = mode == Engine.MyMemory ? MyMemory.DailyLimit(Credential) : limit;
        if (mode.IsLocalServer() && server != null) Server = server with { Secret = "" };
    }

    internal static string CredentialFor(Engine mode, string key, string email) => mode switch
    {
        Engine.MyMemory => email.Trim(),
        Engine.GoogleCloud or Engine.LmStudio => key,
        _ when mode.IsAi() => key,
        _ => ""
    };
}

public sealed record ProviderPause(string Reason, TimeSpan Remaining);

public sealed record TranslationResult(string Text, Engine Provider, bool Cached, UsageSnapshot? Usage,
                                       bool CrossedWarning = false, Engine? LimitedProvider = null, string? LimitReason = null);
