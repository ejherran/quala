// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace Quala.Desktop;

public partial class AppearanceEditor : UserControl
{
    OverlayOptions saved = new();
    FontWeight preferredWeight;
    bool editing;

    public AppearanceEditor()
    {
        InitializeComponent();
        AddColors(Swatches, Hex, ("Quala", "#121620"), ("Negro", "#000000"), ("Azul", "#193459"),
            ("Verde", "#12483E"), ("Violeta", "#442E5D"), ("Crema", "#FAF6E8"), ("Blanco", "#FFFFFF"));
        AddColors(TextSwatches, TextColor, ("Blanco", "#FFFFFF"), ("Amarillo", "#FFD54F"), ("Menta", "#70F1C2"),
            ("Cielo", "#80D9FF"), ("Rosa", "#FFACCB"), ("Negro", "#000000"));
        AddColors(OutlineSwatches, OutlineColor, ("Negro", "#000000"), ("Azul", "#102845"), ("Violeta", "#161042"),
            ("Verde", "#003D35"), ("Granate", "#541433"), ("Blanco", "#FFFFFF"));
        AddColors(SubtitleBackgroundSwatches, SubtitleBackgroundColor, ("Negro", "#000000"), ("Quala", "#121620"),
            ("Azul", "#193459"), ("Violeta", "#191C37"), ("Verde", "#12483E"), ("Blanco", "#FFFFFF"));
        Placement.SelectionChanged += (_, _) => Preview();
        AppearanceSection.SelectionChanged += (_, _) => { SampleScroll.ScrollToHome(); StyleScroll.ScrollToHome(); Preview(); };
        CardFrame.Changed += Preview;
        SubtitleFrame.Changed += Preview;
        SizeChanged += (_, e) => SampleFit.MaxHeight = Math.Clamp(e.NewSize.Height - 136, 110, 176);
        SizePreview.SizeChanged += (_, _) => PreviewSize();
        MaxWidthPercent.ValueChanged += (_, _) => PreviewSize();
        MaxHeightPercent.ValueChanged += (_, _) => PreviewSize();
        ShowOriginal.IsCheckedChanged += (_, _) => Preview();
        Subtitles.IsCheckedChanged += (_, _) => Preview();
        SubtitleAlignment.SelectionChanged += (_, _) => Preview();
        LineSpacing.ValueChanged += (_, _) => Preview();
        SubtitleBackground.IsCheckedChanged += (_, _) => Preview();
        SubtitleTransparency.ValueChanged += (_, _) => Preview();
        OutlineWidth.ValueChanged += (_, _) => Preview();
        Transparency.ValueChanged += (_, _) => Preview();
        SubtitleWeight.ItemTemplate = new FuncDataTemplate<FontWeight>((weight, _) => new TextBlock
        {
            Text = WeightName(weight), FontWeight = weight
        });
        SubtitleWeight.SelectionChanged += (_, _) =>
        {
            if (editing || SubtitleWeight.SelectedItem is not FontWeight weight) return;
            preferredWeight = weight;
            Preview();
        };
        Fonts.SelectionChanged += (_, _) =>
        {
            if (editing) return;
            editing = true;
            UpdateWeights();
            editing = false;
            Preview();
        };
        TextSize.ValueChanged += (_, _) => Preview();
    }

    static string WeightName(FontWeight weight) => weight switch
    {
        FontWeight.Thin => "Fina",
        FontWeight.ExtraLight => "Extraligera",
        FontWeight.Light => "Ligera",
        FontWeight.SemiLight => "Semiligera",
        FontWeight.Normal => "Normal",
        FontWeight.Medium => "Media",
        FontWeight.SemiBold => "Seminegrita",
        FontWeight.Bold => "Negrita",
        FontWeight.ExtraBold => "Extranegrita",
        FontWeight.Black => "Negra",
        FontWeight.ExtraBlack => "Extranegra",
        _ => ((int)weight).ToString(System.Globalization.CultureInfo.InvariantCulture)
    };

