using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameFlowStudio.Contracts.Appearance;

namespace GameFlowStudio.Desktop.Controls;

public sealed class CanvasAppearancePreview : FrameworkElement
{
    public static readonly DependencyProperty AppearanceProperty = DependencyProperty.Register(
        nameof(Appearance),
        typeof(CanvasAppearance),
        typeof(CanvasAppearancePreview),
        new FrameworkPropertyMetadata(CanvasAppearanceDefaults.Create(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ImageSourceProperty = DependencyProperty.Register(
        nameof(ImageSource),
        typeof(ImageSource),
        typeof(CanvasAppearancePreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowSampleFlowProperty = DependencyProperty.Register(
        nameof(ShowSampleFlow),
        typeof(bool),
        typeof(CanvasAppearancePreview),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Color NodeSurface = Color.FromRgb(0xF8, 0xF8, 0xF8);
    private static readonly Color NodeBorder = Color.FromRgb(0xC5, 0xCD, 0xD6);

    public CanvasAppearance? Appearance
    {
        get => (CanvasAppearance?)GetValue(AppearanceProperty);
        set => SetValue(AppearanceProperty, value);
    }

    public ImageSource? ImageSource
    {
        get => (ImageSource?)GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    public bool ShowSampleFlow
    {
        get => (bool)GetValue(ShowSampleFlowProperty);
        set => SetValue(ShowSampleFlowProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        var bounds = new Rect(0, 0, width, height);
        var appearance = CanvasAppearanceValidator.Normalize(Appearance);
        drawingContext.PushClip(new RectangleGeometry(bounds, 2, 2));
        drawingContext.DrawRectangle(CreateBackgroundBrush(appearance.Background), null, bounds);
        DrawImage(drawingContext, bounds, appearance.Background);
        DrawGrid(drawingContext, bounds, appearance.Grid);
        if (ShowSampleFlow) DrawSampleFlow(drawingContext, bounds, appearance);
        drawingContext.Pop();
    }

    private Brush CreateBackgroundBrush(CanvasBackgroundSettings background)
    {
        var baseColor = ParseColor(background.Color, Colors.White);
        if (background.Type != "gradient") return new SolidColorBrush(baseColor);

        var start = ParseColor(background.Gradient.StartColor, baseColor);
        var end = ParseColor(background.Gradient.EndColor, baseColor);
        var radians = background.Gradient.Angle * Math.PI / 180;
        var direction = new Vector(Math.Sin(radians), -Math.Cos(radians));
        var startPoint = new Point(0.5, 0.5) - direction * 0.5;
        var endPoint = new Point(0.5, 0.5) + direction * 0.5;
        return new LinearGradientBrush(start, end, startPoint, endPoint);
    }

    private void DrawImage(DrawingContext drawingContext, Rect bounds, CanvasBackgroundSettings background)
    {
        if (background.Type != "image" || ImageSource is not { } source) return;
        var sourceWidth = source is BitmapSource bitmap ? bitmap.PixelWidth : source.Width;
        var sourceHeight = source is BitmapSource bitmapSource ? bitmapSource.PixelHeight : source.Height;
        if (sourceWidth <= 0 || sourceHeight <= 0) return;

        drawingContext.PushOpacity(Math.Clamp(background.Image.Opacity, 0, 1));
        drawingContext.PushClip(new RectangleGeometry(bounds, 2, 2));
        switch (background.Image.Fit)
        {
            case "contain":
            {
                var scale = Math.Min(bounds.Width / sourceWidth, bounds.Height / sourceHeight);
                var width = sourceWidth * scale;
                var height = sourceHeight * scale;
                drawingContext.DrawImage(source, new Rect((bounds.Width - width) / 2, (bounds.Height - height) / 2, width, height));
                break;
            }
            case "center":
                drawingContext.DrawImage(source, new Rect(
                    (bounds.Width - sourceWidth) / 2,
                    (bounds.Height - sourceHeight) / 2,
                    sourceWidth,
                    sourceHeight));
                break;
            case "tile":
            {
                var brush = new ImageBrush(source)
                {
                    TileMode = TileMode.Tile,
                    Stretch = Stretch.Uniform,
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewport = new Rect(0, 0, sourceWidth, sourceHeight),
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                };
                drawingContext.DrawRectangle(brush, null, bounds);
                break;
            }
            default:
            {
                var brush = new ImageBrush(source) { Stretch = Stretch.UniformToFill };
                drawingContext.DrawRectangle(brush, null, bounds);
                break;
            }
        }
        drawingContext.Pop();
        drawingContext.Pop();
    }

    private void DrawGrid(DrawingContext drawingContext, Rect bounds, CanvasGridSettings grid)
    {
        if (grid.Type == "none") return;
        var color = ParseColor(grid.Color, Color.FromRgb(0xCF, 0xD9, 0xE3));
        var zoom = bounds.Height < 70 ? 0.3 : 0.72;
        var effectiveGap = grid.Gap * zoom * CanvasAppearanceValidator.AdaptiveGridMultiplier(grid.Gap, zoom, grid.Adaptive);
        effectiveGap = Math.Max(6, effectiveGap);

        if (grid.Type == "dots")
        {
            var brush = new SolidColorBrush(WithAlpha(color, grid.Opacity));
            brush.Freeze();
            var radius = Math.Max(0.75, Math.Min(1.1, effectiveGap * 0.055));
            for (var x = effectiveGap / 2; x < bounds.Width; x += effectiveGap)
                for (var y = effectiveGap / 2; y < bounds.Height; y += effectiveGap)
                    drawingContext.DrawEllipse(brush, null, new Point(x, y), radius, radius);
            return;
        }

        if (grid.Type == "cross")
        {
            var pen = CreatePen(WithAlpha(color, grid.Opacity), 1);
            var arm = Math.Min(4, effectiveGap * 0.22);
            for (var x = effectiveGap / 2; x < bounds.Width; x += effectiveGap)
            {
                for (var y = effectiveGap / 2; y < bounds.Height; y += effectiveGap)
                {
                    drawingContext.DrawLine(pen, new Point(x - arm, y), new Point(x + arm, y));
                    drawingContext.DrawLine(pen, new Point(x, y - arm), new Point(x, y + arm));
                }
            }
            return;
        }

        var minorAlpha = grid.Type == "majorMinor" ? grid.Opacity * 0.58 : grid.Opacity;
        var minorPen = CreatePen(WithAlpha(color, minorAlpha), grid.Type == "majorMinor" ? 0.8 : 1);
        DrawGridLines(drawingContext, bounds, effectiveGap, minorPen);
        if (grid.Type == "majorMinor")
        {
            var majorPen = CreatePen(WithAlpha(color, grid.Opacity), 1.25);
            DrawGridLines(
                drawingContext,
                bounds,
                effectiveGap * CanvasAppearanceDefaults.MajorGridMultiplier,
                majorPen);
        }
    }

    private static void DrawGridLines(DrawingContext drawingContext, Rect bounds, double gap, Pen pen)
    {
        for (var x = 0d; x <= bounds.Width; x += gap)
            drawingContext.DrawLine(pen, new Point(x, 0), new Point(x, bounds.Height));
        for (var y = 0d; y <= bounds.Height; y += gap)
            drawingContext.DrawLine(pen, new Point(0, y), new Point(bounds.Width, y));
    }

    private void DrawSampleFlow(DrawingContext drawingContext, Rect bounds, CanvasAppearance appearance)
    {
        if (bounds.Width < 220 || bounds.Height < 130) return;
        var dark = CanvasAppearanceValidator.IsDarkBackground(appearance);
        var edgeColor = dark ? Color.FromRgb(0x91, 0xA8, 0xBD) : Color.FromRgb(0x68, 0x78, 0x87);
        var accent = dark ? Color.FromRgb(0x62, 0xB1, 0xFF) : Color.FromRgb(0x00, 0x78, 0xD4);
        var nodeWidth = Math.Min(138, bounds.Width * 0.34);
        var nodeHeight = Math.Min(58, bounds.Height * 0.24);
        var left = new Rect(bounds.Width * 0.12, bounds.Height * 0.28, nodeWidth, nodeHeight);
        var right = new Rect(bounds.Width * 0.62, bounds.Height * 0.48, nodeWidth, nodeHeight);

        var start = new Point(left.Right, left.Top + left.Height / 2);
        var end = new Point(right.Left, right.Top + right.Height / 2);
        var horizontal = Math.Max(22, (end.X - start.X) * 0.5);
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, false, false);
            context.BezierTo(
                new Point(start.X + horizontal, start.Y),
                new Point(end.X - horizontal, end.Y),
                end,
                true,
                false);
        }
        geometry.Freeze();
        if (CanvasAppearanceValidator.IsComplexBackground(appearance))
        {
            var haloColor = dark ? Color.FromArgb(180, 0, 0, 0) : Color.FromArgb(200, 255, 255, 255);
            drawingContext.DrawGeometry(null, CreatePen(haloColor, 4), geometry);
        }
        var edgePen = CreatePen(edgeColor, 2);
        drawingContext.DrawGeometry(null, edgePen, geometry);

        DrawSampleNode(drawingContext, left, "开始", Color.FromRgb(0x22, 0xC5, 0x5E), false, accent);
        DrawSampleNode(drawingContext, right, "动作", Color.FromRgb(0x3B, 0x82, 0xF6), true, accent);
        drawingContext.DrawEllipse(
            new SolidColorBrush(Color.FromRgb(0xD7, 0xA6, 0x00)),
            null,
            new Point(right.Right - 11, right.Top + 11),
            3.2,
            3.2);
    }

    private void DrawSampleNode(
        DrawingContext drawingContext,
        Rect bounds,
        string label,
        Color nodeColor,
        bool selected,
        Color accent)
    {
        if (selected)
        {
            var ring = CreatePen(accent, 2);
            var expanded = Rect.Inflate(bounds, 2, 2);
            drawingContext.DrawRoundedRectangle(null, ring, expanded, 4, 4);
        }
        var surface = new SolidColorBrush(NodeSurface);
        surface.Freeze();
        var border = CreatePen(NodeBorder, 1);
        drawingContext.DrawRoundedRectangle(surface, border, bounds, 3, 3);
        var accentBrush = new SolidColorBrush(nodeColor);
        accentBrush.Freeze();
        drawingContext.DrawRoundedRectangle(accentBrush, null, new Rect(bounds.X + 1, bounds.Y + 1, 3, bounds.Height - 2), 1, 1);

        var typeface = new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var text = new FormattedText(
            label,
            CultureInfo.GetCultureInfo("zh-CN"),
            FlowDirection.LeftToRight,
            typeface,
            Math.Clamp(bounds.Height * 0.23, 10, 12),
            new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x24)),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawingContext.DrawText(text, new Point(bounds.X + 12, bounds.Y + bounds.Height * 0.32));
    }

    private static Color ParseColor(string? value, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var candidate = value.Trim();
        if (candidate.StartsWith('#')) candidate = candidate[1..];
        if (candidate.Length != 6) return fallback;
        return int.TryParse(candidate, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
            ? Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : fallback;
    }

    private static Color WithAlpha(Color color, double opacity) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), color.R, color.G, color.B);

    private static Pen CreatePen(Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), thickness);
        pen.Freeze();
        return pen;
    }

}
