// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

// Editing is independent of the active session. Only Save may publish a draft.
public sealed class ProviderDraft
{
    public required Engine Selected { get; init; }
    public required IReadOnlySet<Engine> Consents { get; init; }
    public required IReadOnlyDictionary<Engine, (string Key, int Limit)> Ai { get; init; }
    public required string GoogleKey { get; init; }
    public required int MonthlyLimit { get; init; }
    public required string Email { get; init; }
    public ServerOptions? Server { get; init; }
    public string StudioToken { get; init; } = "";
}

public enum ProviderField { Provider, Key, Limit, Email, Model, Consent }
public sealed record ProviderError(Engine Mode, ProviderField Field, string Message);
