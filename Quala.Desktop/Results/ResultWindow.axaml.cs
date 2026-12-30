// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using System.Diagnostics;
using System.Text.Json;
using Quala.Core;

namespace Quala.Desktop;

public partial class ResultWindow : Window
{
    readonly PixelRect area;
    readonly PixelSize? sourceSize;
    readonly ITextTranslator translator;
    readonly SessionDiagnostics diagnostics;
    TranslationTarget target;
    Engine mode => target.Mode;
    public event Action? UsageChanged;
    CancellationTokenSource? job;
    readonly OverlayOptions options;
    readonly OverlayPalette palette;
    readonly OverlayFrame frame;
    PixelPoint? floating;
    bool watchingDrag, moved, placing;
    public event Action<PixelPoint>? MovedByUser;
    string original = "";
    public bool RestoreFocus { get; private set; } = true;
    public CancellationToken Lifetime { get; }

    public ResultWindow(PixelRect area, Engine mode, string apiKey, DesktopPlatform platform, Pipeline pipeline,
                        int limit = UsageSnapshot.DefaultMonthlyLimit, string myMemoryEmail = "", ServerOptions? server = null,
                        OverlayOptions? appearance = null)
        : this(area, new TranslationTarget(mode, apiKey, limit, myMemoryEmail, server), platform, pipeline, appearance) { }

    internal ResultWindow(PixelRect area, TranslationTarget target, DesktopPlatform platform, ITextTranslator translator,
                          OverlayOptions? appearance)
    {
        InitializeComponent();
        Lifetime = this.UntilClosed();
        this.area = area;
        sourceSize = platform.SourceWindowSize(area.Center);
        this.target = target;
        this.translator = translator;
        diagnostics = platform.Diagnostics;
        options = appearance ?? new();
        palette = new OverlayPalette(options);
        frame = options.ActiveFrame();
        if (options.Placement == OverlayPlacement.Floating)
        {
            if (options.Position is { } point) floating = new(point.X, point.Y);
            Header.Cursor = Subtitle.Cursor = new Cursor(StandardCursorType.SizeAll);
            PositionChanged += (_, e) =>
            {
                if (!watchingDrag || placing) return;
                floating = e.Point;
                moved = true;
            };
        }
        ApplyAppearance();
        if (mode.IsLocalServer()) LocalButton.Content = "Usar el traductor ligero";
        Opened += (_, _) => { platform.Prepare(this); Place(); };
        SizeChanged += (_, _) => Place();
        ScalingChanged += (_, _) => Dispatcher.UIThread.Post(Place);
        Closed += (_, _) =>
        {
            job?.Dispose();
            Subtitle.Dispose();
            if (options.Placement == OverlayPlacement.Floating) Header.Cursor?.Dispose();
            if (moved && floating is { } point) MovedByUser?.Invoke(point);
        };
        Deactivated += async (_, _) =>
        {
            await Task.Delay(170);
            if (!IsVisible || IsActive) return;
            RestoreFocus = false;
            Close();
        };
        Original.TextChanging += (_, _) =>
        {
            if (Original.Text == original) return;
            job?.Cancel();
            RetryButton.IsVisible = true;
            Translated.IsVisible = GoogleAttribution.IsVisible = Status.IsVisible = Notice.IsVisible = false;
        };
        AddHandler(KeyDownEvent, KeyPressed, RoutingStrategies.Tunnel);
    }

