// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Quala.Desktop;

public partial class FrameEditor : UserControl
{
    bool editing, custom, subtitles;
    OverlayFrame? defaults;
    public event Action? Changed;

    public FrameEditor()
    {
        InitializeComponent();
        AppearanceEditor.FillColors(EdgeSwatches, EdgeColor, ("Grafito", "#353D50"), ("Negro", "#000000"),
            ("Blanco", "#FFFFFF"), ("Azul", "#82B5FF"), ("Menta", "#70F1C2"), ("Naranja", "#FFB879"));
        AppearanceEditor.FillColors(ScrollSwatches, ScrollColor, ("Menta", "#70F1C2"), ("Azul", "#82B5FF"),
            ("Lavanda", "#C2A6FF"), ("Rosa", "#FF93AE"), ("Naranja", "#FFB879"), ("Blanco", "#FFFFFF"),
            ("Grafito", "#353D50"));
        foreach (var field in new[] { PadLeft, PadTop, PadRight, PadBottom })
            field.ValueChanged += (_, _) => Update();
        EdgeWidth.ValueChanged += (_, _) => Update();
        Rounding.ValueChanged += (_, _) => Update();
        EdgeColor.TextChanging += (_, _) => Update();
        ScrollColor.TextChanging += (_, _) => Update();
    }

    void AutomaticColor(object? sender, RoutedEventArgs e) => EdgeColor.Text = "";

    public void Edit(OverlayOptions options)
    {
        subtitles = options.Subtitles;
        Mode.Text = subtitles ? "Subtítulos" : "Tarjeta";
        custom = (subtitles ? options.SubtitleFrame : options.CardFrame) != null;
        SetValues(options.ActiveFrame());
    }

    public void RefreshDefaults(OverlayOptions options)
    {
        if (!custom && defaults != options.ActiveFrame()) SetValues(options.ActiveFrame());
    }

    void SetValues(OverlayFrame frame)
    {
        editing = true;
        defaults = frame;
        PadLeft.Value = frame.Left;
        PadTop.Value = frame.Top;
        PadRight.Value = frame.Right;
        PadBottom.Value = frame.Bottom;
        EdgeWidth.Value = frame.BorderWidth;
        Rounding.Value = frame.Radius;
        EdgeColor.Text = frame.BorderColor ?? "";
        ScrollColor.Text = frame.ScrollbarColor;
        editing = false;
        ShowValues(frame);
    }

    void Update()
    {
        if (editing) return;
        custom = true;
        if (TryRead(out var frame) && frame != null) ShowValues(frame);
        Changed?.Invoke();
    }

    void ShowValues(OverlayFrame frame)
    {
        EdgeValue.Text = $"{frame.BorderWidth} px";
        RadiusValue.Text = $"{frame.Radius} px";
        var pad = frame.Padding(subtitles);
        MarginHint.IsVisible = pad.Right > frame.Right || pad.Left > frame.Left;
        MarginHint.Text = subtitles && pad.Right > frame.Right && pad.Left == frame.Left
            ? $"El cierre necesita {pad.Right:0} px a la derecha."
            : $"Márgenes ajustados a las esquinas · Izquierda {pad.Left:0} px · Derecha {pad.Right:0} px";
        AppearanceEditor.Highlight(EdgeSwatches, frame.BorderColor);
        AppearanceEditor.Highlight(ScrollSwatches, frame.ScrollbarColor);
    }

    public bool TryRead(out OverlayFrame? frame)
    {
        frame = null;
        if (!custom) return true;
        var edge = OverlayOptions.NormalizeColor(EdgeColor.Text);
        var thumb = OverlayOptions.NormalizeColor(ScrollColor.Text);
        if (thumb == null || (edge == null && !string.IsNullOrWhiteSpace(EdgeColor.Text))) return false;
        static bool Valid(decimal n) => n is >= 0 and <= 48 && n % 1 == 0;
        if (PadLeft.Value is not { } left || PadRight.Value is not { } right ||
            PadTop.Value is not { } top || PadBottom.Value is not { } bottom ||
            !Valid(left) || !Valid(top) || !Valid(right) || !Valid(bottom)) return false;
        frame = new OverlayFrame((int)left, (int)top, (int)right, (int)bottom, (int)EdgeWidth.Value,
            (int)Rounding.Value, edge, thumb);
        return true;
    }
}
