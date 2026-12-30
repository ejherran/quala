// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

public static class ProviderConsent
{
    // Increment the revision when changing the disclosures. An old preference
    // must never silently authorize a different external service or model.
    public static string? Revision(this Engine mode) => mode switch
    {
        Engine.Local or Engine.Ollama or Engine.LmStudio => null,
        _ when mode.IsAi() => $"1/{mode}/{mode.Provider().Model}",
        _ => $"1/{mode}"
    };

    // Keep the selected service in the original field for compatibility. Every
    // revision includes the provider and, for AI services, the specific model.
    public static bool HasAccepted(this Preferences settings, Engine mode) =>
        mode.Revision() is { } revision && (settings.Engine == mode
            ? settings.AcceptedTerms == revision
            : settings.OtherAcceptedTerms?.Contains(revision) == true);

    public static HashSet<Engine> AcceptedProviders(this Preferences settings) =>
        Enum.GetValues<Engine>().Where(mode => settings.HasAccepted(mode)).ToHashSet();

    public static Preferences WithConsents(this Preferences settings, Engine selected, IReadOnlySet<Engine> accepted)
    {
        var others = accepted.Where(mode => mode != selected).Order()
            .Select(mode => mode.Revision()).OfType<string>().ToArray();
        return settings with
        {
            Engine = selected,
            AcceptedTerms = accepted.Contains(selected) ? selected.Revision() : null,
            OtherAcceptedTerms = others.Length == 0 ? null : others
        };
    }
}
