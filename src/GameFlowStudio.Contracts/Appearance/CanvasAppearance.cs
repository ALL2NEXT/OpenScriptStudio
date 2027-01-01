using System.Text.Json.Serialization;

namespace GameFlowStudio.Contracts.Appearance;

public sealed class CanvasAppearance
{
    public CanvasBackgroundSettings Background { get; set; } = new();
    public CanvasGridSettings Grid { get; set; } = new();

    public CanvasAppearance Clone() => new()
    {
        Background = Background?.Clone() ?? new(),
        Grid = Grid?.Clone() ?? new()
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
        Gradient = Gradient?.Clone() ?? new(),
        Image = Image?.Clone() ?? new()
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
    public string LastType { get; set; } = CanvasAppearanceDefaults.GridLastType;
    public string Color { get; set; } = CanvasAppearanceDefaults.GridColor;
    public double Opacity { get; set; } = CanvasAppearanceDefaults.GridOpacity;
    public double Gap { get; set; } = CanvasAppearanceDefaults.GridGap;
    public bool Adaptive { get; set; } = CanvasAppearanceDefaults.GridAdaptive;

    public CanvasGridSettings Clone() => new()
    {
        Type = Type,
        LastType = LastType,
        Color = Color,
        Opacity = Opacity,
        Gap = Gap,
        Adaptive = Adaptive
    };
}

public sealed class CanvasAppearancePreset
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public CanvasAppearance Appearance { get; set; } = CanvasAppearanceDefaults.Create();

    public string Description { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsBuiltIn { get; set; }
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
    public const string GridLastType = "dots";
    public const string GridColor = "#CFD9E3";
    public const double GridOpacity = 0.55;
    public const double GridGap = 22;
    public const bool GridAdaptive = false;
    public const int MajorGridMultiplier = 5;
    public const double MinimumGridScreenGap = 16;
    public const double DarkBackgroundLuminanceThreshold = 0.32;
    public const int MaximumCustomPresets = 32;
    public const int MaximumPresetNameLength = 40;
    public const string DefaultPresetId = "classic";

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
            LastType = GridLastType,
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
        Create("classic", "经典", "简洁、低干扰的默认点阵画布", "#FFFFFF", "dots", "#CFD9E3", 0.55, 22, false),
        Create("light-gray", "浅灰", "柔和的中性灰画布", "#F8F9FB", "dots", "#B6BEC9", 0.7, 24, true),
        Create("engineering", "工程", "主次分明的精细网格", "#F5F6F8", "majorMinor", "#CDD3DA", 0.78, 24, true),
        Create("blueprint", "蓝图", "低亮度工程蓝图", "#192532", "majorMinor", "#354A60", 0.86, 28, true),
        Create("night", "暗夜", "克制的深色点阵", "#24262B", "dots", "#51555F", 0.78, 24, true),
        Create("warm-paper", "暖纸", "温润的纸张质感", "#EAE6DD", "dots", "#C4BAA9", 0.66, 24, true)
    ];

    public static CanvasAppearancePreset? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return All.FirstOrDefault(preset => string.Equals(preset.Id, id, StringComparison.Ordinal));
    }

    private static CanvasAppearancePreset Create(
        string id,
        string name,
        string description,
        string backgroundColor,
        string gridType,
        string gridColor,
        double gridOpacity,
        double gridGap,
        bool adaptive)
    {
        var appearance = CanvasAppearanceDefaults.Create();
        appearance.Background.Type = CanvasAppearanceDefaults.BackgroundType;
        appearance.Background.Color = backgroundColor;
        appearance.Grid.Type = gridType;
        appearance.Grid.LastType = gridType;
        appearance.Grid.Color = gridColor;
        appearance.Grid.Opacity = gridOpacity;
        appearance.Grid.Gap = gridGap;
        appearance.Grid.Adaptive = adaptive;
        return new()
        {
            Id = id,
            Name = name,
            Appearance = appearance,
            Description = description,
            IsBuiltIn = true
        };
    }
}

