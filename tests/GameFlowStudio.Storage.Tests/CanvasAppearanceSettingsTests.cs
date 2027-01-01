using System.Text.Json;
using GameFlowStudio.Contracts.Appearance;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Storage.Appearance;
using GameFlowStudio.Storage.Settings;

namespace GameFlowStudio.Storage.Tests;

public sealed class CanvasAppearanceSettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"GameFlowStudio.CanvasAppearance.Tests.{Guid.NewGuid():N}");

    [Fact]
    public async Task LegacySettingsWithoutCanvasAppearanceLoadClassicDotsDefaults()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        await File.WriteAllTextAsync(path, """
            {
              "windowWidth": 1280,
              "windowHeight": 800,
              "defaultProjectDirectory": "legacy-projects"
            }
            """);

        var loaded = await new SettingsStorageService(path).LoadAsync(CancellationToken.None);

        Assert.Equal(1280, loaded.WindowWidth);
        Assert.Equal("legacy-projects", loaded.DefaultProjectDirectory);
        Assert.Equal("solid", loaded.CanvasAppearance.Background.Type);
        Assert.Equal("#FFFFFF", loaded.CanvasAppearance.Background.Color);
        Assert.Equal("dots", loaded.CanvasAppearance.Grid.Type);
        Assert.Equal("dots", loaded.CanvasAppearance.Grid.LastType);
        Assert.Equal("#CFD9E3", loaded.CanvasAppearance.Grid.Color);
        Assert.Equal(22, loaded.CanvasAppearance.Grid.Gap);
        Assert.Equal(0.55, loaded.CanvasAppearance.Grid.Opacity);
        Assert.False(loaded.CanvasAppearance.Grid.Adaptive);
        Assert.Empty(loaded.CanvasAppearanceCustomPresets);
    }

    [Fact]
    public void BuiltInPresetsMatchSharedCrossEndContract()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "canvas-appearance-contract.json")));
        var root = document.RootElement;
        var rules = root.GetProperty("rules");
        var defaults = root.GetProperty("defaults");

        Assert.Equal(CanvasAppearanceDefaults.MajorGridMultiplier, rules.GetProperty("majorGridMultiplier").GetInt32());
        Assert.Equal(CanvasAppearanceDefaults.MinimumGridScreenGap, rules.GetProperty("minimumGridScreenGap").GetDouble());
        Assert.Equal(CanvasAppearanceDefaults.DarkBackgroundLuminanceThreshold, rules.GetProperty("darkBackgroundLuminanceThreshold").GetDouble());
        Assert.Equal(CanvasAppearanceDefaults.MaximumCustomPresets, rules.GetProperty("maximumCustomPresets").GetInt32());
        Assert.Equal(CanvasAppearanceDefaults.MaximumPresetNameLength, rules.GetProperty("maximumPresetNameLength").GetInt32());
        Assert.Equal(CanvasAppearanceDefaults.BackgroundColor, defaults.GetProperty("background").GetProperty("color").GetString());
        Assert.Equal(CanvasAppearanceDefaults.GridLastType, defaults.GetProperty("grid").GetProperty("lastType").GetString());

        var expectedPresets = root.GetProperty("presets").EnumerateArray().ToArray();
        Assert.Equal(expectedPresets.Length, CanvasAppearancePresets.All.Count);
        for (var index = 0; index < expectedPresets.Length; index++)
        {
            var expected = expectedPresets[index];
            var actual = CanvasAppearancePresets.All[index];
            Assert.Equal(expected.GetProperty("id").GetString(), actual.Id);
            Assert.Equal(expected.GetProperty("name").GetString(), actual.Name);
            Assert.Equal(expected.GetProperty("backgroundColor").GetString(), actual.Appearance.Background.Color);
            Assert.Equal(expected.GetProperty("gridType").GetString(), actual.Appearance.Grid.Type);
            Assert.Equal(expected.GetProperty("gridColor").GetString(), actual.Appearance.Grid.Color);
            Assert.Equal(expected.GetProperty("gridOpacity").GetDouble(), actual.Appearance.Grid.Opacity);
            Assert.Equal(expected.GetProperty("gridGap").GetDouble(), actual.Appearance.Grid.Gap);
            Assert.Equal(expected.GetProperty("adaptive").GetBoolean(), actual.Appearance.Grid.Adaptive);
            Assert.Equal(actual.Appearance.Grid.Type, actual.Appearance.Grid.LastType);
        }
        Assert.DoesNotContain(CanvasAppearancePresets.All, preset => preset.Id is "default" or "minimal-solid");
    }

    [Fact]
    public async Task CanvasAppearanceRoundTripsThroughGlobalSettings()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        var storage = new SettingsStorageService(path);
        var settings = new AppSettings();
        settings.CanvasAppearance = new()
        {
            Background = new()
            {
                Type = "gradient",
                Color = "#102030",
                Gradient = new() { StartColor = "#112233", EndColor = "#AABBCC", Angle = 225 },
                Image = new() { AssetId = "canvas-0123456789abcdef0123456789abcdef.png", Fit = "contain", Opacity = 0.65 }
            },
            Grid = new()
            {
                Type = "majorMinor",
                Color = "#445566",
                Opacity = 0.72,
                Gap = 36,
                Adaptive = true
            }
        };

        await storage.SaveAsync(settings, CancellationToken.None);
        var loaded = await storage.LoadAsync(CancellationToken.None);

        Assert.Equal("gradient", loaded.CanvasAppearance.Background.Type);
        Assert.Equal("#AABBCC", loaded.CanvasAppearance.Background.Gradient.EndColor);
        Assert.Equal(225, loaded.CanvasAppearance.Background.Gradient.Angle);
        Assert.Equal("contain", loaded.CanvasAppearance.Background.Image.Fit);
        Assert.Equal(0.65, loaded.CanvasAppearance.Background.Image.Opacity);
        Assert.Equal("majorMinor", loaded.CanvasAppearance.Grid.Type);
        Assert.Equal(36, loaded.CanvasAppearance.Grid.Gap);
        Assert.True(loaded.CanvasAppearance.Grid.Adaptive);
    }

    [Fact]
    public async Task CustomPresetsRoundTripWithoutBeingOverwrittenByBuiltInPresetChanges()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        var storage = new SettingsStorageService(path);
        var settings = new AppSettings
        {
            CanvasAppearanceCustomPresets =
            [
                new()
                {
                    Id = "custom-team",
                    Name = "  团队画布  ",
                    Appearance = new()
                    {
                        Background = new() { Type = "gradient", Color = "#123456" },
                        Grid = new() { Type = "lines", Color = "#AABBCC", Opacity = 0.6, Gap = 32, Adaptive = true }
                    }
                },
                new()
                {
                    Id = "classic",
                    Name = "与内置冲突",
                    Appearance = CanvasAppearanceDefaults.Create()
                }
            ]
        };

        await storage.SaveAsync(settings, CancellationToken.None);
        var loaded = await storage.LoadAsync(CancellationToken.None);

        var preset = Assert.Single(loaded.CanvasAppearanceCustomPresets);
        Assert.Equal("custom-team", preset.Id);
        Assert.Equal("团队画布", preset.Name);
        Assert.Equal("gradient", preset.Appearance.Background.Type);
        Assert.Equal("lines", preset.Appearance.Grid.Type);
        Assert.Equal("lines", preset.Appearance.Grid.LastType);
        Assert.Equal(32, preset.Appearance.Grid.Gap);
    }

    [Fact]
    public void GridVisibilityPreservesLastVisibleTypeAndCustomAssetReferences()
    {
        var appearance = CanvasAppearanceDefaults.Create();
        appearance.Grid.Type = "majorMinor";

        var hidden = CanvasAppearanceValidator.SetGridVisible(appearance, false);
        Assert.Equal("none", hidden.Grid.Type);
        Assert.Equal("majorMinor", hidden.Grid.LastType);
        Assert.Equal("majorMinor", CanvasAppearanceValidator.SetGridVisible(hidden, true).Grid.Type);

        var current = CanvasAppearanceDefaults.Create();
        current.Background.Type = "image";
        current.Background.Image.AssetId = "canvas-11111111111111111111111111111111.png";
        var custom = new CanvasAppearancePreset
        {
            Id = "custom-image",
            Name = "图片",
            Appearance = new()
            {
                Background = new()
                {
                    Type = "image",
                    Image = new() { AssetId = "canvas-22222222222222222222222222222222.png" }
                },
                Grid = new()
            }
        };
        var ids = CanvasAppearanceValidator.GetReferencedAssetIds(current, [custom]);

        Assert.Contains(current.Background.Image.AssetId, ids);
        Assert.Contains(custom.Appearance.Background.Image.AssetId, ids);
        Assert.Equal(2, ids.Count);
    }

    [Fact]
    public async Task InvalidAppearanceFieldsNormalizeToSafeDefaults()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        await File.WriteAllTextAsync(path, """
            {
              "canvasAppearance": {
                "background": {
                  "type": "image",
                  "color": "not-a-color",
                  "gradient": { "startColor": "#12345", "endColor": "#abcdef", "angle": -45 },
                  "image": { "assetId": "../outside.png", "fit": "stretch", "opacity": 9 }
                },
                "grid": {
                  "type": "unknown",
                  "color": "#cfd9e3",
                  "opacity": -1,
                  "gap": 999,
                  "adaptive": true
                }
              }
            }
            """);

        var loaded = await new SettingsStorageService(path).LoadAsync(CancellationToken.None);
        var appearance = loaded.CanvasAppearance;

        Assert.Equal("solid", appearance.Background.Type);
        Assert.Equal("#FFFFFF", appearance.Background.Color);
        Assert.Equal("#F7FAFC", appearance.Background.Gradient.StartColor);
        Assert.Equal("#ABCDEF", appearance.Background.Gradient.EndColor);
        Assert.Equal(315, appearance.Background.Gradient.Angle);
        Assert.Equal(string.Empty, appearance.Background.Image.AssetId);
        Assert.Equal("cover", appearance.Background.Image.Fit);
        Assert.Equal(1, appearance.Background.Image.Opacity);
        Assert.Equal("dots", appearance.Grid.Type);
        Assert.Equal("#CFD9E3", appearance.Grid.Color);
        Assert.Equal(0, appearance.Grid.Opacity);
        Assert.Equal(160, appearance.Grid.Gap);
        Assert.True(appearance.Grid.Adaptive);
    }

    [Fact]
    public void AdaptiveGridDensityQuantizesAtLowZoom()
    {
        Assert.Equal(1, CanvasAppearanceValidator.AdaptiveGridMultiplier(22, 1, true));
        Assert.Equal(1, CanvasAppearanceValidator.AdaptiveGridMultiplier(22, 0.2, false));
        Assert.Equal(4, CanvasAppearanceValidator.AdaptiveGridMultiplier(22, 0.2, true));
        Assert.True(22 * 0.2 * CanvasAppearanceValidator.AdaptiveGridMultiplier(22, 0.2, true) >= 16);
    }

    [Fact]
    public async Task BackgroundAssetStoreImportsOnlyValidatedStaticImages()
    {
        Directory.CreateDirectory(_directory);
        var sourceDirectory = Path.Combine(_directory, "sources");
        Directory.CreateDirectory(sourceDirectory);
        var store = new CanvasBackgroundAssetStore(Path.Combine(_directory, "assets"));
        var images = new (string Extension, string Base64)[]
        {
            ("png", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAANSURBVBhXYzjT4fIfAAZUApi3r9nCAAAAAElFTkSuQmCC"),
            ("jpg", "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDuKKKK/Bz9rP/Z"),
            ("webp", "UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA")
        };

        foreach (var (extension, base64) in images)
        {
            var source = Path.Combine(sourceDirectory, $"source.{extension}");
            await File.WriteAllBytesAsync(source, Convert.FromBase64String(base64));
            var imported = await store.ImportAsync(source, CancellationToken.None);

            Assert.Equal(extension, imported.Extension);
            Assert.Equal(1, imported.Width);
            Assert.Equal(1, imported.Height);
            Assert.True(store.Exists(imported.AssetId));
            Assert.StartsWith(store.DirectoryPath, imported.FilePath, StringComparison.OrdinalIgnoreCase);
        }

        var unsafePath = Path.Combine(sourceDirectory, "bad.gif");
        await File.WriteAllBytesAsync(unsafePath, "GIF89a"u8.ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync(unsafePath, CancellationToken.None));
        Assert.Null(store.GetAssetPath("../outside.png"));
    }

    [Fact]
    public async Task BackgroundAssetStoreRejectsCorruptionAndAnimationAndCleansUnusedFiles()
    {
        Directory.CreateDirectory(_directory);
        var sourceDirectory = Path.Combine(_directory, "sources");
        Directory.CreateDirectory(sourceDirectory);
        var store = new CanvasBackgroundAssetStore(Path.Combine(_directory, "assets"));
        var pngPath = Path.Combine(sourceDirectory, "source.png");
        await File.WriteAllBytesAsync(pngPath, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAANSURBVBhXYzjT4fIfAAZUApi3r9nCAAAAAElFTkSuQmCC"));
        var first = await store.ImportAsync(pngPath, CancellationToken.None);
        var second = await store.ImportAsync(pngPath, CancellationToken.None);

        var corrupted = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAANSURBVBhXYzjT4fIfAAZUApi3r9nCAAAAAElFTkSuQmCC");
        corrupted[20] ^= 0xFF;
        var corruptPath = Path.Combine(sourceDirectory, "corrupt.png");
        await File.WriteAllBytesAsync(corruptPath, corrupted);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync(corruptPath, CancellationToken.None));

        var animatedWebp = Convert.FromBase64String("UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA");
        "VP8X"u8.CopyTo(animatedWebp.AsSpan(12, 4));
        animatedWebp[20] = 0x02;
        var animatedPath = Path.Combine(sourceDirectory, "animated.webp");
        await File.WriteAllBytesAsync(animatedPath, animatedWebp);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync(animatedPath, CancellationToken.None));

        var removed = store.DeleteUnused([second.AssetId]);

        Assert.Contains(first.AssetId, removed);
        Assert.False(store.Exists(first.AssetId));
        Assert.True(store.Exists(second.AssetId));

        var userFile = Path.Combine(store.DirectoryPath, "canvas-user-notes.txt");
        await File.WriteAllTextAsync(userFile, "keep");
        var secondCleanup = store.DeleteUnused([second.AssetId]);
        Assert.DoesNotContain("canvas-user-notes.txt", secondCleanup);
        Assert.True(File.Exists(userFile));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