    void UpdateWeights()
    {
        // The default family is an alias, so enumerate the concrete family behind it.
        var family = Fonts.SelectedIndex > 0 && Fonts.SelectedItem is string name
            ? OverlayPalette.Installed.Value[name] : FontManager.Current.DefaultFontFamily;
        var weights = family.FamilyTypefaces
            .Where(face => face.Style == FontStyle.Normal && Enum.IsDefined(face.Weight))
            .Select(face => face.Weight)
            .Append(FontWeight.Normal).Append(FontWeight.Bold)
            .Distinct().Order().ToArray();
        SubtitleWeight.ItemsSource = weights;
        SubtitleWeight.SelectedItem = weights.MinBy(w => Math.Abs((int)w - (int)preferredWeight));
    }

    void AddColors(StackPanel row, TextBox field, params (string Name, string Hex)[] colors)
    {
        FillColors(row, field, colors);
        field.TextChanging += (_, _) => Preview();
    }

    internal static void FillColors(StackPanel row, TextBox field, params (string Name, string Hex)[] colors)
    {
        foreach (var (name, hex) in colors)
        {
            var button = ColorButton(name, hex);
            button.Click += (_, _) => field.Text = hex;
            row.Children.Add(button);
        }
    }

    static Button ColorButton(string name, string hex)
    {
        var sample = new Border
        {
            Background = Brush.Parse(hex), CornerRadius = new(14), Width = 26, Height = 26,
            BorderThickness = new(1), BorderBrush = Brush.Parse("#55FFFFFF")
        };
        var button = new Button
        {
            Tag = hex, Content = sample, Padding = new(2), CornerRadius = new(18),
            Background = Brushes.Transparent, BorderThickness = new(2)
        };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        return button;
    }

    public void Edit(OverlayOptions options, bool reset = false)
    {
        editing = true;
        saved = options;
        CardFrame.Edit(options with { Subtitles = false });
        SubtitleFrame.Edit(options with { Subtitles = true });
        SampleScroll.ScrollToHome();
        StyleScroll.ScrollToHome();
        if (!reset) AppearanceSection.SelectedItem = TextTab;
        MaxWidthPercent.Value = options.MaxWidthPercent;
        MaxHeightPercent.Value = options.MaxHeightPercent;
        Placement.SelectedIndex = (int)options.Placement;
        Subtitles.IsChecked = options.Subtitles;
        SubtitleAlignment.SelectedIndex = (int)options.SubtitleAlignment;
        LineSpacing.Value = options.LineSpacing;
        SubtitleBackground.IsChecked = options.SubtitleBackground;
        SubtitleBackgroundColor.Text = options.SubtitleBackgroundColor;
        SubtitleTransparency.Value = options.SubtitleTransparency;
        TextColor.Text = options.TextColor;
        OutlineColor.Text = options.OutlineColor;
        OutlineWidth.Value = options.OutlineWidth;
        ShowOriginal.IsChecked = options.ShowOriginal;
        Hex.Text = options.Background;
        Transparency.Value = options.Transparency;
        TextSize.Value = options.Size;
        Fonts.ItemsSource ??= OverlayPalette.Installed.Value.Keys.Order(StringComparer.CurrentCultureIgnoreCase)
            .Prepend("Predeterminada").ToArray();
        Fonts.SelectedItem = options.Font;
        if (Fonts.SelectedIndex < 0) Fonts.SelectedIndex = 0;
        preferredWeight = options.SubtitleWeight;
        UpdateWeights();
        editing = false;
        Preview();
    }

    public string ShowInvalidSection()
    {
        if (!CardFrame.TryRead(out _) || !SubtitleFrame.TryRead(out _))
        {
            Subtitles.IsChecked = !SubtitleFrame.TryRead(out _);
            AppearanceSection.SelectedItem = FrameTab;
            return "Usa márgenes enteros de 0 a 48 y colores como #82B5FF.";
        }
        if (TextSize.Value is not (>= 12 and <= 40) || TextSize.Value % 1 != 0)
        {
            AppearanceSection.SelectedItem = TextTab;
            return "Usa un tamaño entero entre 12 y 40.";
        }
        AppearanceSection.SelectedItem = ColorTab;
        return "Usa un color hexadecimal de seis dígitos, como #121620.";
    }

