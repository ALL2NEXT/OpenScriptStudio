using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameFlowStudio.Contracts.Appearance;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Desktop.ViewModels;
using GameFlowStudio.Storage.Appearance;
using Microsoft.Win32;

namespace GameFlowStudio.Desktop.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _targetSettings;
    private readonly SettingsWindowViewModel _viewModel;
    private readonly ICanvasBackgroundAssetStore _assetStore;
    private readonly string? _originalAssetId;
    private readonly HashSet<string> _importedAssets = new(StringComparer.OrdinalIgnoreCase);
    private bool _initialized;
    private bool _closed;
    private bool _saved;

    public SettingsWindow(
        AppSettings settings,
        ICanvasBackgroundAssetStore assetStore,
        Action<CanvasAppearance>? appearancePreviewChanged = null)
    {
        InitializeComponent();
        _targetSettings = settings;
        _assetStore = assetStore;
        _viewModel = new(settings, assetStore, appearancePreviewChanged);
        DataContext = _viewModel;
        GeminiApiKeyBox.Password = settings.GeminiApiKey;
        _originalAssetId = settings.CanvasAppearance?.Background?.Image?.AssetId;
        SyncPreviewImageFromDraft();
        _initialized = true;
        Closed += OnClosed;
    }

    private void PresetChecked(object sender, RoutedEventArgs e)
    {
        if (!_initialized || _closed || sender is not RadioButton { DataContext: CanvasAppearancePresetOption option }) return;
        _viewModel.CanvasAppearance.ApplyPreset(option.Id);
        SyncPreviewImageFromDraft();
    }

    private async void ChooseImageClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择画布背景图片",
            Filter = "背景图片 (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true) return;

        ChooseImageButton.IsEnabled = false;
        try
        {
            var asset = await _assetStore.ImportAsync(dialog.FileName);
            if (_closed)
            {
                _assetStore.DeleteAsset(asset.AssetId);
                return;
            }
            _importedAssets.Add(asset.AssetId);
            var appearance = _viewModel.CanvasAppearance;
            appearance.SetImage(asset.AssetId);
            appearance.SetPreviewImage(LoadImageSource(asset.AssetId), Path.GetFileName(dialog.FileName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageBox.Show(this, exception.Message, "无法使用背景图片", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (!_closed) ChooseImageButton.IsEnabled = true;
        }
    }

    private void ClearImageClick(object sender, RoutedEventArgs e)
    {
        _viewModel.CanvasAppearance.ClearImage();
        _viewModel.CanvasAppearance.SetPreviewImage(null);
    }

    private void ResetDefaultClick(object sender, RoutedEventArgs e)
    {
        _viewModel.CanvasAppearance.ResetDefault();
        SyncPreviewImageFromDraft();
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        _targetSettings.GeminiApiKey = GeminiApiKeyBox.Password.Trim();
        if (_targetSettings.StepCategoryLayout is not ("vertical" or "horizontal"))
            _targetSettings.StepCategoryLayout = "vertical";
        _targetSettings.CanvasAppearance = _viewModel.CanvasAppearance.Commit();
        _saved = true;
        DialogResult = true;
    }

    private void CancelClick(object sender, RoutedEventArgs e) => DialogResult = false;

    private void SyncPreviewImageFromDraft()
    {
        var appearance = _viewModel.CanvasAppearance.Appearance;
        if (appearance.Background.Type != "image")
        {
            _viewModel.CanvasAppearance.SetPreviewImage(null);
            return;
        }

        var assetId = appearance.Background.Image.AssetId;
        if (!_assetStore.Exists(assetId))
        {
            _viewModel.CanvasAppearance.SetPreviewImage(null, "背景图片不可用，将使用纯色回退");
            return;
        }

        var image = LoadImageSource(assetId);
        _viewModel.CanvasAppearance.SetPreviewImage(image, image is null ? "背景图片无法预览" : "已保存的背景图片");
    }

    private ImageSource? LoadImageSource(string? assetId)
    {
        var path = _assetStore.GetAssetPath(assetId);
        if (path is null || !File.Exists(path)) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        if (_saved) return;
        foreach (var assetId in _importedAssets)
        {
            if (!string.Equals(assetId, _originalAssetId, StringComparison.OrdinalIgnoreCase))
                _assetStore.DeleteAsset(assetId);
        }
    }
}
