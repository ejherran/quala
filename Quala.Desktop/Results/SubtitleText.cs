// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Quala.Desktop;

// Shared by the sample and the actual overlay. Draw the outline behind the glyphs
// so increasing its thickness never eats into the fill of a narrow letter.
public sealed class SubtitleText : Control, IDisposable
{
    TextLayout? layout;
    string? text;
    Typeface face;
    double size;
    IBrush fill = Brushes.White;
    GeometryGroup? outline;
    Pen? pen;
    double inset;
    double lineHeight;
    double verticalOffset;
    SubtitleAlignment alignment;
    public double NaturalWidth { get; private set; }
    // Leave space for accented capitals, descenders and the stroke on both sides.
    public static double LineHeightFor(OverlayOptions options) =>
        Math.Max(Math.Ceiling(options.Size * options.LineSpacing / 100d),
            Math.Ceiling(options.Size * 1.2) + 2 * options.OutlineWidth);

    public void SetText(string text, OverlayOptions options, FontFamily family)
    {
        AutomationProperties.SetName(this, text);
        this.text = text;
        face = new Typeface(family, weight: options.SubtitleWeight);
        size = options.Size;
        fill = Brush.Parse(options.TextColor);
        lineHeight = LineHeightFor(options);
        alignment = options.SubtitleAlignment;
        inset = options.OutlineWidth + 2;
        layout?.Dispose();
        layout = new TextLayout(text, face, size, fill, lineHeight: lineHeight);
        NaturalWidth = Math.Ceiling(layout.Width) + 2 * inset;
        pen = options.OutlineWidth == 0 ? null : new Pen(Brush.Parse(options.OutlineColor),
            2 * options.OutlineWidth, lineJoin: PenLineJoin.Round);
        outline = null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public double WholeLinesHeight(double available)
    {
        if (lineHeight <= 0) return available;
        var lines = Math.Floor(available / lineHeight);
        return lines < 1 ? available : lines * lineHeight;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (text == null) return default;
        var lines = LayoutFor(availableSize.Width);
        return new Size(Math.Ceiling(lines.Width) + 2 * inset, Math.Ceiling(lines.Height));
    }

    TextLayout LayoutFor(double width)
    {
        double wrap = Math.Max(1, width - 2 * inset);
        if (layout?.MaxWidth == wrap) return layout;
        layout?.Dispose();
        outline = null;
        TextLayout Create(TextAlignment align) => new(text!, face, size, fill, align, TextWrapping.Wrap,
            maxWidth: wrap, lineHeight: lineHeight);
        layout = Create(alignment switch
        {
            SubtitleAlignment.Center => TextAlignment.Center,
            SubtitleAlignment.Right => TextAlignment.Right,
            SubtitleAlignment.Justify => TextAlignment.Justify,
            _ => TextAlignment.Left
        });
        if (alignment == SubtitleAlignment.Automatic && layout.TextLines.Count <= 3)
        {
            layout.Dispose();
            layout = Create(TextAlignment.Center);
        }
        verticalOffset = FitInk(layout, (pen?.Thickness ?? 0) / 2);
        return layout;
    }

    // A tight line height doesn't necessarily move the font's baseline. Shift
    // the whole paragraph together so scrolling by whole lines preserves accents.
    static double FitInk(TextLayout lines, double stroke)
    {
        double min = double.NegativeInfinity, max = double.PositiveInfinity;
        foreach (var line in lines.TextLines)
        {
            foreach (var run in line.TextRuns)
            {
                if (run is not ShapedTextRun shaped) continue;
                var ink = shaped.GlyphRun.InkBounds;
                if (ink.Height <= 0) continue;
                double offset = line.Baseline - shaped.Baseline;
                min = Math.Max(min, stroke - ink.Top - offset);
                max = Math.Min(max, line.Height - stroke - ink.Bottom - offset);
            }
        }
        return max < min ? (min + max) / 2 : Math.Clamp(0, min, max);
    }

    // Use the same shaped glyph runs for the outline and the fill, including
    // the extra space between words when a line has been justified.
    static GeometryGroup BuildOutline(TextLayout lines, Point origin)
    {
        var group = new GeometryGroup();
        double top = origin.Y;
        foreach (var line in lines.TextLines)
        {
            double left = origin.X + line.Start;
            foreach (var run in line.TextRuns)
            {
                if (run is not ShapedTextRun shaped) continue;
                var path = shaped.GlyphRun.BuildGeometry();
                path.Transform = new TranslateTransform(left, top + line.Baseline - shaped.Baseline);
                group.Children.Add(path);
                left += shaped.Size.Width;
            }
            top += line.Height;
        }
        return group;
    }

    void ReleaseLayout()
    {
        layout?.Dispose();
        layout = null;
        outline = null;
    }

    public void Dispose()
    {
        ReleaseLayout();
        text = null;
        AutomationProperties.SetName(this, null);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // Detachment can be temporary. Preserve the text for reattachment.
        ReleaseLayout();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        if (text == null) return;
        var lines = LayoutFor(Bounds.Width);
        var origin = new Point(inset, verticalOffset);
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (pen != null)
        {
            outline ??= BuildOutline(lines, origin);
            context.DrawGeometry(pen.Brush, pen, outline);
        }
        lines.Draw(context, origin);
    }
}
