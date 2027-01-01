using System.Collections.ObjectModel;
using System.Windows.Media;
using GameFlowStudio.Contracts.Appearance;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Storage.Appearance;

namespace GameFlowStudio.Desktop.ViewModels;

public sealed record CanvasAppearanceChoice(string Value, string Label);

public sealed class CanvasAppearancePresetOption : ObservableObject
{
    private bool _isSelected;

    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public CanvasAppearance Appearance { get; init; } = CanvasAppearanceDefaults.Create();
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
}

public sealed class SettingsWindowViewModel
{
    public SettingsWindowViewModel(
        AppSettings settings,
        ICanvasBackgroundAssetStore assetStore,
        Action<CanvasAppearance>? appearancePreviewChanged)
    {
        Settings = settings;
        CanvasAppearance = new(
            settings.CanvasAppearance,
            assetStore,
            appearancePreviewChanged);
    }

    public AppSettings Settings { get; }
    public CanvasAppearanceEditorViewModel CanvasAppearance { get; }
}

public sealed class CanvasAppearanceEditorViewModel : ObservableObject
{
    private readonly ICanvasBackgroundAssetStore _assetStore;
    private readonly Action<CanvasAppearance>? _appearancePreviewChanged;
    private CanvasAppearance _draft;
    private string _selectedPresetId = string.Empty;
    private string _backgroundColorInput;
    private string _gradientStartColorInput;
    private string _gradientEndColorInput;
    private string _gridColorInput;
    private string _validationMessage = string.Empty;
    private string _imageDisplayName;
    private ImageSource? _previewImageSource;
    private bool _suppressUpdates;

    public CanvasAppearanceEditorViewModel(
        CanvasAppearance? initialAppearance,
        ICanvasBackgroundAssetStore assetStore,
        Action<CanvasAppearance>? appearancePreviewChanged)
    {
        _assetStore = assetStore;
        _appearancePreviewChanged = appearancePreviewChanged;
        _draft = CanvasAppearanceValidator.Normalize(initialAppearance);

        BackgroundTypeOptions =
        [
            new("solid", "纯色"),
            new("gradient", "渐变"),
            new("image", "自定义图片")
        ];
        ImageFitOptions =
        [
            new("cover", "填满"),
            new("contain", "适应"),
            new("tile", "平铺"),
            new("center", "居中")
        ];
        GridTypeOptions =
        [
            new("none", "无网格"),
            new("dots", "点阵网格"),
            new("lines", "方格网格"),
            new("cross", "十字网格"),
            new("majorMinor", "主次网格")
        ];
        Presets = new(CanvasAppearancePresets.All.Select(preset => new CanvasAppearancePresetOption
        {
            Id = preset.Id,
            Name = preset.Name,
            Description = preset.Description,
            Appearance = preset.Appearance.Clone()
        }));

        _backgroundColorInput = _draft.Background.Color;
        _gradientStartColorInput = _draft.Background.Gradient.StartColor;
        _gradientEndColorInput = _draft.Background.Gradient.EndColor;
        _gridColorInput = _draft.Grid.Color;
        _imageDisplayName = _assetStore.Exists(_draft.Background.Image.AssetId)
            ? "已保存的背景图片"
            : "尚未选择图片";
        UpdatePresetSelection();
    }

    public IReadOnlyList<CanvasAppearanceChoice> BackgroundTypeOptions { get; }
    public IReadOnlyList<CanvasAppearanceChoice> ImageFitOptions { get; }
    public IReadOnlyList<CanvasAppearanceChoice> GridTypeOptions { get; }
    public ObservableCollection<CanvasAppearancePresetOption> Presets { get; }

    public CanvasAppearance Appearance => CanvasAppearanceValidator.Normalize(_draft);
    public string SelectedPresetId => _selectedPresetId;
    public string BackgroundType
    {
        get => _draft.Background.Type;
        set
        {
            if (!IsChoice(BackgroundTypeOptions, value) || _draft.Background.Type == value) return;
            _draft.Background.Type = value;
            OnDraftChanged(clearPreset: true, nameof(BackgroundType), nameof(IsSolidBackground), nameof(IsGradientBackground), nameof(IsImageBackground));
        }
    }

