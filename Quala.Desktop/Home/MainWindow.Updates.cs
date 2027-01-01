// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Interactivity;
using Quala.Core;

namespace Quala.Desktop;

public partial class MainWindow
{
    readonly GitHubUpdates? updates;

    void CheckUpdates(object? sender, RoutedEventArgs e) => _ = CheckUpdatesAsync();

    void DismissUpdate(object? sender, RoutedEventArgs e) => UpdateNotice.IsVisible = false;

    async Task CheckUpdatesAsync()
    {
        if (updates == null || !CheckUpdatesButton.IsEnabled || lifetime.IsCancellationRequested) return;
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatus.Text = "Consultando GitHub…";
        ReleaseLink.IsVisible = false;
        try
        {
            var release = await updates.LatestAsync(lifetime);
            if (lifetime.IsCancellationRequested) return;
            if (release == null)
            {
                UpdateStatus.Text = "No se pudo consultar GitHub. Inténtalo más tarde.";
                return;
            }

            bool available = release.IsNewerThan(typeof(MainWindow).Assembly.GetName().Version!);
            UpdateNotice.IsVisible = ReleaseLink.IsVisible = available;
            if (available)
            {
                UpdateTitle.Text = UpdateStatus.Text = $"Quala {release.Version} disponible";
                UpdateLink.NavigateUri = ReleaseLink.NavigateUri = release.Page;
            }
            else
                UpdateStatus.Text = "No hay versiones más recientes.";
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally
        {
            if (!lifetime.IsCancellationRequested) CheckUpdatesButton.IsEnabled = true;
        }
    }
}
