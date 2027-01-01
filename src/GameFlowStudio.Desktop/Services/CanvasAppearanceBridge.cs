using GameFlowStudio.Contracts.Appearance;
using GameFlowStudio.Storage.Appearance;

namespace GameFlowStudio.Desktop.Services;

public sealed record CanvasAppearanceBridgePayload(
    CanvasBackgroundSettings Background,
    CanvasGridSettings Grid,
    string? ImageUrl);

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
        ICanvasBackgroundAssetStore assetStore)
    {
        var prepared = PrepareForEditor(appearance, assetStore);
        var imageUrl = prepared.Background.Type == "image"
            ? $"https://{AssetVirtualHost}/{prepared.Background.Image.AssetId}"
            : null;
        return new(prepared.Background, prepared.Grid, imageUrl);
    }

    public static string? GetActiveAssetId(CanvasAppearance? appearance)
    {
        var normalized = CanvasAppearanceValidator.Normalize(appearance);
        return normalized.Background.Type == "image"
            ? normalized.Background.Image.AssetId
            : null;
    }
}