    public bool IsSolidBackground => BackgroundType == "solid";
    public bool IsGradientBackground => BackgroundType == "gradient";
    public bool IsImageBackground => BackgroundType == "image";
    public bool IsGridVisible => GridType != "none";

    public string BackgroundColorInput
    {
        get => _backgroundColorInput;
        set => SetHexColorInput(
            ref _backgroundColorInput,
            value,
            nameof(BackgroundColorInput),
            CanvasAppearanceDefaults.BackgroundColor,
            (appearance, color) => appearance.Background.Color = color);
    }

    public string GradientStartColorInput
    {
        get => _gradientStartColorInput;
        set => SetHexColorInput(
            ref _gradientStartColorInput,
            value,
            nameof(GradientStartColorInput),
            CanvasAppearanceDefaults.GradientStartColor,
            (appearance, color) => appearance.Background.Gradient.StartColor = color);
    }

    public string GradientEndColorInput
    {
        get => _gradientEndColorInput;
        set => SetHexColorInput(
            ref _gradientEndColorInput,
            value,
            nameof(GradientEndColorInput),
            CanvasAppearanceDefaults.GradientEndColor,
            (appearance, color) => appearance.Background.Gradient.EndColor = color);
    }

    public string GridColorInput
    {
        get => _gridColorInput;
        set => SetHexColorInput(
            ref _gridColorInput,
            value,
            nameof(GridColorInput),
            CanvasAppearanceDefaults.GridColor,
            (appearance, color) => appearance.Grid.Color = color);
    }

    public double GradientAngle
    {
        get => _draft.Background.Gradient.Angle;
        set
        {
            var normalized = Math.Clamp(value, 0, 360);
            if (Math.Abs(_draft.Background.Gradient.Angle - normalized) < 0.01) return;
            _draft.Background.Gradient.Angle = normalized;
            OnDraftChanged(clearPreset: true, nameof(GradientAngle));
        }
    }

    public string ImageDisplayName => _imageDisplayName;
    public ImageSource? PreviewImageSource => _previewImageSource;
    public string ImageFit
    {
        get => _draft.Background.Image.Fit;
        set
        {
            if (!IsChoice(ImageFitOptions, value) || _draft.Background.Image.Fit == value) return;
            _draft.Background.Image.Fit = value;
            OnDraftChanged(clearPreset: true, nameof(ImageFit));
        }
    }

    public double ImageOpacity
    {
        get => _draft.Background.Image.Opacity;
        set
        {
            var normalized = Math.Clamp(value, 0, 1);
            if (Math.Abs(_draft.Background.Image.Opacity - normalized) < 0.001) return;
            _draft.Background.Image.Opacity = normalized;
            OnDraftChanged(clearPreset: true, nameof(ImageOpacity));
        }
    }

    public string GridType
    {
        get => _draft.Grid.Type;
        set
        {
            if (!IsChoice(GridTypeOptions, value) || _draft.Grid.Type == value) return;
            _draft.Grid.Type = value;
            OnDraftChanged(clearPreset: true, nameof(GridType), nameof(IsGridVisible));
        }
    }

    public double GridOpacity
    {
        get => _draft.Grid.Opacity;
        set
        {
            var normalized = Math.Clamp(value, 0, 1);
            if (Math.Abs(_draft.Grid.Opacity - normalized) < 0.001) return;
            _draft.Grid.Opacity = normalized;
            OnDraftChanged(clearPreset: true, nameof(GridOpacity));
        }
    }

    public double GridGap
    {
        get => _draft.Grid.Gap;
        set
        {
            var normalized = Math.Round(Math.Clamp(value, 8, 160));
            if (Math.Abs(_draft.Grid.Gap - normalized) < 0.01) return;
            _draft.Grid.Gap = normalized;
            OnDraftChanged(clearPreset: true, nameof(GridGap));
        }
    }