    void ApplyAppearance()
    {
        EnglishHeader.IsVisible = Original.IsVisible = Divider.IsVisible = !options.Subtitles && options.ShowOriginal;
        if (options.Transparency > 0 || options.Subtitles || frame.Radius > 0)
        {
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
            TransparencyBackgroundFallback = Brush.Parse(options.Subtitles ? options.SubtitleBackgroundColor : options.Background);
        }
        Background = Brushes.Transparent;
        Surface.Background = palette.Background;
        if (palette.Light) RequestedThemeVariant = ThemeVariant.Light;
        Foreground = Spanish.Foreground = palette.Text;
        Provider.Foreground = EnglishLabel.Foreground = Original.Foreground = Status.Foreground = palette.Secondary;
        EnglishIcon.Stroke = CloseButton.Foreground = CopyEnglish.Foreground = palette.Secondary;
        SpanishIcon.Stroke = CopySpanish.Foreground = palette.Accent;
        RetryButton.Foreground = LocalButton.Foreground = Brushes.White;
        SpanishLabel.Foreground = palette.Accent;
        ProviderRule.BorderBrush = EscKey.BorderBrush = Divider.Background = palette.Rule;
        frame.Apply(Surface, Scroll, options.Subtitles, palette);
        // A one-line viewport still needs enough track left to drag the thumb.
        Scroll.SizeChanged += (_, e) =>
            Scroll.Resources["ReadingMinThumb"] = Math.Clamp((e.NewSize.Height - 4) / 2, 6, 24);
        Original.FontFamily = Spanish.FontFamily = palette.Family;
        Original.FontSize = options.Size - 3;
        Spanish.FontSize = options.Size;
        if (palette.NeedsBadgeBackdrop) GoogleCredit.Background = Brush.Parse("#121620");
        if (options.Subtitles)
        {
            MinHeight = 1;
            double inset = frame.BorderWidth + frame.CloseInset;
            DismissSubtitle.Margin = new Thickness(0, inset, inset, 0);
            DismissSubtitle.CornerRadius = new CornerRadius(0, Math.Clamp(frame.Radius - frame.BorderWidth, 0, 11), 0, 8);
            if (palette.Background.Color.A >= 180)
            {
                DismissSubtitle.Background = palette.Light ? Brush.Parse("#18000000") : Brush.Parse("#24FFFFFF");
                DismissSubtitle.Foreground = palette.Text;
            }
            Header.IsVisible = SpanishLabel.IsVisible = CopySpanish.IsVisible = Spanish.IsVisible = false;
            Subtitle.IsVisible = true;
            ConfigureSubtitleDismissal();
            Status.IsVisible = false;
            Status.Background = Brush.Parse("#121620");
            Status.Foreground = Brushes.White;
            Status.Padding = new Thickness(12, 8);
        }
    }

