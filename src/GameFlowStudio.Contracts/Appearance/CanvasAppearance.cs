using System.Text.Json.Serialization;

namespace GameFlowStudio.Contracts.Appearance;

public sealed class CanvasAppearance
{
    public CanvasBackgroundSettings Background { get; set; } = new();
    public CanvasGridSettings Grid { get; set; } = new();

    public CanvasAppearance Clone() => new()
    {
        Background = Background.Clone(),
        Grid = Grid.Clone()
    };
}

public sealed class CanvasBackgroundSettings
{
    public string Type { get; set; } = CanvasAppearanceDefaults.BackgroundType;
    public string Color { get; set; } = CanvasAppearanceDefaults.BackgroundColor;
    public CanvasGradientSettings Gradient { get; set; } = new();
    public CanvasImageSettings Image { get; set; } = new();

    public CanvasBackgroundSettings Clone() => new()
    {
        Type = Type,
        Color = Color,
        Gradient = Gradient.Clone(),
        Image = Image.Clone()
    };
}

public sealed class CanvasGradientSettings
{
    public string StartColor { get; set; } = CanvasAppearanceDefaults.GradientStartColor;
    public string EndColor { get; set; } = CanvasAppearanceDefaults.GradientEndColor;
    public double Angle { get; set; } = CanvasAppearanceDefaults.GradientAngle;

    public CanvasGradientSettings Clone() => new()
    {
        StartColor = StartColor,
        EndColor = EndColor,
        Angle = Angle
    };
}

public sealed class CanvasImageSettings
{
    public string AssetId { get; set; } = string.Empty;
    public string Fit { get; set; } = CanvasAppearanceDefaults.ImageFit;
    public double Opacity { get; set; } = CanvasAppearanceDefaults.ImageOpacity;

    public CanvasImageSettings Clone() => new()
    {
        AssetId = AssetId,
        Fit = Fit,
        Opacity = Opacity
    };
}

public sealed class CanvasGridSettings
{
    public string Type { get; set; } = CanvasAppearanceDefaults.GridType;
    public string Color { get; set; } = CanvasAppearanceDefaults.GridColor;
    public double Opacity { get; set; } = CanvasAppearanceDefaults.GridOpacity;
    public double Gap { get; set; } = CanvasAppearanceDefaults.GridGap;
    public bool Adaptive { get; set; } = CanvasAppearanceDefaults.GridAdaptive;

    public CanvasGridSettings Clone() => new()
    {
        Type = Type,
        Color = Color,
        Opacity = Opacity,
        Gap = Gap,
        Adaptive = Adaptive
    };
}

public sealed class CanvasAppearancePreset
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public CanvasAppearance Appearance { get; init; } = CanvasAppearanceDefaults.Create();

    [JsonIgnore]
    public string Description { get; init; } = string.Empty;
}

public static class CanvasAppearanceDefaults
{
    public const string BackgroundType = "solid";
    public const string BackgroundColor = "#FFFFFF";
    public const string GradientStartColor = "#F7FAFC";
    public const string GradientEndColor = "#DCE7F2";
    public const double GradientAngle = 135;
    public const string ImageFit = "cover";
    public const double ImageOpacity = 1;
    public const string GridType = "dots";
    public const string GridColor = "#CFD9E3";
    public const double GridOpacity = 0.55;
    public const double GridGap = 22;
    public const bool GridAdaptive = false;

    public static CanvasAppearance Create() => new()
    {
        Background = new()
        {
            Type = BackgroundType,
            Color = BackgroundColor,
            Gradient = new()
            {
                StartColor = GradientStartColor,
                EndColor = GradientEndColor,
                Angle = GradientAngle
            },
            Image = new()
            {
                AssetId = string.Empty,
                Fit = ImageFit,
                Opacity = ImageOpacity
            }
        },
        Grid = new()
        {
            Type = GridType,
            Color = GridColor,
            Opacity = GridOpacity,
            Gap = GridGap,
            Adaptive = GridAdaptive
        }
    };
}

public static class CanvasAppearancePresets
{
    public static IReadOnlyList<CanvasAppearancePreset> All { get; } =
    [
        Create("default", "默认", CanvasAppearanceDefaults.BackgroundColor, "dots", CanvasAppearanceDefaults.GridColor,
            CanvasAppearanceDefaults.GridOpacity, CanvasAppearanceDefaults.GridGap, CanvasAppearanceDefaults.GridAdaptive, "应用默认的经典点阵画布"),
        Create("classic-dots", "经典点阵", CanvasAppearanceDefaults.BackgroundColor, "dots", CanvasAppearanceDefaults.GridColor,
            CanvasAppearanceDefaults.GridOpacity, CanvasAppearanceDefaults.GridGap, CanvasAppearanceDefaults.GridAdaptive, "简洁、低干扰的默认画布"),
        Create("light-gray-dots", "浅灰点阵", "#F8F9FB", "dots", "#B6BEC9", 0.7, 24, true, "柔和的中性灰画布"),
        Create("engineering-grid", "工程方格", "#F5F6F8", "majorMinor", "#CDD3DA", 0.78, 24, true, "主次分明的精细网格"),
        Create("dark-blueprint", "深色蓝图", "#192532", "majorMinor", "#354A60", 0.86, 28, true, "低亮度工程蓝图"),
        Create("dark-dots", "深色点阵", "#24262B", "dots", "#51555F", 0.78, 24, true, "克制的深色点阵"),
        Create("warm-paper", "暖色纸张", "#EAE6DD", "dots", "#C4BAA9", 0.66, 24, true, "温润的纸张质感"),
        Create("minimal-solid", "纯色极简", "#F0F2F5", "none", CanvasAppearanceDefaults.GridColor,
            CanvasAppearanceDefaults.GridOpacity, CanvasAppearanceDefaults.GridGap, false, "专注内容的纯净底色")
    ];

