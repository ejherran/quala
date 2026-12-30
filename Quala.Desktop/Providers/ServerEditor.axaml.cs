// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Quala.Core;

namespace Quala.Desktop;

public partial class ServerEditor : UserControl
{
    Engine mode;
    IProviderQueries pipeline = null!;
    CancellationTokenSource? request;
    string preferred = "";
    bool editing;

    public ServerEditor() => InitializeComponent();

    internal void Configure(Engine engine, IProviderQueries service, string storage, Action changed)
    {
        mode = engine;
        pipeline = service;
        TokenRow.IsVisible = Token.IsVisible = TokenHint.IsVisible = engine == Engine.LmStudio;
        TokenHint.Text = storage.Replace("La clave", "El token");
        Help.Text = $"La lista se consulta en {mode.Name()} sin cargar modelos. La primera traducción puede tardar y consumir memoria.";
        Port.TextChanging += (_, _) =>
        {
            if (!editing) return;
            // An existing bearer token must not follow the user to a different port.
            preferred = "";
            Token.Text = "";
            Invalidate();
            changed();
        };
        Token.TextChanging += (_, _) => { if (editing) { Invalidate(); changed(); } };
        Models.SelectionChanged += (_, _) =>
        {
            if (Models.SelectedItem is not ServerModel selected) return;
            preferred = selected.Id;
            string label = selected.DisplayName ?? CountLabel(Models.ItemCount);
            Status(selected.Loaded ? $"{label} · En memoria" : label);
            changed();
        };
    }

    internal string Key => mode == Engine.LmStudio ? Token.Text?.Trim() ?? "" : "";
    static string CountLabel(int count) => count == 1 ? "1 modelo disponible" : $"{count} modelos disponibles";
    internal ServerOptions? Selection => request == null && Models.SelectedItem is ServerModel item && ValidPort(out int port)
        ? new(port, item.Id) : null;
    bool ValidPort(out int port) => int.TryParse(Port.Text, NumberStyles.None, CultureInfo.InvariantCulture, out port)
        && port is >= 1 and <= 65535;

    internal void Edit(ServerOptions options, string key)
    {
        CloseEditor();
        preferred = options.Model;
        Port.Text = options.Port.ToString(CultureInfo.InvariantCulture);
        Token.Text = key;
        editing = true;
    }

    internal void CloseEditor()
    {
        editing = false;
        Cancel();
        Token.Text = "";
    }

    internal void Cancel()
    {
        request?.Cancel();
        request = null;
        RefreshModels.IsEnabled = true;
    }

    void Status(string text, bool warning = false)
    {
        State.Text = text;
        State.Foreground = Brush.Parse(warning ? "#FFDA9A" : "#70F1C2");
    }

    void Invalidate()
    {
        Cancel();
        Models.ItemsSource = null;
        Models.IsEnabled = false;
        Status("Pulsa Actualizar lista para volver a conectar.", true);
    }

    void Refresh(object? sender, RoutedEventArgs e) => Discover();
    internal async void Discover()
    {
        Invalidate();
        if (!ValidPort(out int port)) { Status("El puerto debe estar entre 1 y 65535.", true); return; }
        using var current = new CancellationTokenSource();
        request = current;
        RefreshModels.IsEnabled = false;
        Status($"Consultando {mode.Name()}…");
        try
        {
            var available = await pipeline.ListModelsAsync(mode, port, Key, current.Token);
            if (current.IsCancellationRequested) return;
            if (available.Length == 0) { Status($"No hay modelos de texto locales. Descarga uno en {mode.Name()} y actualiza la lista.", true); return; }
            Models.ItemsSource = available;
            Models.IsEnabled = true;
            Models.SelectedItem = available.FirstOrDefault(m => m.Id == preferred);
            if (Models.SelectedItem == null)
            {
                if (preferred.Length > 0) Status($"El modelo «{preferred}» ya no está disponible. Elige otro.", true);
                else Status(CountLabel(available.Length));
            }
        }
        catch (Exception) when (current.IsCancellationRequested) { }
        catch (ProviderException ex) { Status(ex.Message, true); }
        catch { Status($"No se pudo consultar {mode.Name()}. Comprueba el puerto.", true); }
        finally
        {
            if (request == current) { request = null; RefreshModels.IsEnabled = true; }
        }
    }
}