    public OverlayOptions? Selection()
    {
        bool subtitles = Subtitles.IsChecked == true;
        var hex = OverlayOptions.NormalizeColor(Hex.Text);
        var text = OverlayOptions.NormalizeColor(TextColor.Text);
        var outline = OverlayOptions.NormalizeColor(OutlineColor.Text);
        var backdrop = OverlayOptions.NormalizeColor(SubtitleBackgroundColor.Text);
        bool showBackdrop = SubtitleBackground.IsChecked == true;
        if (!CardFrame.TryRead(out var card) || !SubtitleFrame.TryRead(out var caption)) return null;
        if (subtitles && showBackdrop && backdrop == null) return null;
        if (subtitles ? text == null || outline == null : hex == null) return null;
        if (TextSize.Value is not (>= 12 and <= 40) || TextSize.Value % 1 != 0) return null;
        return saved with
        {
            CardFrame = card,
            SubtitleFrame = caption,
            Placement = (OverlayPlacement)Placement.SelectedIndex,
            MaxWidthPercent = (int)MaxWidthPercent.Value,
            MaxHeightPercent = (int)MaxHeightPercent.Value,
            ShowOriginal = ShowOriginal.IsChecked == true,
            Background = hex ?? saved.Background,
            Transparency = (int)Transparency.Value,
            Font = Fonts.SelectedIndex > 0 ? (string)Fonts.SelectedItem! : "",
            Size = (int)TextSize.Value,
            Subtitles = subtitles,
            SubtitleAlignment = (SubtitleAlignment)SubtitleAlignment.SelectedIndex,
            SubtitleWeight = subtitles && SubtitleWeight.SelectedItem is FontWeight weight ? weight : preferredWeight,
            LineSpacing = (int)LineSpacing.Value,
            TextColor = text ?? saved.TextColor,
            OutlineColor = outline ?? saved.OutlineColor,
            OutlineWidth = (int)OutlineWidth.Value,
            SubtitleBackground = showBackdrop,
            SubtitleBackgroundColor = backdrop ?? saved.SubtitleBackgroundColor,
            SubtitleTransparency = (int)SubtitleTransparency.Value
        };
    }

    internal static void Highlight(StackPanel row, string? color)
    {
        foreach (Button swatch in row.Children)
            swatch.BorderBrush = Equals(swatch.Tag, color) ? Brush.Parse("#70F1C2") : Brushes.Transparent;
    }

    void PreviewSize()
    {
        if (editing) return;
        bool sizing = AppearanceSection.SelectedItem == SizeTab;
        SizePreview.IsVisible = SizeSettings.IsVisible = sizing;
        Sample.IsVisible = !sizing;
        StyleSettings.IsVisible = AppearanceSection.SelectedItem == TextTab;
        ColorSettings.IsVisible = AppearanceSection.SelectedItem == ColorTab;
        WidthValue.Text = $"{MaxWidthPercent.Value:0} %";
        HeightValue.Text = $"{MaxHeightPercent.Value:0} %";
        SizeOutline.Width = SizePreview.Bounds.Width * MaxWidthPercent.Value / 100;
        SizeOutline.Height = SizePreview.Bounds.Height * MaxHeightPercent.Value / 100;
        var placement = (OverlayPlacement)Placement.SelectedIndex;
        PlaceHint.Text = placement == OverlayPlacement.Floating
            ? "Arrastra la ventana para moverla. Quala recordará su posición."
            : "La ventana se centrará en ese borde de la pantalla de captura.";
        SampleFit.HorizontalAlignment = Sample.HorizontalAlignment = SizeOutline.HorizontalAlignment = placement switch
        {
            OverlayPlacement.Left => HorizontalAlignment.Left,
            OverlayPlacement.Right => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center
        };
        SampleFit.VerticalAlignment = Sample.VerticalAlignment = SizeOutline.VerticalAlignment = placement switch
        {
            OverlayPlacement.Top => VerticalAlignment.Top,
            OverlayPlacement.Bottom => VerticalAlignment.Bottom,
            _ => VerticalAlignment.Center
        };
    }

