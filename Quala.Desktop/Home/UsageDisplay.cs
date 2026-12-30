// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Quala.Core;

namespace Quala.Desktop;

// One snapshot per refresh. The view only applies text, visibility and colors.
internal sealed class UsageDisplay
{
    internal static readonly NumberFormatInfo Numbers = new() { NumberGroupSeparator = "." };
    public static string TitleFor(Engine mode) =>
        mode == Engine.GoogleCloud ? $"{mode.Name()} · Este mes" : $"{mode.Name()} · Hoy";
    public string Summary { get; }
    public string Alert { get; }
    public string? Pause { get; }
    public TimeSpan RefreshAfter { get; }
    public bool ShowGoogle { get; }
    public double? Progress { get; }
    public string Percent { get; }
    public bool Warning { get; }

    public UsageDisplay(Engine mode, UsageSnapshot? usage, ProviderPause? pause)
    {
        if (pause != null)
        {
            var wait = pause.Remaining.TotalSeconds <= 60 ? $"{Math.Ceiling(pause.Remaining.TotalSeconds)} s"
                : $"{Math.Ceiling(pause.Remaining.TotalMinutes)} min";
            Pause = $"{pause.Reason} Modo local durante {wait}.";
        }
        RefreshAfter = TimeSpan.FromSeconds(pause == null ? 60 : Math.Clamp(pause.Remaining.TotalSeconds - 60, 1, 60));
        ShowGoogle = mode == Engine.GoogleCloud && pause == null && usage is { Exhausted: false };
        bool ai = mode.IsAi();
        Warning = usage is not { Warning: false };
        Progress = usage is { } u ? Math.Min(100, 100.0 * u.Used / u.Limit) : null;
        Percent = usage is { } value ? $"{value.Percent} %" : "";
        Summary = usage is { } total
            ? $"{total.Used.ToString("N0", Numbers)} de {total.Limit.ToString("N0", Numbers)} {(ai ? "solicitudes" : "caracteres")} en este equipo"
            : "No se pudo consultar el contador.";
        Alert = usage switch
        {
            null => "Modo local hasta que se pueda verificar el consumo.",
            { Exhausted: true } when ai => $"Modo local hasta la medianoche ({mode.Provider().ResetZone}).",
            { Exhausted: true } when mode == Engine.MyMemory => "Límite diario alcanzado. Modo local hasta la medianoche.",
            { Exhausted: true } => "Límite mensual alcanzado. Modo local para las frases nuevas.",
            { Warning: true, Remaining: 1 } when ai => "Queda 1 solicitud antes de pasar al modo local.",
            { Warning: true } left when ai => $"Quedan {left.Remaining.ToString("N0", Numbers)} solicitudes antes de pasar al modo local.",
            { Warning: true, Remaining: 1 } => "Queda 1 carácter antes de pasar al modo local.",
            { Warning: true } left => $"Quedan {left.Remaining.ToString("N0", Numbers)} caracteres antes de pasar al modo local.",
            _ => ""
        };
    }
}
