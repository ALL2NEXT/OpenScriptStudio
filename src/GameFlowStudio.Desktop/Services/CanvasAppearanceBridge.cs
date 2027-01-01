using GameFlowStudio.Contracts.Appearance;
using GameFlowStudio.Storage.Appearance;

namespace GameFlowStudio.Desktop.Services;

public sealed record CanvasAppearanceBridgePayload(
    CanvasBackgroundSettings Background,
    CanvasGridSettings Grid,
    string? ImageUrl,
    IReadOnlyList<CanvasAppearancePreset> Presets,
    IReadOnlyList<CanvasAppearancePreset> CustomPresets,
    IReadOnlyDictionary<string, string> ImageUrls,
    string? ActivePresetId,
    bool GridVisible,
    bool DarkBackground,
    bool ComplexBackground);

public static class CanvasAppearanceBridge
{
    public const string AssetVirtualHost = "canvas-assets.gameflow";

    public static CanvasAppearance PrepareForEditor(
        CanvasAppearance? appearance,
        ICanvasBackgroundAssetStore assetStore)
    {
        var normalized = CanvasAppearanceValidator.Normalize(appearance);
        if (normalized.Background.Type == "image"
            && !assetStore.Exists(normalized.Background.Image.AssetId))
        {
            normalized.Background = CanvasAppearanceDefaults.Create().Background;
        }
        return normalized;
    }

    public static CanvasAppearanceBridgePayload CreatePayload(
        CanvasAppearance? appearance,
        IEnumerable<CanvasAppearancePreset?>? customPresets,
        ICanvasBackgroundAssetStore assetStore)
    {
        var prepared = PrepareForEditor(appearance, assetStore);
        var normalizedCustomPresets = CanvasAppearanceValidator.NormalizeCustomPresets(customPresets);
        var imageUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        AddImageUrl(imageUrls, prepared, assetStore);
        foreach (var preset in normalizedCustomPresets)
            AddImageUrl(imageUrls, preset.Appearance, assetStore);

        var imageUrl = prepared.Background.Type == "image"
            ? $"https://{AssetVirtualHost}/{prepared.Background.Image.AssetId}"
            : null;
        var activePresetId = CanvasAppearanceValidator.FindMatchingPresetId(prepared, normalizedCustomPresets);

        return new(
            prepared.Background,
            prepared.Grid,
            imageUrl,
            CanvasAppearancePresets.All,
            normalizedCustomPresets,
            imageUrls,
            activePresetId,
            prepared.Grid.Type != "none",
            CanvasAppearanceValidator.IsDarkBackground(prepared),
            CanvasAppearanceValidator.IsComplexBackground(prepared));
    }

    public static IReadOnlyList<string> GetReferencedAssetIds(
        CanvasAppearance? appearance,
        IEnumerable<CanvasAppearancePreset?>? customPresets) =>
        CanvasAppearanceValidator.GetReferencedAssetIds(appearance, customPresets);

    private static void AddImageUrl(
        IDictionary<string, string> imageUrls,
        CanvasAppearance appearance,
        ICanvasBackgroundAssetStore assetStore)
    {
        var background = appearance.Background;
        if (background.Type != "image" || !assetStore.Exists(background.Image.AssetId)) return;
        imageUrls[background.Image.AssetId] =
            $"https://{AssetVirtualHost}/{background.Image.AssetId}";
    }
}
