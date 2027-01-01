using System.IO;
using System.Windows;
using GameFlowStudio.Contracts.Appearance;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Desktop.Views;
using GameFlowStudio.Storage.Appearance;
using Microsoft.Win32;

namespace GameFlowStudio.Desktop.Services;

public enum SettingsPage
{
    General,
    CanvasAppearance
}

public interface IFileDialogService
{
    string? OpenProject(string? initialDirectory = null);
    string? OpenProgram(string? initialDirectory = null);
    string? SaveProject(string? currentPath = null);
    bool ConfirmDiscardChanges();
    bool ConfirmDiscardRecording();
    void ShowError(string message);
    bool EditSettings(
        AppSettings settings,
        Action<CanvasAppearance>? appearancePreview = null,
        SettingsPage initialPage = SettingsPage.General);
    void ShowHelp();
}

public sealed class FileDialogService(ICanvasBackgroundAssetStore canvasBackgroundAssets) : IFileDialogService
{
    public string? OpenProject(string? initialDirectory = null) { var dialog = new OpenFileDialog { Filter = "OpenScript Studio 项目 (*.gflow)|*.gflow|JSON 文件 (*.json)|*.json", InitialDirectory = initialDirectory }; return dialog.ShowDialog() == true ? dialog.FileName : null; }
    public string? OpenProgram(string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "程序文件 (*.exe;*.com;*.bat;*.cmd;*.lnk)|*.exe;*.com;*.bat;*.cmd;*.lnk|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : null
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
    public string? SaveProject(string? currentPath = null) { var dialog = new SaveFileDialog { Filter = "OpenScript Studio 项目 (*.gflow)|*.gflow", DefaultExt = ".gflow", AddExtension = true, FileName = currentPath is null ? null : Path.GetFileName(currentPath), InitialDirectory = currentPath is null ? null : Path.GetDirectoryName(currentPath) }; return dialog.ShowDialog() == true ? dialog.FileName : null; }
    public bool ConfirmDiscardChanges() => MessageBox.Show("当前项目有未保存的更改，是否放弃？", "OpenScript Studio", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    public bool ConfirmDiscardRecording() => MessageBox.Show("操作录制仍在进行，关闭软件会丢弃本次录制。是否继续关闭？", "OpenScript Studio", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    public void ShowError(string message) => MessageBox.Show(message, "OpenScript Studio", MessageBoxButton.OK, MessageBoxImage.Error);
    public bool EditSettings(
        AppSettings settings,
        Action<CanvasAppearance>? appearancePreview = null,
        SettingsPage initialPage = SettingsPage.General)
    {
        var copy = settings.Clone();
        var originalAppearance = copy.CanvasAppearance.Clone();
        if (new SettingsWindow(copy, canvasBackgroundAssets, appearancePreview, initialPage) { Owner = Application.Current.MainWindow }.ShowDialog() != true)
        {
            appearancePreview?.Invoke(originalAppearance);
            return false;
        }
        settings.IsProjectFilesPaneVisible = copy.IsProjectFilesPaneVisible; settings.IsScriptListPaneVisible = copy.IsScriptListPaneVisible; settings.IsToolboxPaneVisible = copy.IsToolboxPaneVisible; settings.IsPropertiesPaneVisible = copy.IsPropertiesPaneVisible; settings.IsOutputPaneVisible = copy.IsOutputPaneVisible;
        settings.DefaultProjectDirectory = copy.DefaultProjectDirectory; settings.GeminiApiKey = copy.GeminiApiKey; settings.StepCategoryLayout = copy.StepCategoryLayout; settings.RecordWaitTimeDuringRecording = copy.RecordWaitTimeDuringRecording; settings.MergeContinuousKeyboardInput = copy.MergeContinuousKeyboardInput;
        if (copy.CanvasAppearance.Background.Type != "image")
            copy.CanvasAppearance.Background.Image.AssetId = string.Empty;
        settings.CanvasAppearance = copy.CanvasAppearance.Clone();
        settings.CanvasAppearanceCustomPresets = CanvasAppearanceValidator.NormalizeCustomPresets(
            copy.CanvasAppearanceCustomPresets);
        canvasBackgroundAssets.DeleteUnused(
            CanvasAppearanceBridge.GetReferencedAssetIds(
                settings.CanvasAppearance,
                settings.CanvasAppearanceCustomPresets));
        appearancePreview?.Invoke(settings.CanvasAppearance);
        return true;
    }

    public void ShowHelp() =>
        new HelpWindow { Owner = Application.Current.MainWindow }.ShowDialog();
}
