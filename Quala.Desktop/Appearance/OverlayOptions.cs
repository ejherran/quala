// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Media;

namespace Quala.Desktop;

public enum OverlayPlacement { Floating, Top, Bottom, Left, Right }
public enum SubtitleAlignment { Automatic, Left, Center, Right, Justify }

public sealed record FloatingPosition(int X, int Y);

// Independent of provider credentials, consent, and any unsaved changes to them.
public sealed record OverlayOptions(OverlayPlacement Placement = OverlayPlacement.Floating,
    bool ShowOriginal = true, string Background = "#121620", int Transparency = 0,
    string Font = "", int Size = 19, FloatingPosition? Position = null, bool Subtitles = false,
    string TextColor = "#FFFFFF", string OutlineColor = "#000000", int OutlineWidth = 2,
    bool SubtitleBackground = false, string SubtitleBackgroundColor = "#121620", int SubtitleTransparency = 30,
    int MaxWidthPercent = 65, int MaxHeightPercent = 40,
    OverlayFrame? CardFrame = null, OverlayFrame? SubtitleFrame = null,
    SubtitleAlignment SubtitleAlignment = SubtitleAlignment.Automatic, int LineSpacing = 150,
    FontWeight SubtitleWeight = FontWeight.Bold)
{
    public OverlayFrame ActiveFrame()
    {
        if (!Subtitles) return CardFrame ?? new();
        if (SubtitleFrame != null) return SubtitleFrame;
        int edge = SubtitleBackground && SubtitleTransparency < 100 ? 1 : 0;
        int horizontal = (int)OverlayFrame.CloseSize;
        int vertical = (int)Math.Ceiling(Size / 5d) + OutlineWidth + 4 - edge;
        return new OverlayFrame(horizontal, vertical, horizontal, vertical, edge, 10);
    }

    public static string? NormalizeColor(string? value)
    {
        string? hex = value?.Trim();
        if (hex?.StartsWith('#') == true) hex = hex[1..];
        return hex is { Length: 6 } && hex.All(Uri.IsHexDigit) ? "#" + hex.ToUpperInvariant() : null;
    }

    internal OverlayOptions Normalize() => this with
    {
        Placement = Enum.IsDefined(Placement) ? Placement : OverlayPlacement.Floating,
        Background = NormalizeColor(Background) ?? "#121620",
        SubtitleBackgroundColor = NormalizeColor(SubtitleBackgroundColor) ?? "#121620",
        SubtitleTransparency = Math.Clamp(SubtitleTransparency, 0, 100),
        MaxWidthPercent = Math.Clamp(MaxWidthPercent, 10, 100),
        MaxHeightPercent = Math.Clamp(MaxHeightPercent, 10, 100),
        CardFrame = CardFrame?.Normalize(),
        SubtitleFrame = SubtitleFrame?.Normalize(),
        SubtitleAlignment = Enum.IsDefined(SubtitleAlignment) ? SubtitleAlignment : SubtitleAlignment.Automatic,
        SubtitleWeight = Enum.IsDefined(SubtitleWeight) ? SubtitleWeight : FontWeight.Bold,
        LineSpacing = Math.Clamp(LineSpacing, 100, 220),
        TextColor = NormalizeColor(TextColor) ?? "#FFFFFF",
        OutlineColor = NormalizeColor(OutlineColor) ?? "#000000",
        OutlineWidth = Math.Clamp(OutlineWidth, 0, 6),
        Transparency = Math.Clamp(Transparency, 0, 100),
        Font = Font ?? "",
        Size = Math.Clamp(Size, 12, 40)
    };

    public static OverlayOptions Load(string path) => AppearanceProfiles.Load(path).Current;

    public bool TrySave(string path)
    {
        var profiles = AppearanceProfiles.Load(path);
        profiles.Current = this;
        return profiles.TrySave(path);
    }
}

// Preview and result use the same font fallback, contrast and alpha calculation.
internal sealed class OverlayPalette
{
    public static readonly Lazy<Dictionary<string, FontFamily>> Installed = new(() =>
        FontManager.Current.SystemFonts.DistinctBy(f => f.Name).ToDictionary(f => f.Name));

    public FontFamily Family { get; }
    public SolidColorBrush Background { get; }
    public IBrush Text { get; }
    public IBrush Secondary { get; }
    public IBrush Accent { get; }
    public SolidColorBrush Rule { get; }
    public bool Light { get; }
    public bool NeedsBadgeBackdrop { get; }

    public static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            double c = channel / 255d;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }

    public OverlayPalette(OverlayOptions options)
    {
        Family = options.Font.Length > 0 && Installed.Value.TryGetValue(options.Font, out var font)
            ? font : FontFamily.Default;
        var color = Color.Parse(options.Subtitles ? options.SubtitleBackgroundColor : options.Background);
        int transparency = options.Subtitles
            ? (options.SubtitleBackground ? options.SubtitleTransparency : 100)
            : options.Transparency;
        byte alpha = (byte)(((100 - transparency) * 255 + 50) / 100);
        Background = new SolidColorBrush(new Color(alpha, color.R, color.G, color.B));
        double luminance = Luminance(color);
        Light = luminance > .18;
        NeedsBadgeBackdrop = alpha < 230 || luminance is > .12 and < .7;
        Text = Brush.Parse(Light ? "#080E16" : "#F2F5FF");
        Secondary = luminance is > .08 and < .45 ? Text : Brush.Parse(Light ? "#344155" : "#D9DFEE");
        Accent = luminance is > .08 and < .45 ? Text : Brush.Parse(Light ? "#005D49" : "#70F1C2");
        Rule = new SolidColorBrush(Color.Parse(Light ? "#45000000" : "#36FFFFFF"));
    }
}
