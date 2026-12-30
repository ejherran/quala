// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Quala.Desktop;

public partial class MainWindow
{
    enum ProfileAction { Create, Rename, Delete }
    ProfileAction action;
    AppearanceProfiles? draft;
    OverlayOptions? initialPreview, pendingCopy;
    bool fillingPicker;

    AppearanceProfiles CopyProfiles()
    {
        // A floating window reports its final drag on close, after a short deactivation delay.
        capture.CloseResult();
        return profiles.Copy();
    }

    void FillPicker(ComboBox picker, AppearanceProfiles source)
    {
        fillingPicker = true;
        picker.ItemsSource = source.Names;
        picker.SelectedIndex = source.ActiveIndex;
        fillingPicker = false;
    }

    void SwitchProfile(object? sender, SelectionChangedEventArgs e)
    {
        int index = QuickProfile.SelectedIndex;
        if (fillingPicker || index < 0 || index == profiles.ActiveIndex) return;
        var next = CopyProfiles();
        next.Select(index);
        if (!profileSession.Save(next))
        {
            QuickProfile.SelectedIndex = profiles.ActiveIndex;
            QuickProfileError.Text = "No se pudo guardar el cambio. Sigue activo el perfil anterior.";
            platform.Diagnostics.Record(Stage.Storage);
            return;
        }
        QuickProfileError.Text = "";
    }

    void EditAppearance(object? sender, RoutedEventArgs e)
    {
        OpenSettingsPanel();
        ShowSection(AppearanceButton);
    }

    void BeginAppearance()
    {
        draft = CopyProfiles();
        ProfileNotice.IsVisible = false;
        RefreshProfileBar();
        EndProfileAction();
        ShowStyle(draft.Current);
    }

    void RefreshProfileBar()
    {
        if (draft == null) return;
        FillPicker(ProfilePicker, draft);
        DeleteProfile.IsVisible = DeleteProfile.IsEnabled = draft.CanDelete;
    }

    void ShowStyle(OverlayOptions options)
    {
        Appearance.Edit(options);
        // Installed fonts and weights can differ from those saved. Browsing a
        // profile must not replace its preferences with the preview's fallbacks.
        initialPreview = Appearance.Selection();
        ProfileError.Text = AppearanceError.Text = "";
    }

    void PreviewProfile(object? sender, SelectionChangedEventArgs e)
    {
        int index = ProfilePicker.SelectedIndex;
        if (fillingPicker || draft == null || index < 0 || index == draft.ActiveIndex) return;
        if (Appearance.Selection() is not { } style)
        {
            ProfilePicker.SelectedIndex = draft.ActiveIndex;
            ProfileError.Text = Appearance.ShowInvalidSection();
            return;
        }
        if (style != initialPreview) draft.Current = style;
        draft.Select(index);
        ShowStyle(draft.Current);
    }

    void StartProfileAction(object? sender, RoutedEventArgs e)
    {
        if (draft == null) return;
        action = sender == NewProfile ? ProfileAction.Create :
            sender == RenameProfile ? ProfileAction.Rename : ProfileAction.Delete;
        pendingCopy = action == ProfileAction.Create ? Appearance.Selection() : null;
        if (action == ProfileAction.Create && pendingCopy == null)
        {
            ProfileError.Text = Appearance.ShowInvalidSection();
            return;
        }
        (ProfileQuestion.Text, ConfirmProfile.Content) = action switch
        {
            ProfileAction.Create => ("El nuevo perfil copiará la apariencia de la vista previa.", "Crear"),
            ProfileAction.Rename => ("Elige un nuevo nombre para este perfil.", "Renombrar"),
            _ => ($"¿Eliminar el perfil «{draft.Active}»?", "Eliminar")
        };
        ProfileName.Text = action == ProfileAction.Rename ? draft.Active : "";
        ProfileName.IsVisible = action != ProfileAction.Delete;
        ShowProfilePrompt(true);
        if (ProfileName.IsVisible)
        {
            ProfileName.Focus();
            ProfileName.SelectAll();
        }
        else CancelProfile.Focus();
    }

    void ProfileNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        ApplyProfileAction(sender, e);
    }

    void ApplyProfileAction(object? sender, RoutedEventArgs e)
    {
        if (draft == null) return;
        if (action == ProfileAction.Delete)
        {
            draft.DeleteActive();
            ShowStyle(draft.Current);
        }
        else
        {
            if (draft.SetName(ProfileName.Text, pendingCopy) is { } error)
            {
                ProfileError.Text = error;
                ProfileName.Focus();
                return;
            }
            if (pendingCopy != null) initialPreview = pendingCopy;
        }
        RefreshProfileBar();
        EndProfileAction();
        ProfileNotice.IsVisible = true;
    }

    void EndProfileAction(object? sender = null, RoutedEventArgs? e = null)
    {
        pendingCopy = null;
        ShowProfilePrompt(false);
    }

    void ShowProfilePrompt(bool visible)
    {
        ProfilePrompt.IsVisible = visible;
        ProfileBar.IsVisible = !visible;
        ResetAppearance.IsEnabled = Appearance.IsEnabled = !visible;
        AppearanceActions.IsEnabled = !visible;
        ProfileError.Text = "";
    }

    void ResetStyle(object? sender, RoutedEventArgs e)
    {
        Appearance.Edit(new(), reset: true);
        initialPreview = null;
        ProfileError.Text = AppearanceError.Text = "";
    }

    void SaveStyle(object? sender, RoutedEventArgs e)
    {
        if (draft == null || ProfilePrompt.IsVisible) return;
        if (Appearance.Selection() is not { } selected)
        {
            AppearanceError.Text = Appearance.ShowInvalidSection();
            return;
        }
        if (selected != initialPreview) draft.Current = selected;
        if (!profileSession.Save(draft))
        {
            AppearanceError.Text = "No se pudo guardar la apariencia.";
            platform.Diagnostics.Record(Stage.Storage);
            return;
        }
        FillPicker(QuickProfile, profiles);
        QuickProfileError.Text = "";
        LeaveAppearance();
    }

    void CloseAppearance(object? sender, RoutedEventArgs e) => LeaveAppearance();
    void LeaveAppearance()
    {
        draft = null;
        if (previousSection == null) ShowDashboard();
        else ShowSection(previousSection);
    }
}