public static class CanvasAppearanceValidator
{
    public const string CustomPresetPrefix = "custom-";

    private static readonly HashSet<string> BackgroundTypes = new(StringComparer.Ordinal)
    {
        "solid", "gradient", "image"
    };

    private static readonly HashSet<string> ImageFits = new(StringComparer.Ordinal)
    {
        "cover", "contain", "tile", "center"
    };

    private static readonly HashSet<string> VisibleGridTypes = new(StringComparer.Ordinal)
    {
        "dots", "lines", "cross", "majorMinor"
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

        var gridType = NormalizeChoice(grid.Type, GridTypes, defaults.Grid.Type);
        var lastGridType = NormalizeChoice(grid.LastType, VisibleGridTypes, defaults.Grid.LastType);
        if (gridType != "none") lastGridType = gridType;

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
                Type = gridType,
                LastType = lastGridType,
                Color = NormalizeColor(grid.Color, defaults.Grid.Color),
                Opacity = ClampFinite(grid.Opacity, 0, 1, defaults.Grid.Opacity),
                Gap = ClampFinite(grid.Gap, 8, 160, defaults.Grid.Gap),
                Adaptive = grid.Adaptive
            }
        };
    }

    public static List<CanvasAppearancePreset> NormalizeCustomPresets(
        IEnumerable<CanvasAppearancePreset?>? presets)
    {
        var normalized = new List<CanvasAppearancePreset>();
        if (presets is null) return normalized;

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var preset in presets)
        {
            if (preset is null || normalized.Count >= CanvasAppearanceDefaults.MaximumCustomPresets) break;
            var id = preset.Id?.Trim() ?? string.Empty;
            if (!IsValidCustomPresetId(id) || !ids.Add(id)) continue;

            normalized.Add(new()
            {
                Id = id,
                Name = NormalizePresetName(preset.Name),
                Appearance = Normalize(preset.Appearance),
                Description = "自定义预设",
                IsBuiltIn = false
            });
        }
        return normalized;
    }

    public static CanvasAppearance SetGridVisible(CanvasAppearance? appearance, bool visible)
    {
        var normalized = Normalize(appearance);
        if (visible)
        {
            if (normalized.Grid.Type == "none")
                normalized.Grid.Type = NormalizeChoice(normalized.Grid.LastType, VisibleGridTypes, CanvasAppearanceDefaults.GridType);
            normalized.Grid.LastType = normalized.Grid.Type;
        }
        else if (normalized.Grid.Type != "none")
        {
            normalized.Grid.LastType = normalized.Grid.Type;
            normalized.Grid.Type = "none";
        }
        return normalized;
    }

    public static string? FindMatchingPresetId(
        CanvasAppearance? appearance,
        IEnumerable<CanvasAppearancePreset?>? customPresets = null)
    {
        var normalized = Normalize(appearance);
        foreach (var preset in CanvasAppearancePresets.All)
        {
            if (AreEquivalent(normalized, preset.Appearance)) return preset.Id;
        }
        if (customPresets is not null)
        {
            foreach (var preset in customPresets)
            {
                if (preset is null || !IsValidCustomPresetId(preset.Id)) continue;
                if (AreEquivalent(normalized, preset.Appearance)) return preset.Id;
            }
        }
        return null;
    }

    public static IReadOnlyList<string> GetReferencedAssetIds(
        CanvasAppearance? appearance,
        IEnumerable<CanvasAppearancePreset?>? customPresets = null)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddAssetId(ids, appearance);
        if (customPresets is not null)
        {
            foreach (var preset in customPresets)
                AddAssetId(ids, preset?.Appearance);
        }
        return ids.ToArray();
    }

    public static bool IsDarkBackground(CanvasAppearance? appearance)
    {
        var background = Normalize(appearance).Background;
        if (background.Type == "gradient")
        {
            var start = ParseRgb(background.Gradient.StartColor);
            var end = ParseRgb(background.Gradient.EndColor);
            return RelativeLuminance(
                (start.Red + end.Red) / 2,
                (start.Green + end.Green) / 2,
                (start.Blue + end.Blue) / 2) < CanvasAppearanceDefaults.DarkBackgroundLuminanceThreshold;
        }
        var color = ParseRgb(background.Color);
        return RelativeLuminance(color.Red, color.Green, color.Blue)
            < CanvasAppearanceDefaults.DarkBackgroundLuminanceThreshold;
    }

    public static bool IsComplexBackground(CanvasAppearance? appearance) =>
        Normalize(appearance).Background.Type is "gradient" or "image";

    public static bool AreEquivalent(CanvasAppearance? left, CanvasAppearance? right)
    {
        var first = Normalize(left);
        var second = Normalize(right);
        return first.Background.Type == second.Background.Type
            && first.Background.Color == second.Background.Color
            && first.Background.Gradient.StartColor == second.Background.Gradient.StartColor
            && first.Background.Gradient.EndColor == second.Background.Gradient.EndColor
            && Math.Abs(first.Background.Gradient.Angle - second.Background.Gradient.Angle) < 0.01
            && first.Background.Image.AssetId == second.Background.Image.AssetId
            && first.Background.Image.Fit == second.Background.Image.Fit
            && Math.Abs(first.Background.Image.Opacity - second.Background.Image.Opacity) < 0.001
            && first.Grid.Type == second.Grid.Type
            && first.Grid.Color == second.Grid.Color
            && Math.Abs(first.Grid.Opacity - second.Grid.Opacity) < 0.001
            && Math.Abs(first.Grid.Gap - second.Grid.Gap) < 0.01
            && first.Grid.Adaptive == second.Grid.Adaptive;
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

    public static bool IsValidCustomPresetId(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.StartsWith(CustomPresetPrefix, StringComparison.Ordinal)
        && value.Length <= 72
        && value[CustomPresetPrefix.Length..].All(character =>
            char.IsAsciiLetterOrDigit(character) || character == '-');

    public static string NormalizePresetName(string? value)
    {
        var name = value?.Trim() ?? string.Empty;
        if (name.Length == 0) return "未命名预设";
        return name.Length <= CanvasAppearanceDefaults.MaximumPresetNameLength
            ? name
            : name[..CanvasAppearanceDefaults.MaximumPresetNameLength];
    }

    public static double AdaptiveGridMultiplier(double gap, double zoom, bool adaptive)
    {
        if (!adaptive || !double.IsFinite(gap) || gap <= 0 || !double.IsFinite(zoom) || zoom <= 0) return 1;
        var multiplier = 1d;
        while (gap * zoom * multiplier < CanvasAppearanceDefaults.MinimumGridScreenGap && multiplier < 64)
            multiplier *= 2;
        return multiplier;
    }

    private static void AddAssetId(HashSet<string> ids, CanvasAppearance? appearance)
    {
        if (appearance?.Background?.Type != "image") return;
        var assetId = appearance.Background.Image?.AssetId;
        if (IsValidAssetId(assetId)) ids.Add(assetId!);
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

    private static (double Red, double Green, double Blue) ParseRgb(string? value)
    {
        var normalized = NormalizeColor(value, CanvasAppearanceDefaults.BackgroundColor);
        return (
            Convert.ToByte(normalized.Substring(1, 2), 16) / 255d,
            Convert.ToByte(normalized.Substring(3, 2), 16) / 255d,
            Convert.ToByte(normalized.Substring(5, 2), 16) / 255d);
    }

    private static double RelativeLuminance(double red, double green, double blue)
    {
        static double Linear(double channel) =>
            channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(red) + 0.7152 * Linear(green) + 0.0722 * Linear(blue);
    }
}
