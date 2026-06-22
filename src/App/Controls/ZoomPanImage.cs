using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace TextureCodex.App.Controls;

public enum CheckerMode { Checkerboard, Solid }

/// <summary>Bitmap viewer with wheel-zoom (about cursor), drag-pan, and a checkerboard/solid
/// backdrop drawn behind the image so transparency is visible. Structural analogue of Audio
/// Codex's WaveformControl (styled props + Render override).</summary>
public sealed class ZoomPanImage : Control
{
    public static readonly StyledProperty<Bitmap?> SourceProperty =
        AvaloniaProperty.Register<ZoomPanImage, Bitmap?>(nameof(Source));
    public static readonly StyledProperty<double> ScaleProperty =
        AvaloniaProperty.Register<ZoomPanImage, double>(nameof(Scale), 1.0);
    public static readonly StyledProperty<double> OffsetXProperty =
        AvaloniaProperty.Register<ZoomPanImage, double>(nameof(OffsetX));
    public static readonly StyledProperty<double> OffsetYProperty =
        AvaloniaProperty.Register<ZoomPanImage, double>(nameof(OffsetY));
    public static readonly StyledProperty<CheckerMode> BgModeProperty =
        AvaloniaProperty.Register<ZoomPanImage, CheckerMode>(nameof(BgMode), CheckerMode.Checkerboard);
    public static readonly StyledProperty<Color> BgColorProperty =
        AvaloniaProperty.Register<ZoomPanImage, Color>(nameof(BgColor), Color.Parse("#202024"));

    public Bitmap? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public double Scale { get => GetValue(ScaleProperty); set => SetValue(ScaleProperty, value); }
    public double OffsetX { get => GetValue(OffsetXProperty); set => SetValue(OffsetXProperty, value); }
    public double OffsetY { get => GetValue(OffsetYProperty); set => SetValue(OffsetYProperty, value); }
    public CheckerMode BgMode { get => GetValue(BgModeProperty); set => SetValue(BgModeProperty, value); }
    public Color BgColor { get => GetValue(BgColorProperty); set => SetValue(BgColorProperty, value); }

    static ZoomPanImage()
    {
        AffectsRender<ZoomPanImage>(SourceProperty, ScaleProperty, OffsetXProperty, OffsetYProperty,
            BgModeProperty, BgColorProperty);
    }

    public ZoomPanImage()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    private Point _lastPointer;
    private bool _dragging;
    private bool _fitPending = true;
    private Bitmap? _lastSource;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty && !ReferenceEquals(_lastSource, Source))
        {
            _lastSource = Source;
            _fitPending = true;
            InvalidateVisual();
        }
        if (change.Property == BoundsProperty && _fitPending) Fit();
    }

    /// <summary>Scale to fit the image within the control with a small margin; recenter.</summary>
    public void Fit()
    {
        if (Source is not { } s || Bounds.Width < 4 || Bounds.Height < 4) return;
        double sx = (Bounds.Width - 24) / s.PixelSize.Width;
        double sy = (Bounds.Height - 24) / s.PixelSize.Height;
        Scale = Math.Max(0.02, Math.Min(Math.Min(sx, sy), 1.0));
        OffsetX = 0; OffsetY = 0;
        _fitPending = false;
    }

    public void ActualSize()
    {
        Scale = 1.0; OffsetX = 0; OffsetY = 0;
    }

    public void ZoomBy(double factor)
    {
        double s1 = Math.Clamp(Scale * factor, 0.02, 64);
        Scale = s1;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (Source == null) return;
        double s0 = Scale;
        double factor = Math.Pow(1.15, e.Delta.Y);
        double s1 = Math.Clamp(s0 * factor, 0.02, 64);
        if (Math.Abs(s1 - s0) < 1e-9) return;
        Point p = e.GetPosition(this);
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        // Keep the point under the cursor fixed while zooming.
        double vx = p.X - (center.X + OffsetX), vy = p.Y - (center.Y + OffsetY);
        OffsetX = p.X - center.X - vx * (s1 / s0);
        OffsetY = p.Y - center.Y - vy * (s1 / s0);
        Scale = s1;
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetCurrentPoint(this);
        if (pt.Properties.IsLeftButtonPressed)
        {
            _dragging = true;
            _lastPointer = pt.Position;
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        Point p = e.GetPosition(this);
        OffsetX += p.X - _lastPointer.X;
        OffsetY += p.Y - _lastPointer.Y;
        _lastPointer = p;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    public override void Render(DrawingContext ctx)
    {
        var full = new Rect(Bounds.Size);
        if (Source is not { } src)
        {
            ctx.FillRectangle(new SolidColorBrush(BgColor), full);
            return;
        }

        double imgW = src.PixelSize.Width * Scale, imgH = src.PixelSize.Height * Scale;
        double cx = Bounds.Width / 2 + OffsetX, cy = Bounds.Height / 2 + OffsetY;
        var dest = new Rect(cx - imgW / 2, cy - imgH / 2, imgW, imgH);

        // Backdrop behind the whole control (so panning never reveals an unpainted area).
        ctx.FillRectangle(new SolidColorBrush(BgMode == CheckerMode.Solid ? BgColor : Color.Parse("#1a1a1f")), full);

        // Checkerboard limited to the image rect so transparency reads clearly under the texture.
        if (BgMode == CheckerMode.Checkerboard)
            DrawChecker(ctx, dest);

        ctx.DrawImage(src, new Rect(src.Size), dest);
    }

    static readonly IBrush CheckA = new SolidColorBrush(Color.Parse("#3a3a40"));
    static readonly IBrush CheckB = new SolidColorBrush(Color.Parse("#2a2a30"));

    static void DrawChecker(DrawingContext ctx, Rect area)
    {
        const int cell = 12;
        using var _ = ctx.PushClip(area);
        ctx.FillRectangle(CheckA, area);
        int x0 = (int)Math.Floor(area.X / cell), y0 = (int)Math.Floor(area.Y / cell);
        int x1 = (int)Math.Ceiling(area.Right / cell), y1 = (int)Math.Ceiling(area.Bottom / cell);
        for (int gy = y0; gy < y1; gy++)
            for (int gx = x0; gx < x1; gx++)
                if (((gx + gy) & 1) == 0)
                    ctx.FillRectangle(CheckB, new Rect(gx * cell, gy * cell, cell, cell));
    }
}
