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
    private string _name = string.Empty;
    private ImageSource? _previewImageSource;

    public string Id { get; init; } = string.Empty;
    public string Name { get => _name; set => Set(ref _name, value); }
    public string Description { get; init; } = string.Empty;
    public CanvasAppearance Appearance { get; init; } = CanvasAppearanceDefaults.Create();
    public bool IsBuiltIn { get; init; }
    public bool IsCustom => !IsBuiltIn;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public ImageSource? PreviewImageSource { get => _previewImageSource; set => Set(ref _previewImageSource, value); }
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
            settings.CanvasAppearanceCustomPresets,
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
    private string _customPresetMessage = string.Empty;
    private string _newPresetName = string.Empty;
    private string _imageDisplayName;
    private ImageSource? _previewImageSource;
    private bool _isAdvancedExpanded;
    private bool _suppressUpdates;

    public CanvasAppearanceEditorViewModel(
        CanvasAppearance? initialAppearance,
        IEnumerable<CanvasAppearancePreset>? initialCustomPresets,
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
            new("none", "无"),
            new("dots", "点阵"),
            new("lines", "方格"),
            new("cross", "十字"),
            new("majorMinor", "主次网格")
        ];
        Presets = new(CanvasAppearancePresets.All.Select(preset => new CanvasAppearancePresetOption
        {
            Id = preset.Id,
            Name = preset.Name,
            Description = preset.Description,
            Appearance = preset.Appearance.Clone(),
            IsBuiltIn = true
        }));
        CustomPresets = new(CanvasAppearanceValidator.NormalizeCustomPresets(initialCustomPresets)
            .Select(preset => new CanvasAppearancePresetOption
            {
                Id = preset.Id,
                Name = preset.Name,
                Description = preset.Description,
                Appearance = preset.Appearance.Clone(),
                IsBuiltIn = false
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
    public ObservableCollection<CanvasAppearancePresetOption> CustomPresets { get; }

    public CanvasAppearance Appearance => CanvasAppearanceValidator.Normalize(_draft);
    public string SelectedPresetId => _selectedPresetId;
    public bool HasCustomPresets => CustomPresets.Count > 0;
    public bool IsAdvancedExpanded { get => _isAdvancedExpanded; set => Set(ref _isAdvancedExpanded, value); }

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
            if (value != "none") _draft.Grid.LastType = value;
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
    public string CustomPresetMessage => _customPresetMessage;
    public bool HasCustomPresetMessage => _customPresetMessage.Length > 0;
    public string NewPresetName
    {
        get => _newPresetName;
        set
        {
            if (!Set(ref _newPresetName, value ?? string.Empty)) return;
            if (_customPresetMessage.Length > 0)
            {
                _customPresetMessage = string.Empty;
                Raise(nameof(CustomPresetMessage));
                Raise(nameof(HasCustomPresetMessage));
            }
        }
    }

    public void ApplyPreset(string id)
    {
        var preset = FindPreset(id);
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

    public void ResetDefault() => ApplyPreset(CanvasAppearanceDefaults.DefaultPresetId);

    public CanvasAppearancePresetOption? SaveCurrentAsCustomPreset()
    {
        if (string.IsNullOrWhiteSpace(NewPresetName))
        {
            SetCustomPresetMessage("请输入预设名称。");
            return null;
        }
        if (CustomPresets.Count >= CanvasAppearanceDefaults.MaximumCustomPresets)
        {
            SetCustomPresetMessage($"最多保存 {CanvasAppearanceDefaults.MaximumCustomPresets} 个自定义预设。");
            return null;
        }

        var option = new CanvasAppearancePresetOption
        {
            Id = $"{CanvasAppearanceValidator.CustomPresetPrefix}{Guid.NewGuid():N}",
            Name = CanvasAppearanceValidator.NormalizePresetName(NewPresetName),
            Description = "自定义预设",
            Appearance = Appearance.Clone(),
            IsBuiltIn = false
        };
        CustomPresets.Add(option);
        _newPresetName = string.Empty;
        SetCustomPresetMessage(string.Empty);
        Raise(nameof(NewPresetName));
        Raise(nameof(HasCustomPresets));
        UpdatePresetSelection(option.Id);
        return option;
    }

    public void RemoveCustomPreset(string id)
    {
        var option = CustomPresets.FirstOrDefault(candidate => candidate.Id == id);
        if (option is null) return;
        CustomPresets.Remove(option);
        if (_selectedPresetId == id) ClearPresetSelection();
        Raise(nameof(HasCustomPresets));
    }

    public List<CanvasAppearancePreset> CommitCustomPresets()
    {
        var presets = new List<CanvasAppearancePreset>();
        foreach (var option in CustomPresets.Take(CanvasAppearanceDefaults.MaximumCustomPresets))
        {
            var name = CanvasAppearanceValidator.NormalizePresetName(option.Name);
            if (!string.Equals(option.Name, name, StringComparison.Ordinal)) option.Name = name;
            presets.Add(new()
            {
                Id = option.Id,
                Name = name,
                Description = "自定义预设",
                IsBuiltIn = false,
                Appearance = CanvasAppearanceValidator.Normalize(option.Appearance)
            });
        }
        return CanvasAppearanceValidator.NormalizeCustomPresets(presets);
    }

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

    private CanvasAppearancePresetOption? FindPreset(string id) =>
        Presets.FirstOrDefault(option => option.Id == id)
        ?? CustomPresets.FirstOrDefault(option => option.Id == id);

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
        var selectedId = id ?? Presets.Concat(CustomPresets)
            .FirstOrDefault(option => CanvasAppearanceValidator.AreEquivalent(option.Appearance, _draft))
            ?.Id
            ?? string.Empty;
        _selectedPresetId = selectedId;
        foreach (var option in Presets.Concat(CustomPresets))
            option.IsSelected = option.Id == selectedId;
        Raise(nameof(SelectedPresetId));
    }

    private void ClearPresetSelection()
    {
        if (_selectedPresetId.Length == 0 && Presets.Concat(CustomPresets).All(option => !option.IsSelected)) return;
        _selectedPresetId = string.Empty;
        foreach (var option in Presets.Concat(CustomPresets))
            option.IsSelected = false;
        Raise(nameof(SelectedPresetId));
    }

    private void SetCustomPresetMessage(string message)
    {
        _customPresetMessage = message;
        Raise(nameof(CustomPresetMessage));
        Raise(nameof(HasCustomPresetMessage));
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
}