    private static CanvasAppearancePreset Create(
        string id,
        string name,
        string backgroundColor,
        string gridType,
        string gridColor,
        double gridOpacity,
        double gridGap,
        bool adaptive,
        string description)
    {
        var appearance = CanvasAppearanceDefaults.Create();
        appearance.Background.Type = CanvasAppearanceDefaults.BackgroundType;
        appearance.Background.Color = backgroundColor;
        appearance.Grid.Type = gridType;
        appearance.Grid.Color = gridColor;
        appearance.Grid.Opacity = gridOpacity;
        appearance.Grid.Gap = gridGap;
        appearance.Grid.Adaptive = adaptive;
        return new()
        {
            Id = id,
            Name = name,
            Appearance = appearance,
            Description = description
        };
    }
}

public static class CanvasAppearanceValidator
{
    private static readonly HashSet<string> BackgroundTypes = new(StringComparer.Ordinal)
    {
        "solid", "gradient", "image"
    };

    private static readonly HashSet<string> ImageFits = new(StringComparer.Ordinal)
    {
        "cover", "contain", "tile", "center"
    };

    private static readonly HashSet<string> GridTypes = new(StringComparer.Ordinal)
    {
        "none", "dots", "lines", "cross", "majorMinor"
    };

    public static CanvasAppearance Normalize(CanvasAppearance? appearance)
    {
        var defaults = CanvasAppearanceDefaults.Create();
        if (appearance is null) return defaults;

        var background = appearance.Background ?? defaults.Background;
        var gradient = background.Gradient ?? defaults.Background.Gradient;
        var image = background.Image ?? defaults.Background.Image;
        var grid = appearance.Grid ?? defaults.Grid;

        var backgroundType = NormalizeChoice(background.Type, BackgroundTypes, defaults.Background.Type);
        var imageAssetId = IsValidAssetId(image.AssetId) ? image.AssetId.Trim() : string.Empty;
        var backgroundColor = NormalizeColor(background.Color, defaults.Background.Color);
        if (backgroundType == "image" && imageAssetId.Length == 0)
        {
            backgroundType = defaults.Background.Type;
            backgroundColor = defaults.Background.Color;
        }

        return new()
        {
            Background = new()
            {
                Type = backgroundType,
                Color = backgroundColor,
                Gradient = new()
                {
                    StartColor = NormalizeColor(gradient.StartColor, defaults.Background.Gradient.StartColor),
                    EndColor = NormalizeColor(gradient.EndColor, defaults.Background.Gradient.EndColor),
                    Angle = NormalizeAngle(gradient.Angle, defaults.Background.Gradient.Angle)
                },
                Image = new()
                {
                    AssetId = imageAssetId,
                    Fit = NormalizeChoice(image.Fit, ImageFits, defaults.Background.Image.Fit),
                    Opacity = ClampFinite(image.Opacity, 0, 1, defaults.Background.Image.Opacity)
                }
            },
            Grid = new()
            {
                Type = NormalizeChoice(grid.Type, GridTypes, defaults.Grid.Type),
                Color = NormalizeColor(grid.Color, defaults.Grid.Color),
                Opacity = ClampFinite(grid.Opacity, 0, 1, defaults.Grid.Opacity),
                Gap = ClampFinite(grid.Gap, 8, 160, defaults.Grid.Gap),
                Adaptive = grid.Adaptive
            }
        };
    }

    public static string NormalizeColor(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var candidate = value.Trim();
        if (!candidate.StartsWith('#')) candidate = $"#{candidate}";
        if (candidate.Length != 7) return fallback;
        for (var index = 1; index < candidate.Length; index++)
        {
            if (!Uri.IsHexDigit(candidate[index])) return fallback;
        }
        return candidate.ToUpperInvariant();
    }

    public static bool IsValidColor(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Trim().Length == 7
        && value.Trim().StartsWith('#')
        && NormalizeColor(value, string.Empty) != string.Empty;

    public static bool IsValidAssetId(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 96
        && char.IsAsciiLetterOrDigit(value[0])
        && !value.Contains("..", StringComparison.Ordinal)
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character)
            || character is '.' or '_' or '-');

    public static double AdaptiveGridMultiplier(double gap, double zoom, bool adaptive)
    {
        if (!adaptive || !double.IsFinite(gap) || gap <= 0 || !double.IsFinite(zoom) || zoom <= 0) return 1;
        const double minimumScreenGap = 16;
        var multiplier = 1d;
        while (gap * zoom * multiplier < minimumScreenGap && multiplier < 64) multiplier *= 2;
        return multiplier;
    }

    private static string NormalizeChoice(string? value, HashSet<string> choices, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var candidate = value.Trim();
        foreach (var choice in choices)
        {
            if (string.Equals(choice, candidate, StringComparison.OrdinalIgnoreCase))
                return choice;
        }
        return fallback;
    }

    private static double NormalizeAngle(double value, double fallback)
    {
        if (!double.IsFinite(value)) return fallback;
        var normalized = value % 360;
        if (normalized < 0) normalized += 360;
        return Math.Round(normalized, 2);
    }

    private static double ClampFinite(double value, double minimum, double maximum, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : fallback;
}
