// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

public interface ICredentialStore
{
    string Protect(string value);
    string Unprotect(string secret);
}

// Single writer for settings. A temporary fallback changes only the effective
// provider. A failed save leaves both session keys and the active target intact.
public sealed class ProviderSession
{
    readonly PreferenceFile store;
    readonly ICredentialStore vault;
    readonly Func<Engine, string?> unavailable;
    readonly Dictionary<Engine, string> keys = new();

    public Preferences Current { get; private set; }
    public PreferenceState State => store.State;
    public string? ActivationHint { get; private set; }
    // A temporary fallback must load the lightweight model only on demand.
    public Engine? Selected => ActivationHint == null ? Current.Engine : null;
    public TranslationTarget Target { get; private set; } = TranslationTarget.Local;

    public ProviderSession(PreferenceFile store, ICredentialStore vault, Func<Engine, string?> unavailable)
    {
        this.store = store;
        this.vault = vault;
        this.unavailable = unavailable;
        Current = store.Saved;
        keys[Engine.GoogleCloud] = vault.Unprotect(Current.Secret);
        keys[Engine.LmStudio] = vault.Unprotect(Current.Server(Engine.LmStudio).Secret);
        foreach (var mode in AiTranslation.Engines)
            if (unavailable(mode) == null) keys[mode] = vault.Unprotect(Current.Ai(mode).Secret);
        Activate();
    }

    public string EditorKey(Engine mode) => keys.GetValueOrDefault(mode, "");

    public bool HasCredential(Engine mode) => EditorKey(mode).Length > 0 || mode switch
    {
        Engine.GoogleCloud => Current.Secret.Length > 0,
        Engine.MyMemory => Current.MyMemoryEmail.Length > 0,
        Engine.LmStudio => Current.Server(mode).Secret.Length > 0,
        _ when mode.IsAi() => Current.Ai(mode).Secret.Length > 0,
        _ => false
    };

    string? Problem(Engine mode)
    {
        if (unavailable(mode) is { } reason) return reason;
        if (mode.IsOnline() && !Current.HasAccepted(mode))
            return $"Revisa las condiciones de {mode.Name()} en Ajustes para volver a activarlo.";
        if (mode.IsLocalServer() && string.IsNullOrWhiteSpace(Current.Server(mode).Model))
            return $"Elige un modelo de {mode.Name()} en Ajustes.";
        if (mode == Engine.LmStudio && (HasCredential(mode) || Current.Server(mode).RequiresToken)
            && !AiTranslation.ValidKey(EditorKey(mode)))
            return "Revisa el token de LM Studio en Ajustes.";
        if (mode == Engine.MyMemory && !MyMemory.ValidEmail(Current.MyMemoryEmail))
            return "Revisa el correo de MyMemory en Ajustes.";
        if ((mode == Engine.GoogleCloud && string.IsNullOrWhiteSpace(EditorKey(mode))) ||
            (mode.IsAi() && !AiTranslation.ValidKey(EditorKey(mode))))
            return $"Introduce la clave de {mode.Name()} en Ajustes para volver a activarlo.";
        return null;
    }

    void Activate()
    {
        Current = store.Saved;
        ActivationHint = Problem(Current.Engine);
        if (ActivationHint != null)
            Current = Current.WithConsents(Engine.Local, Current.AcceptedProviders());
        var mode = Current.Engine;
        Target = mode == Engine.Local ? TranslationTarget.Local : new TranslationTarget(mode, EditorKey(mode),
            mode.IsAi() ? Current.Ai(mode).DailyLimit : Current.MonthlyLimit, Current.MyMemoryEmail,
            mode.IsLocalServer() ? Current.Server(mode) : null);
    }

    public bool CanActivate(Engine mode) => Enum.IsDefined(mode) && Problem(mode) == null;

    public bool Switch(Engine mode)
    {
        if (!CanActivate(mode)) return false;
        store.Save(Current.WithConsents(mode, Current.AcceptedProviders()));
        Activate();
        return true;
    }

    public void SaveGeneral(int key, bool checkUpdatesOnStartup)
    {
        if (key is < 2 or > 11) throw new ArgumentOutOfRangeException(nameof(key));
        store.Save(store.Saved with { Key = key, CheckUpdatesOnStartup = checkUpdatesOnStartup });
        Current = Current with { Key = key, CheckUpdatesOnStartup = checkUpdatesOnStartup };
    }