    public bool AdaptiveGrid
    {
        get => _draft.Grid.Adaptive;
        set
        {
            if (_draft.Grid.Adaptive == value) return;
            _draft.Grid.Adaptive = value;
            OnDraftChanged(clearPreset: true, nameof(AdaptiveGrid));
        }
    }

    public string ValidationMessage => _validationMessage;
    public bool HasValidationError => _validationMessage.Length > 0;

    public void ApplyPreset(string id)
    {
        var preset = Presets.FirstOrDefault(option => option.Id == id);
        if (preset is null) return;
        _suppressUpdates = true;
        try
        {
            _draft = CanvasAppearanceValidator.Normalize(preset.Appearance);
            RefreshInputsFromDraft();
            UpdatePresetSelection(id);
        }
        finally
        {
            _suppressUpdates = false;
        }
        RaiseAllAppearanceProperties();
        NotifyAppearanceChanged();
    }

    public void ResetDefault() => ApplyPreset("default");

    public void SetImage(string assetId)
    {
        if (!CanvasAppearanceValidator.IsValidAssetId(assetId)) return;
        _draft.Background.Type = "image";
        _draft.Background.Image.AssetId = assetId;
        _imageDisplayName = "已载入本地背景图片";
        OnDraftChanged(
            clearPreset: true,
            nameof(BackgroundType),
            nameof(IsSolidBackground),
            nameof(IsGradientBackground),
            nameof(IsImageBackground),
            nameof(ImageDisplayName));
    }

    public void ClearImage()
    {
        _draft.Background.Image.AssetId = string.Empty;
        if (_draft.Background.Type == "image")
        {
            _draft.Background.Type = CanvasAppearanceDefaults.BackgroundType;
            _draft.Background.Color = CanvasAppearanceDefaults.BackgroundColor;
            _backgroundColorInput = _draft.Background.Color;
            Raise(nameof(BackgroundColorInput));
        }
        _imageDisplayName = "尚未选择图片";
        _previewImageSource = null;
        OnDraftChanged(
            clearPreset: true,
            nameof(BackgroundType),
            nameof(IsSolidBackground),
            nameof(IsGradientBackground),
            nameof(IsImageBackground),
            nameof(ImageDisplayName),
            nameof(PreviewImageSource));
    }

    public void SetPreviewImage(ImageSource? imageSource, string? displayName = null)
    {
        _previewImageSource = imageSource;
        if (!string.IsNullOrWhiteSpace(displayName))
            _imageDisplayName = displayName.Trim();
        else if (imageSource is null)
            _imageDisplayName = "尚未选择图片";
        Raise(nameof(PreviewImageSource));
        Raise(nameof(ImageDisplayName));
    }

    public CanvasAppearance Commit()
    {
        _draft = CanvasAppearanceValidator.Normalize(_draft);
        _suppressUpdates = true;
        try
        {
            RefreshInputsFromDraft();
            UpdatePresetSelection();
        }
        finally
        {
            _suppressUpdates = false;
        }
        _validationMessage = string.Empty;
        Raise(nameof(ValidationMessage));
        Raise(nameof(HasValidationError));
        RaiseAllAppearanceProperties();
        return _draft.Clone();
    }

    private void SetHexColorInput(
        ref string field,
        string value,
        string propertyName,
        string fallback,
        Action<CanvasAppearance, string> apply)
    {
        var next = value ?? string.Empty;
        if (field == next) return;
        field = next;
        Raise(propertyName);
        if (_suppressUpdates) return;

        if (!CanvasAppearanceValidator.IsValidColor(next))
        {
            _validationMessage = "颜色格式应为 #RRGGBB；无效值在保存时会恢复为默认颜色。";
            Raise(nameof(ValidationMessage));
            Raise(nameof(HasValidationError));
            apply(_draft, fallback);
            OnDraftChanged(clearPreset: true);
            return;
        }

        _validationMessage = string.Empty;
        Raise(nameof(ValidationMessage));
        Raise(nameof(HasValidationError));
        apply(_draft, CanvasAppearanceValidator.NormalizeColor(next, CanvasAppearanceDefaults.BackgroundColor));
        OnDraftChanged(clearPreset: true);
    }