    void Preview()
    {
        if (editing) return;
        PreviewSize();
        bool subtitles = Subtitles.IsChecked == true;
        bool frame = AppearanceSection.SelectedItem == FrameTab;
        CardFrame.IsVisible = frame && !subtitles;
        SubtitleFrame.IsVisible = frame && subtitles;
        SubtitleColors.IsVisible = SubtitleHelp.IsVisible = SubtitleSettings.IsVisible = WeightColumn.IsVisible = subtitles;
        SubtitleBackgroundSettings.IsVisible = SubtitleBackground.IsChecked == true;
        OriginalRow.IsVisible = BackgroundSettings.IsVisible = !subtitles;
        if (Selection() is not { } style) return;
        SubtitleFrame.RefreshDefaults(style with { Subtitles = true });
        var palette = new OverlayPalette(style);
        Percent.Text = $"{style.Transparency} %";
        SubtitlePercent.Text = $"{style.SubtitleTransparency} %";
        ThicknessLabel.Text = style.OutlineWidth == 0 ? "Sin contorno" : $"{style.OutlineWidth} px";
        Highlight(Swatches, style.Background);
        Highlight(TextSwatches, style.TextColor);
        Highlight(OutlineSwatches, style.OutlineColor);
        Highlight(SubtitleBackgroundSwatches, style.SubtitleBackgroundColor);

        Sample.Background = palette.Background;
        style.ActiveFrame().Apply(Sample, SampleScroll, subtitles, palette);
        Sample.Width = frame ? 356 : subtitles ? 402 : double.NaN;
        double lineHeight = SubtitleText.LineHeightFor(style);
        bool limited = lineHeight > Math.Ceiling(style.Size * style.LineSpacing / 100d);
        SpacingValue.Text = limited ? $"{style.LineSpacing} % · mín. {lineHeight:0} px" : $"{style.LineSpacing} % · {lineHeight:0} px";
        SampleScroll.MaxHeight = frame
            ? subtitles ? Math.Max(1, Math.Floor(96 / lineHeight)) * lineHeight : 78
            : subtitles ? Math.Max(2, Math.Floor(110 / lineHeight)) * lineHeight : double.PositiveInfinity;
        SampleScroll.VerticalScrollBarVisibility = frame ? ScrollBarVisibility.Visible : ScrollBarVisibility.Auto;
        SampleEnglish.Text = frame ? "The sun is setting behind the castle." : "Good morning!";
        SampleSpanish.Text = frame
            ? "El sol se pone detrás del castillo. Desde la torre se ve el camino que atraviesa el bosque y llega hasta el otro lado del río. A lo lejos, las primeras luces del pueblo se reflejan en el agua."
            : !subtitles ? "¡Buenos días!" : style.Size > 26
                ? "El sol se esconde tras la torre."
                : "El camino al castillo cruza el bosque y termina junto al río.";
        SampleSubtitle.IsVisible = subtitles;
        if (subtitles) SampleSubtitle.SetText(SampleSpanish.Text!, style, palette.Family);
        SampleEnglish.IsVisible = !subtitles && style.ShowOriginal;
        SampleSpanish.IsVisible = !subtitles;
        SampleEnglish.Foreground = palette.Secondary;
        SampleSpanish.Foreground = palette.Text;
        SampleEnglish.FontFamily = SampleSpanish.FontFamily = palette.Family;
        SampleEnglish.FontSize = style.Size - 3;
        SampleSpanish.FontSize = style.Size;
    }
}
