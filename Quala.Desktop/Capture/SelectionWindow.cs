// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Quala.Desktop;

sealed class SelectionWindow : Window, IDisposable
{
    readonly PixelRect screen;
    readonly FrozenImage surface;
    readonly Border prompt;
    bool disposed;
    PixelPoint? start;
    public event Action<Capture>? Selected;
    public event Action? Cancelled;

    public SelectionWindow(CaptureDisplay display, SKBitmap frame)
    {
        screen = display.Bounds;
        Title = "Quala · Seleccionar área";
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        ShowActivated = false;
        Topmost = true;
        Position = screen.Position;
        Width = screen.Width / display.Scaling;
        Height = screen.Height / display.Scaling;
        Background = Brushes.Black;
        prompt = new Border
        {
            Background = Brush.Parse("#141924"), CornerRadius = new CornerRadius(15),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            Padding = new Thickness(20, 12), Margin = new Thickness(0, 22, 0, 0),
            IsHitTestVisible = false, Child = new TextBlock
            {
                Text = "Arrastra sobre el texto    ·    Esc para cancelar",
                FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White
            }
        };
        surface = new FrozenImage(frame);
        try
        {
            Cursor = new Cursor(StandardCursorType.Cross);
            Content = new Grid { Children = { surface, prompt } };
        }
        catch { Dispose(); throw; }
        Closed += (_, _) => Dispose();
        Opened += (_, _) =>
        {
            Position = screen.Position;
            // Desktop positions and backing pixels can have different scales on Retina.
            Width = screen.Width / DesktopScaling;
            Height = screen.Height / DesktopScaling;
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Cancelled?.Invoke(); };
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        surface.Dispose();
        Cursor?.Dispose();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed) { Cancelled?.Invoke(); return; }
        if (!point.Properties.IsLeftButtonPressed) return;
        start = this.PointToScreen(point.Position);
        e.Pointer.Capture(this);
        prompt.IsVisible = false;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (start is not { } first) return;
        surface.Selection = new Rect(this.PointToClient(first), e.GetPosition(this)).Normalize();
        surface.InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (start is not { } first) return;
        start = null;
        e.Pointer.Capture(null);
        var area = Geometry.Drag(first, this.PointToScreen(e.GetPosition(this)), screen);
        if (area.Width < 8 || area.Height < 6)
        {
            surface.Selection = default;
            surface.InvalidateVisual();
            prompt.IsVisible = true;
            return;
        }
        Selected?.Invoke(new Capture(area, surface.Crop(screen, area)));
    }

    sealed class FrozenImage : Control, IDisposable
    {
        readonly Bitmap image;
        static readonly IBrush Dim = Brush.Parse("#66060919");
        static readonly Pen Outline = new(Brush.Parse("#70F1C2"), 2);
        public Rect Selection { get; set; }

        public FrozenImage(SKBitmap frame)
        {
            // The Windows capture is already BGRA. Avoid an extra full-screen
            // conversion while Avalonia copies the pixels into its own bitmap.
            using var converted = frame.ColorType == SKColorType.Bgra8888 ? null : frame.Copy(SKColorType.Bgra8888);
            var source = converted ?? frame;
            image = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, source.GetPixels(),
                new PixelSize(frame.Width, frame.Height), new Vector(96, 96), source.RowBytes);
        }

        // The displayed snapshot is the sole full-size buffer. Give OCR its
        // own small copy so that closing all selectors can release the rest.
        public SKBitmap Crop(PixelRect screen, PixelRect selection)
        {
            var area = Geometry.FrameArea(image.PixelSize, screen, selection);
            var crop = new SKBitmap(area.Width, area.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            try
            {
                image.CopyPixels(area, crop.GetPixels(), crop.ByteCount, crop.RowBytes);
                return crop;
            }
            catch
            {
                crop.Dispose();
                throw;
            }
        }

        public override void Render(DrawingContext context)
        {
            var whole = new Rect(Bounds.Size);
            context.DrawImage(image, whole);
            context.FillRectangle(Dim, whole);
            if (Selection.Width <= 0 || Selection.Height <= 0) return;
            using (context.PushClip(Selection)) context.DrawImage(image, whole);
            context.DrawRectangle(null, Outline, Selection);
        }
        public void Dispose() => image.Dispose();
    }
}
