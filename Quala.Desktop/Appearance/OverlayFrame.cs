// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Quala.Desktop;

public sealed record OverlayFrame(int Left = 18, int Top = 12, int Right = 18, int Bottom = 18,
    int BorderWidth = 1, int Radius = 8, string? BorderColor = null, string ScrollbarColor = "#70F1C2")
{
    public const double CloseSize = 22;

    internal OverlayFrame Normalize() => this with
    {
        Left = Math.Clamp(Left, 0, 48),
        Top = Math.Clamp(Top, 0, 48),
        Right = Math.Clamp(Right, 0, 48),
        Bottom = Math.Clamp(Bottom, 0, 48),
        BorderWidth = Math.Clamp(BorderWidth, 0, 8),
        Radius = Math.Clamp(Radius, 0, 32),
        BorderColor = OverlayOptions.NormalizeColor(BorderColor),
        ScrollbarColor = OverlayOptions.NormalizeColor(ScrollbarColor) ?? "#70F1C2"
    };

    // The diagonal of a 90° arc meets the safe content rectangle at r * (1 - 1 / sqrt(2)).
    static double CornerInset(double radius) => Math.Ceiling(Math.Max(0, radius) * (1 - 1 / Math.Sqrt(2)));
    internal double CloseInset => CornerInset(Radius - BorderWidth - 10);

    internal Thickness Padding(bool subtitles)
    {
        double corner = CornerInset(Radius - BorderWidth);
        double side = Math.Min(Top, Bottom) < corner ? corner : 0;
        double right = Math.Max(Right, side);
        // The close button can sit in either margin without shifting the text on hover.
        if (subtitles && Top < CloseSize + CloseInset) right = Math.Max(right, CloseSize + CloseInset);
        return new Thickness(Math.Max(Left, side), Top, right, Bottom);
    }

    internal Thickness Insets(bool subtitles) => Padding(subtitles) + new Thickness(BorderWidth);

    internal void Apply(Border surface, ScrollViewer scroll, bool subtitles, OverlayPalette palette)
    {
        surface.Padding = Padding(subtitles);
        surface.BorderThickness = new Thickness(BorderWidth);
        surface.CornerRadius = new CornerRadius(Radius);
        surface.BorderBrush = BorderColor != null ? Brush.Parse(BorderColor)
            : new SolidColorBrush(palette.Rule.Color, subtitles && palette.Background.Color.A > 0
                ? palette.Background.Color.A / 255d : 1);
        var thumb = Color.Parse(ScrollbarColor);
        scroll.Resources["ReadingThumb"] = new SolidColorBrush(thumb);
        scroll.Resources["ReadingTrack"] = Brush.Parse(OverlayPalette.Luminance(thumb) < .18 ? "#C0F2F5FF" : "#990C1420");
    }
}
