// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Quala.Core;

namespace Quala.Desktop;

public partial class MainWindow
{
    Engine editing;
    HashSet<Engine> consentDraft = [];
    readonly Dictionary<Engine, AiEditor> aiFields = [];
    readonly Dictionary<Engine, Button> removalButtons = [];

    void ConfigureProviders()
    {
        SecretHelp.Text = platform.StoresSecret ? "La clave se protege con tu cuenta del sistema."
                                               : "La clave solo se conserva durante esta sesión.";
        aiFields[Engine.Gemini] = GeminiFields;
        aiFields[Engine.Groq] = GroqFields;
        aiFields[Engine.OpenRouter] = RouterFields;
        aiFields[Engine.OpenAI] = OpenAIFields;
        removalButtons[Engine.GoogleCloud] = RemoveGoogleKey;
        removalButtons[Engine.MyMemory] = RemoveEmail;
        removalButtons[Engine.LmStudio] = StudioFields.RemoveToken;
        foreach (var (engine, fields) in aiFields)
        {
            bool restricted = engine == Engine.Gemini && !ProviderPolicy.ProfessionalGemini;
            removalButtons[engine] = restricted ? RemoveLegacyGeminiKey : fields.RemoveKey;
            fields.Configure(engine, SecretHelp.Text!, () => SettingsError.Text = "", pipeline);
        }
        foreach (var (mode, button) in removalButtons)
            button.Click += (_, _) => AskToRemoveCredential(mode);
        OllamaFields.Configure(Engine.Ollama, pipeline, SecretHelp.Text!, () => SettingsError.Text = "");
        StudioFields.Configure(Engine.LmStudio, pipeline, SecretHelp.Text!, () => SettingsError.Text = "");
        Consent.IsCheckedChanged += (_, _) =>
        {
            if (editing.IsOnline() && editing.Unavailable() == null)
            {
                if (Consent.IsChecked == true) consentDraft.Add(editing);
                else consentDraft.Remove(editing);
            }
            RouterFields.QuotaAuthorized = editing == Engine.OpenRouter && Consent.IsChecked == true;
            SettingsError.Text = "";
        };
        ApiKey.TextChanging += (_, _) => SettingsError.Text = "";
        MemoryEmail.TextChanging += (_, _) => UpdateMemoryHelp();
        LimitInput.TextChanging += (_, _) => UpdateLimitHelp();
    }

    bool TryReadLimit(out int limit)
    {
        string value = LimitInput.Text?.Trim() ?? "";
        // Accept 450000 and 450.000. Reject decimals and misplaced grouping marks.
        return int.TryParse(value, NumberStyles.AllowThousands, UsageDisplay.Numbers, out limit) && limit > 0
            && (!value.Contains('.') || value == limit.ToString("N0", UsageDisplay.Numbers));
    }

    void UpdateLimitHelp()
    {
        SettingsError.Text = "";
        LimitHelp.Text = TryReadLimit(out int limit)
            ? $"Aviso al 80 % ({((limit * 4L + 4) / 5).ToString("N0", UsageDisplay.Numbers)}). Al llegar al límite se activa el modo local."
            : "Escribe un número entero mayor que cero.";
    }

    void UpdateMemoryHelp()
    {
        SettingsError.Text = "";
        int limit = MyMemory.DailyLimit(MemoryEmail.Text ?? "");
        MemoryLimitHelp.Text = $"Límite diario de {limit.ToString("N0", UsageDisplay.Numbers)} caracteres. Aviso al 80 % " +
            $"({(limit * 4 / 5).ToString("N0", UsageDisplay.Numbers)}). El contador se reinicia a medianoche, hora local.";
    }

    void ShowProvider(Engine mode)
    {
        CloseRemoval();
        editing = mode;
        foreach (var (engine, button) in removalButtons)
            button.IsVisible = engine == mode && session.HasCredential(mode);
        string? reason = mode.Unavailable();
        LocalHelp.IsVisible = mode == Engine.Local;
        OllamaFields.IsVisible = mode == Engine.Ollama;
        StudioFields.IsVisible = mode == Engine.LmStudio;
        if (OllamaFields.IsVisible) OllamaFields.Discover(); else OllamaFields.Cancel();
        if (StudioFields.IsVisible) StudioFields.Discover(); else StudioFields.Cancel();
        MemoryFields.IsVisible = mode == Engine.MyMemory;
        ApiFields.IsVisible = mode == Engine.GoogleCloud;
        Unavailable.Text = reason;
        Unavailable.IsVisible = reason != null;
        foreach (var (engine, fields) in aiFields)
            fields.IsVisible = engine == mode && reason == null;
        SettingsError.Text = "";
        OnlineNotice.IsVisible = mode.IsOnline();
        ProviderScroll.ScrollToHome();
        Consent.IsVisible = mode.IsOnline() && reason == null;
        Consent.IsChecked = Consent.IsVisible && consentDraft.Contains(mode);
        // Switching between two checked providers doesn't fire IsCheckedChanged.
        RouterFields.QuotaAuthorized = mode == Engine.OpenRouter && Consent.IsChecked == true;
        if (!OnlineNotice.IsVisible) return;
        ServiceTerms.NavigateUri = mode.Terms();
        ModelTerms.NavigateUri = mode switch
        {
            Engine.OpenRouter => new Uri("https://huggingface.co/google/gemma-4-26B-A4B-it"),
            Engine.Groq => new Uri("https://huggingface.co/openai/gpt-oss-20b"),
            _ => null
        };
        ModelTerms.IsVisible = ModelTerms.NavigateUri != null;
        Regions.IsVisible = mode == Engine.Gemini;
        ConsentText.Text = mode.Confirmation();
    }