    void ConfigureSubtitleDismissal()
    {
        OverlayRoot.PointerEntered += (_, _) => DismissSubtitle.IsVisible = true;
        OverlayRoot.PointerExited += (_, _) => DismissSubtitle.IsVisible = false;
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Right) return;
            e.Handled = true;
            Close();
        }, RoutingStrategies.Tunnel);
    }

    void Place()
    {
        if (!IsVisible || placing) return;
        var savedScreen = floating is { } saved ? Screens.ScreenFromPoint(saved) : null;
        var screen = savedScreen ?? Screens.ScreenFromPoint(area.Center) ?? Screens.Primary;
        if (screen == null) return;
        var work = screen.WorkingArea;
        placing = true;
        try
        {
            var limits = Geometry.OverlayLimit(options, sourceSize, work, DesktopScaling, GoogleAttribution.IsVisible);
            bool longText = original.Length > 160 || (Translated.IsVisible && Spanish.Text?.Length > 160);
            double desired = longText ? limits.Width :
                original.Split('\n').Any(line => line.Length > 32) ? 590 : 480;
            double height = limits.Height;
            if (options.Subtitles && Translated.IsVisible)
            {
                var pad = frame.Insets(true);
                desired = Math.Max(Subtitle.NaturalWidth, GoogleAttribution.IsVisible ? Geometry.CreditWidth : 32)
                    + pad.Left + pad.Right;
                double fixedHeight = pad.Top + pad.Bottom + (GoogleAttribution.IsVisible ? Geometry.CreditHeight : 0);
                height = fixedHeight + Subtitle.WholeLinesHeight(height - fixedHeight);
            }
            OverlayRoot.MaxHeight = height;
            Width = Math.Min(desired, limits.Width);
            var point = Geometry.Position(area, work, (int)Math.Ceiling(Width * DesktopScaling),
                (int)Math.Ceiling(Math.Max(1, Bounds.Height) * DesktopScaling), options.Placement,
                savedScreen != null ? floating : null);
            if (Position != point) Position = point;
        }
        finally { placing = false; }
    }
    void DragHeader(object? sender, PointerPressedEventArgs e)
    {
        if (options.Placement != OverlayPlacement.Floating || e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        watchingDrag = true;
        BeginMoveDrag(e);
    }
    void Exit(object? sender, RoutedEventArgs e) => Close();
    async void KeyPressed(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(); }
        else if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control) && Original.IsFocused)
        {
            e.Handled = true;
            await Display(Original.Text ?? "");
        }
    }
    async void Copy(object? sender, RoutedEventArgs e)
    {
        var button = (Button)sender!;
        var previous = button.Content;
        try
        {
            if (Clipboard == null) throw new InvalidOperationException();
            await Clipboard.SetTextAsync(((string?)button.Tag == "en" ? Original.Text : Spanish.Text) ?? "");
            button.IsEnabled = false;
            button.Content = "✓";
            await Task.Delay(850);
            button.Content = previous;
            button.IsEnabled = true;
        }
        catch { Error("El portapapeles está ocupado. Vuelve a intentarlo."); }
    }
    async void Retry(object? sender, RoutedEventArgs e) => await Display(Original.Text ?? "");
    async void UseLocal(object? sender, RoutedEventArgs e)
    {
        target = TranslationTarget.Local;
        await Display(Original.Text ?? "");
    }
    public void Error(string message)
    {
        Status.Text = message;
        Status.IsVisible = true;
        if (mode != Engine.Local && original.Length > 0) LocalButton.IsVisible = true;
    }

    public async Task Display(string text)
    {
        if (Lifetime.IsCancellationRequested) return;
        Scroll.ScrollToHome();
        job?.Cancel();
        job?.Dispose();
        job = CancellationTokenSource.CreateLinkedTokenSource(Lifetime);
        var cancel = job.Token;
        var request = target;
        original = text.Trim();
        Original.Text = original;
        GoogleAttribution.IsVisible = false;
        Translated.IsVisible = RetryButton.IsVisible = LocalButton.IsVisible = Notice.IsVisible = false;
        Compact.IsVisible = true;
        Provider.Text = mode.Name();
        Status.IsVisible = !options.Subtitles;
        Status.Text = mode.IsLocalServer() ? $"Traduciendo con {target.Model}…" : "Traduciendo…";
        Place();
        var phrases = Translation.Phrases(original);
        if (phrases.Length == 0) { Error("Escribe una frase para traducir."); return; }
        if (mode.Unavailable() is { } reasonUnavailable) { Error(reasonUnavailable); return; }
        var start = Stopwatch.GetTimestamp();
        TranslationResult result;
        try
        {
            result = await translator.TranslateAsync(phrases, request, cancel);
            cancel.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(result.Text)) throw new InvalidDataException();
        }
        catch (Exception) when (cancel.IsCancellationRequested)
        {
            diagnostics.Record(Stage.Translation, Outcome.Cancelled, start);
            return;
        }
        catch (Exception error)
        {
            var (stage, outcome, message) = Explain(error, request.Mode);
            diagnostics.Record(stage, outcome, start);
            Error(message);
            if (stage == Stage.Model) LocalButton.IsVisible = false;
            return;
        }
        finally { if (request.Mode.IsOnline()) UsageChanged?.Invoke(); }

        diagnostics.Record(Stage.Translation, result.Cached ? Outcome.Cache : Outcome.Ok, start);
        if (request.Mode.IsOnline() && result.Provider == Engine.Local)
        {
            if (result.Usage == null && result.LimitReason == null) diagnostics.Record(Stage.Storage);
            else diagnostics.Record(Stage.Usage, Outcome.Limit);
        }
        try
        {
            Spanish.Text = result.Text;
            if (result.Provider == Engine.GoogleCloud)
            {
                GoogleAttribution.Source = ProviderPolicy.GoogleResultBadge(palette.Light && !palette.NeedsBadgeBackdrop);
                GoogleAttribution.IsVisible = true;
            }
            Provider.Text = result.Provider.Name();
            if (result.Cached) Provider.Text += " · Caché";
            if (result.Provider.IsLocalServer()) Provider.Text += $" · {target.Model}";
            ToolTip.SetTip(Provider, Provider.Text);
            if (options.Subtitles)
                Subtitle.SetText(result.Text, options, Spanish.FontFamily);
            else if (result.LimitReason is { } reason)
            {
                NoticeText.Text = $"{reason} Se tradujo en el equipo.";
                Notice.IsVisible = true;
            }
            else if (mode.IsOnline()) ShowUsage(result);
            Translated.IsVisible = true;
            Status.IsVisible = false;
            Place();
        }
        catch
        {
            diagnostics.Record(Stage.Display);
            Error("La traducción está lista, pero no se pudo mostrar. Revisa la apariencia.");
            LocalButton.IsVisible = false;
        }
    }

    static (Stage, Outcome, string) Explain(Exception error, Engine provider) => error switch
    {
        ProviderException ex => ex.Failure switch
        {
            TranslationFailure.LocalModel => (Stage.Model, Outcome.Failed, ex.Message),
            TranslationFailure.Timeout => (Stage.Network, Outcome.Timeout, ex.Message),
            TranslationFailure.Connection => (Stage.Network, Outcome.Failed, ex.Message),
            TranslationFailure.Protocol => (Stage.Protocol, Outcome.Failed, ex.Message),
            TranslationFailure.UnknownOutcome => (Stage.Provider, Outcome.Unconfirmed, ex.Message),
            _ => (Stage.Provider, Outcome.Rejected, ex.Message)
        },
        _ when provider == Engine.Local => (Stage.Model, Outcome.Failed,
            "No se pudo usar el modelo local. Comprueba que la carpeta Models esté completa."),
        InvalidDataException when provider == Engine.GoogleCloud => (Stage.Protocol, Outcome.Failed,
            "Google devolvió una traducción incompleta. Se conserva el consumo reservado. Puedes traducir en el equipo."),
        JsonException or InvalidDataException => (Stage.Protocol, Outcome.Failed,
            $"{provider.Name()} devolvió una respuesta incompleta o incompatible."),
        OperationCanceledException or TimeoutException => (Stage.Network, Outcome.Timeout,
            $"Se agotó el tiempo de espera de {provider.Name()}."),
        HttpRequestException => (Stage.Network, Outcome.Failed,
            $"No se pudo conectar con {provider.Name()}. Comprueba tu conexión."),
        _ => (Stage.Translation, Outcome.Failed, $"No se pudo traducir con {provider.Name()}.")
    };

    void ShowUsage(TranslationResult result)
    {
        bool daily = mode != Engine.GoogleCloud;
        string period = daily ? "diario" : "mensual";
        if (result.Usage is { } usage) Provider.Text += result.Provider == Engine.Local
            ? $" · {(daily ? mode.Name() : "Google")} al {usage.Percent} %" : $" · {usage.Percent} %";
        NoticeText.Text = result switch
        {
            { Usage: null } => "No se pudo verificar el contador. Traducción local por precaución.",
            { Provider: Engine.Local, Usage.Exhausted: true } when mode.IsAi() =>
                $"Límite diario alcanzado. Modo local hasta la medianoche ({mode.Provider().ResetZone}).",
            { Provider: Engine.Local, Usage.Exhausted: true } => daily
                ? "Límite diario alcanzado. Traducción local hasta la medianoche."
                : "Límite mensual alcanzado. Traducción local hasta el próximo mes.",
            { Provider: Engine.Local } => $"Esta selección supera el saldo {(daily ? "de hoy" : "del mes")}. Se tradujo en el equipo.",
            { Usage.Exhausted: true, Cached: false } => $"Límite {period} alcanzado. Las siguientes frases nuevas se traducirán en el equipo.",
            { CrossedWarning: true } => $"Has usado al menos el 80 % de tu límite {period} de {mode.Name()}.",
            _ => ""
        };
        Notice.IsVisible = NoticeText.Text.Length > 0;
    }
}