    public void RemoveCredential(Engine mode)
    {
        if (!HasCredential(mode)) return;
        var saved = store.Saved;
        var updated = mode switch
        {
            Engine.GoogleCloud => saved with { Secret = "" },
            Engine.MyMemory => saved with { MyMemoryEmail = "" },
            Engine.LmStudio => saved with { LmStudio = saved.Server(mode) with { Secret = "", RequiresToken = false } },
            _ => saved.WithAi(mode, saved.Ai(mode) with { Secret = "" })
        };
        if (mode.IsAi() || mode == Engine.GoogleCloud)
        {
            var accepted = saved.AcceptedProviders();
            accepted.Remove(mode);
            updated = updated.WithConsents(mode == saved.Engine ? Engine.Local : saved.Engine, accepted);
        }
        else if (saved.Engine == mode && Selected == null)
        {
            // A missing token or invalid email made this provider inactive.
            // Removing it must not opt the user back in to that provider.
            updated = updated.WithConsents(Engine.Local, saved.AcceptedProviders());
        }
        store.Save(updated);
        keys.Remove(mode);
        Activate();
    }

    public ProviderError? Save(ProviderDraft draft)
    {
        var mode = draft.Selected;
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(draft));
        if (unavailable(mode) is { } reason) return new(mode, ProviderField.Provider, reason);

        var changes = new Dictionary<Engine, (string Key, int Limit)>();
        foreach (var engine in AiTranslation.Engines)
        {
            if (unavailable(engine) != null) continue;
            var (key, daily) = draft.Ai[engine];
            key = key.Trim();
            if (mode != engine && key.Length == 0) key = EditorKey(engine);
            if ((mode == engine || key.Length > 0) && !AiTranslation.ValidKey(key))
                return new(engine, ProviderField.Key, $"Introduce una clave de API válida de {engine.Name()}.");
            if (daily <= 0)
                return new(engine, ProviderField.Limit, $"Escribe un número entero de solicitudes mayor que cero para {engine.Name()}.");
            if (key != EditorKey(engine) || daily != Current.Ai(engine).DailyLimit)
                changes.Add(engine, (key, daily));
        }
        string email = draft.Email.Trim();
        if (mode != Engine.MyMemory && email.Length == 0) email = Current.MyMemoryEmail;
        if (!MyMemory.ValidEmail(email) && (mode == Engine.MyMemory || email != Current.MyMemoryEmail))
            return new(Engine.MyMemory, ProviderField.Email, "Escribe un correo válido o deja el campo vacío.");
        string google = draft.GoogleKey.Trim();
        if (mode != Engine.GoogleCloud && google.Length == 0) google = EditorKey(Engine.GoogleCloud);
        if (mode == Engine.GoogleCloud && google.Length == 0)
            return new(mode, ProviderField.Key, "Escribe tu clave de Google Cloud o elige Modo local.");
        if (draft.MonthlyLimit <= 0)
            return new(Engine.GoogleCloud, ProviderField.Limit, "El límite mensual de Google debe ser un número entero mayor que cero.");
        if (mode.IsLocalServer() && (draft.Server is not { Port: >= 1 and <= 65535 } || string.IsNullOrWhiteSpace(draft.Server.Model)))
            return new(mode, ProviderField.Model, $"Actualiza la lista y elige un modelo de {mode.Name()}.");
        if (mode.IsOnline() && !draft.Consents.Contains(mode))
            return new(mode, ProviderField.Consent, $"Confirma las condiciones de {mode.Name()} antes de activarlo.");

        string Protect(Engine engine, string key, string saved) => key == EditorKey(engine) ? saved : vault.Protect(key);
        var updated = Current.WithConsents(mode, draft.Consents) with
        {
            Secret = Protect(Engine.GoogleCloud, google, Current.Secret),
            MonthlyLimit = draft.MonthlyLimit, MyMemoryEmail = email
        };
        if (mode == Engine.Ollama)
            updated = updated with { Ollama = draft.Server! with { Secret = "", RequiresToken = false } };
        if (mode == Engine.LmStudio)
            updated = updated with { LmStudio = draft.Server! with
                { Secret = vault.Protect(draft.StudioToken), RequiresToken = draft.StudioToken.Length > 0 } };
        foreach (var (engine, change) in changes)
            updated = updated.WithAi(engine, new(Protect(engine, change.Key, Current.Ai(engine).Secret), change.Limit));

        store.Save(updated);
        foreach (var (engine, change) in changes) keys[engine] = change.Key;
        keys[Engine.GoogleCloud] = google;
        if (mode == Engine.LmStudio) keys[mode] = draft.StudioToken;
        Activate();
        return null;
    }
}
