// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Quala.Core;

namespace Quala.Desktop;

public partial class AiEditor : UserControl
{
    IProviderQueries? pipeline;
    CancellationTokenSource? check;
    internal bool QuotaAuthorized { get; set; }
    public AiEditor() => InitializeComponent();

    internal void Configure(Engine engine, string storageHint, Action changed, IProviderQueries pipeline)
    {
        this.pipeline = pipeline;
        var provider = engine.Provider();
        ModelName.Text = provider.Label;
        KeyLink.NavigateUri = new Uri(provider.KeysUrl);
        Secret.PlaceholderText = $"Clave de API de {engine.Name()}";
        AutomationProperties.SetName(Secret, Secret.PlaceholderText);
        BillingLink.IsVisible = engine == Engine.OpenAI;
        RouterCheck.IsVisible = engine == Engine.OpenRouter;
        Secret.TextChanging += (_, _) =>
        {
            ResetCheck();
            changed();
        };
        DailyLimit.TextChanging += (_, _) => changed();
        StorageHint.Text = storageHint;
        ResetHint.Text = $"Límite de Quala. Aviso al 80 %. Reinicio a medianoche ({provider.ResetZone}).";
        Privacy.Text = engine switch
        {
            Engine.OpenAI => "Requiere la API de pago de OpenAI. Se factura por tokens, por separado de ChatGPT. El límite de solicitudes no fija un tope de gasto. Respeta la edad mínima de tu país y del servicio.",
            Engine.OpenRouter => "OpenRouter y el servidor de Gemma 4 reciben el texto. Los servidores gratuitos pueden conservarlo. Edad mínima de 18 años.",
            Engine.Gemini => "Solo para uso profesional, en regiones admitidas y sin acceso de menores de 18 años. El EEE, Suiza y Reino Unido exigen servicios de pago. En el nivel gratuito Google puede revisar el texto y usarlo para mejorar sus modelos.",
            _ => "Groq recibirá el texto seleccionado. Edad mínima de 18 años. Según el plan, puede haber cargos."
        };
    }

    void ResetCheck()
    {
        check?.Cancel();
        check = null;
        QuotaButton.IsEnabled = true;
        QuotaResult.Text = "Consulta a OpenRouter sin enviar texto.";
    }

    async void CheckQuota(object? sender, RoutedEventArgs e)
    {
        if (pipeline == null || !RouterCheck.IsVisible || check != null) return;
        if (!QuotaAuthorized)
        {
            QuotaResult.Text = "Revisa y acepta las condiciones antes de consultar.";
            return;
        }
        if (!AiTranslation.ValidKey(Key))
        {
            QuotaResult.Text = "Introduce tu clave de OpenRouter.";
            return;
        }
        using var current = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        check = current;
        QuotaButton.IsEnabled = false;
        QuotaResult.Text = "Consultando…";
        try
        {
            var quota = await pipeline.OpenRouterQuotaAsync(Key, current.Token);
            if (check == current) QuotaResult.Text = quota is { } q
                ? $"Quedan {q.Remaining} de {q.Limit} solicitudes gratuitas hoy."
                : "OpenRouter no informó la cuota diaria.";
        }
        catch (ProviderException ex) when (check == current) { QuotaResult.Text = ex.Message; }
        catch { if (check == current) QuotaResult.Text = "No se pudo consultar la cuota."; }
        finally
        {
            if (check == current)
            {
                check = null;
                QuotaButton.IsEnabled = true;
            }
        }
    }

    internal void Edit(string key, int limit)
    {
        ResetCheck();
        Secret.Text = key;
        DailyLimit.Text = limit.ToString(CultureInfo.InvariantCulture);
    }
    internal void ClearKey()
    {
        ResetCheck();
        Secret.Text = "";
    }
    internal string Key => Secret.Text?.Trim() ?? "";
    internal bool TryLimit(out int limit) =>
        int.TryParse(DailyLimit.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out limit) && limit > 0;
}