    void LoadProviders()
    {
        consentDraft = preferences.AcceptedProviders();
        foreach (var (engine, fields) in aiFields)
            fields.Edit(session.EditorKey(engine), preferences.Ai(engine).DailyLimit);
        OllamaFields.Edit(preferences.Server(Engine.Ollama), "");
        StudioFields.Edit(preferences.Server(Engine.LmStudio), session.EditorKey(Engine.LmStudio));
        if (Equals(ProviderPicker.SelectedItem, preferences.Engine)) ShowProvider(preferences.Engine);
        else ProviderPicker.SelectedItem = preferences.Engine;
        MemoryEmail.Text = preferences.MyMemoryEmail;
        ApiKey.Text = session.EditorKey(Engine.GoogleCloud);
        LimitInput.Text = preferences.MonthlyLimit.ToString("N0", UsageDisplay.Numbers);
        UpdateLimitHelp();
        UpdateMemoryHelp();
        SettingsError.Text = "";
    }

    bool RemovingActiveKey(Engine mode) =>
        preferences.Engine == mode && (mode == Engine.GoogleCloud || mode.IsAi());

    void AskToRemoveCredential(Engine mode)
    {
        if (editing != mode || !session.HasCredential(mode)) return;
        string item = mode switch
        {
            Engine.MyMemory => "el correo", Engine.LmStudio => "el token", _ => "la clave"
        };
        RemovalQuestion.Text = $"¿Borrar {item} de {mode.Name()}?";
        RemovalDetails.Text = "El cambio se aplica de inmediato y solo en Quala. " + (mode switch
        {
            Engine.MyMemory => "MyMemory usará el límite sin correo y conservará el consumo de hoy.",
            Engine.LmStudio => "Se conservarán el puerto y el modelo de LM Studio.",
            _ when RemovingActiveKey(mode) => "Quala pasará al modo local.",
            _ => "Se conservarán el traductor activo y los contadores."
        });
        ProviderActions.IsVisible = SettingsDetails.IsVisible = false;
        ProviderScroll.ScrollToHome();
        RemovalError.IsVisible = false;
        RemovalConfirmation.IsVisible = true;
        CancelRemoval.Focus();
    }

    void CloseRemoval()
    {
        RemovalConfirmation.IsVisible = false;
        ProviderActions.IsVisible = SettingsDetails.IsVisible = true;
    }

    void CancelCredentialRemoval(object? sender, RoutedEventArgs e) => CloseRemoval();

    void ConfirmCredentialRemoval(object? sender, RoutedEventArgs e)
    {
        Engine mode = editing;
        if (!RemovalConfirmation.IsVisible || !session.HasCredential(mode)) return;
        var previous = session.Selected;
        try { session.RemoveCredential(mode); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RemovalError.IsVisible = true;
            platform.Diagnostics.Record(Stage.Storage);
            return;
        }
        AfterProviderChange(previous);
        switch (mode)
        {
            case Engine.GoogleCloud: ApiKey.Text = ""; break;
            case Engine.MyMemory: MemoryEmail.Text = ""; break;
            case Engine.LmStudio: StudioFields.Token.Text = ""; break;
            default:
                aiFields[mode].ClearKey();
                break;
        }
        if (mode.IsAi() || mode == Engine.GoogleCloud)
        {
            consentDraft.Remove(mode);
            Consent.IsChecked = false;
        }
        removalButtons[mode].IsVisible = false;
        SettingsError.Text = "";
        CloseRemoval();
        Refresh();
    }

    void CancelSettings(object? sender, RoutedEventArgs e) => ShowDashboard();

    void SaveSettings(object? sender, RoutedEventArgs e)
    {
        var draft = new ProviderDraft
        {
            Selected = editing,
            Consents = consentDraft,
            Ai = aiFields.ToDictionary(p => p.Key, p =>
                (p.Value.Key, p.Value.TryLimit(out int daily) ? daily : 0)),
            GoogleKey = ApiKey.Text ?? "",
            MonthlyLimit = TryReadLimit(out int limit) ? limit : 0,
            Email = MemoryEmail.Text ?? "",
            Server = editing switch
            {
                Engine.Ollama => OllamaFields.Selection,
                Engine.LmStudio => StudioFields.Selection,
                _ => null
            },
            StudioToken = editing == Engine.LmStudio ? StudioFields.Key : ""
        };
        var previous = session.Selected;
        ProviderError? error;
        try { error = session.Save(draft); }
        catch
        {
            SettingsError.Text = "No se pudieron guardar los ajustes del usuario.";
            platform.Diagnostics.Record(Stage.Storage);
            return;
        }
        if (error != null)
        {
            ProviderPicker.SelectedItem = error.Mode;
            SettingsError.Text = error.Message;
            if (error.Field == ProviderField.Email) MemoryEmail.Focus();
            if (error.Field == ProviderField.Limit && error.Mode == Engine.GoogleCloud) LimitInput.Focus();
            if (error.Field == ProviderField.Consent) Consent.Focus();
            return;
        }
        AfterProviderChange(previous);
        Refresh();
        ShowDashboard();
    }
}