    private void OnDraftChanged(bool clearPreset, params string[] propertyNames)
    {
        if (clearPreset) ClearPresetSelection();
        foreach (var name in propertyNames) Raise(name);
        Raise(nameof(Appearance));
        NotifyAppearanceChanged();
    }

    private void NotifyAppearanceChanged()
    {
        if (_suppressUpdates) return;
        _appearancePreviewChanged?.Invoke(CanvasAppearanceValidator.Normalize(_draft));
    }

    private void RefreshInputsFromDraft()
    {
        _backgroundColorInput = _draft.Background.Color;
        _gradientStartColorInput = _draft.Background.Gradient.StartColor;
        _gradientEndColorInput = _draft.Background.Gradient.EndColor;
        _gridColorInput = _draft.Grid.Color;
        _validationMessage = string.Empty;
        Raise(nameof(BackgroundColorInput));
        Raise(nameof(GradientStartColorInput));
        Raise(nameof(GradientEndColorInput));
        Raise(nameof(GridColorInput));
        Raise(nameof(ValidationMessage));
        Raise(nameof(HasValidationError));
    }

    private void UpdatePresetSelection(string? id = null)
    {
        var selectedId = id ?? Presets
            .FirstOrDefault(option => AreEqual(option.Appearance, _draft))
            ?.Id
            ?? string.Empty;
        _selectedPresetId = selectedId;
        foreach (var option in Presets)
            option.IsSelected = option.Id == selectedId;
        Raise(nameof(SelectedPresetId));
    }

    private void ClearPresetSelection()
    {
        if (_selectedPresetId.Length == 0 && Presets.All(option => !option.IsSelected)) return;
        _selectedPresetId = string.Empty;
        foreach (var option in Presets)
            option.IsSelected = false;
        Raise(nameof(SelectedPresetId));
    }

    private void RaiseAllAppearanceProperties()
    {
        Raise(nameof(Appearance));
        Raise(nameof(BackgroundType));
        Raise(nameof(IsSolidBackground));
        Raise(nameof(IsGradientBackground));
        Raise(nameof(IsImageBackground));
        Raise(nameof(GradientAngle));
        Raise(nameof(ImageDisplayName));
        Raise(nameof(ImageFit));
        Raise(nameof(ImageOpacity));
        Raise(nameof(GridType));
        Raise(nameof(IsGridVisible));
        Raise(nameof(GridOpacity));
        Raise(nameof(GridGap));
        Raise(nameof(AdaptiveGrid));
    }

    private static bool IsChoice(IEnumerable<CanvasAppearanceChoice> choices, string value) =>
        choices.Any(choice => string.Equals(choice.Value, value, StringComparison.Ordinal));

    private static bool AreEqual(CanvasAppearance left, CanvasAppearance right) =>
        left.Background.Type == right.Background.Type
        && left.Background.Color == right.Background.Color
        && left.Background.Gradient.StartColor == right.Background.Gradient.StartColor
        && left.Background.Gradient.EndColor == right.Background.Gradient.EndColor
        && Math.Abs(left.Background.Gradient.Angle - right.Background.Gradient.Angle) < 0.01
        && left.Background.Image.AssetId == right.Background.Image.AssetId
        && left.Background.Image.Fit == right.Background.Image.Fit
        && Math.Abs(left.Background.Image.Opacity - right.Background.Image.Opacity) < 0.001
        && left.Grid.Type == right.Grid.Type
        && left.Grid.Color == right.Grid.Color
        && Math.Abs(left.Grid.Opacity - right.Grid.Opacity) < 0.001
        && Math.Abs(left.Grid.Gap - right.Grid.Gap) < 0.01
        && left.Grid.Adaptive == right.Grid.Adaptive;
}
