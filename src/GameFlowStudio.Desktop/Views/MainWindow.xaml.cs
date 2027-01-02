using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GameFlowStudio.Desktop.Services;
using GameFlowStudio.Desktop.ViewModels;

namespace GameFlowStudio.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly IEditorBridge _editor;
    private bool _closePreparationStarted;
    private bool _allowClose;
    private bool _syncingSecondaryWindows;
    private PropertiesWindow? _propertiesWindow;
    private LogWindow? _logsWindow;
    public string? StartupProjectPath { get; set; }

    public MainWindow(MainViewModel viewModel, IEditorBridge editor)
    {
        InitializeComponent(); _viewModel = viewModel; _editor = editor; DataContext = viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _editor.MessageReceived += OnEditorMessage;
        Loaded += OnLoaded; Closing += OnClosing;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
            Width = Math.Max(MinWidth, _viewModel.Settings.WindowWidth); Height = Math.Max(MinHeight, _viewModel.Settings.WindowHeight);
            if (_viewModel.Settings.WindowLeft.HasValue && _viewModel.Settings.WindowTop.HasValue) { Left = _viewModel.Settings.WindowLeft.Value; Top = _viewModel.Settings.WindowTop.Value; }
            if (!string.IsNullOrWhiteSpace(StartupProjectPath))
                await _viewModel.LoadStartupProjectAsync(StartupProjectPath);
            else
                await _viewModel.LoadDefaultProjectAsync();
            await _editor.InitializeAsync(EditorWebView);
            RebuildScriptMenu();
            SyncSecondaryWindows();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsPropertiesPaneVisible)
            or nameof(MainViewModel.IsOutputPaneVisible))
            SyncSecondaryWindows();
    }

    private void SyncSecondaryWindows()
    {
        _syncingSecondaryWindows = true;
        try
        {
            if (_viewModel.IsPropertiesPaneVisible) ShowPropertiesWindow();
            else HidePropertiesWindow();
            if (_viewModel.IsOutputPaneVisible) ShowLogsWindow();
            else HideLogsWindow();
        }
        finally { _syncingSecondaryWindows = false; }
    }

    private void ShowPropertiesWindow()
    {
        var shouldActivate = _propertiesWindow is null;
        if (_propertiesWindow is null)
        {
            _propertiesWindow = new PropertiesWindow { Owner = this, DataContext = _viewModel };
            _propertiesWindow.Closed += PropertiesWindowClosed;
        }
        if (!_propertiesWindow.IsVisible)
        {
            _propertiesWindow.Show();
            shouldActivate = true;
        }
        if (_propertiesWindow.WindowState == WindowState.Minimized)
        {
            _propertiesWindow.WindowState = WindowState.Normal;
            shouldActivate = true;
        }
        if (shouldActivate) _propertiesWindow.Activate();
    }

    private void HidePropertiesWindow()
    {
        if (_propertiesWindow?.IsVisible == true) _propertiesWindow.Hide();
    }

    private void PropertiesWindowClosed(object? sender, EventArgs e)
    {
        if (sender is PropertiesWindow window && ReferenceEquals(window, _propertiesWindow))
        {
            window.Closed -= PropertiesWindowClosed;
            _propertiesWindow = null;
        }
        if (_allowClose || _syncingSecondaryWindows || !_viewModel.IsPropertiesPaneVisible) return;
        _viewModel.TogglePropertiesPaneCommand.Execute(null);
    }

    private void ShowLogsWindow()
    {
        var shouldActivate = _logsWindow is null;
        if (_logsWindow is null)
        {
            _logsWindow = new LogWindow { Owner = this, DataContext = _viewModel };
            _logsWindow.Closed += LogsWindowClosed;
        }
        if (!_logsWindow.IsVisible)
        {
            _logsWindow.Show();
            shouldActivate = true;
        }
        if (_logsWindow.WindowState == WindowState.Minimized)
        {
            _logsWindow.WindowState = WindowState.Normal;
            shouldActivate = true;
        }
        if (shouldActivate) _logsWindow.Activate();
    }

    private void HideLogsWindow()
    {
        if (_logsWindow?.IsVisible == true) _logsWindow.Hide();
    }

    private void LogsWindowClosed(object? sender, EventArgs e)
    {
        if (sender is LogWindow window && ReferenceEquals(window, _logsWindow))
        {
            window.Closed -= LogsWindowClosed;
            _logsWindow = null;
        }
        if (_allowClose || _syncingSecondaryWindows || !_viewModel.IsOutputPaneVisible) return;
        _viewModel.ToggleOutputPaneCommand.Execute(null);
    }

    private void ScriptMenuSubmenuOpened(object sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        RebuildScriptMenu();
    }

    private void RebuildScriptMenu()
    {
        ScriptMenu.Items.Clear();
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE710", "新建脚本", _viewModel.NewScriptCommand));
        ScriptMenu.Items.Add(new Separator());
        foreach (var script in _viewModel.Scripts)
        {
            var item = CreateScriptMenuItem("\uE8FD", script.Name, _viewModel.SelectScriptCommand, script);
            item.IsChecked = script.IsActive;
            item.IsCheckable = true;
            ScriptMenu.Items.Add(item);
        }
        ScriptMenu.Items.Add(new Separator());
        var activeScript = _viewModel.Scripts.FirstOrDefault(script => script.IsActive);
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE8AB", "整理当前流程", _viewModel.ArrangeCanvasCommand));
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE8C8", "复制当前脚本", _viewModel.CopyScriptCommand, activeScript));
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE9E9", "当前脚本属性", _viewModel.OpenScriptPropertiesCommand, activeScript));
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE74D", "删除当前脚本", _viewModel.DeleteScriptCommand, activeScript));
        ScriptMenu.Items.Add(new Separator());
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE77F", "粘贴脚本", _viewModel.PasteScriptCommand));
    }

    private MenuItem CreateScriptMenuItem(string icon, string header, System.Windows.Input.ICommand command, object? parameter = null)
    {
        var item = new MenuItem
        {
            Header = header,
            Icon = CreateMenuIcon(icon),
            Command = command,
            CommandParameter = parameter,
        };
        item.SetResourceReference(FrameworkElement.StyleProperty, "SubmenuActionMenuItemStyle");
        return item;
    }

    private void ToolboxMenuItemLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: ToolboxItem item } menuItem)
            menuItem.Icon = CreateMenuIcon(item.Icon);
    }

    private static TextBlock CreateMenuIcon(string icon)
    {
        var text = new TextBlock { Text = icon };
        text.SetResourceReference(FrameworkElement.StyleProperty, "MenuIconStyle");
        return text;
    }

    private void OnEditorMessage(object? sender, EditorMessage message)
    {
        if (message.Type != "context_menu_request") return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ShowEditorContextMenu(message.Payload));
            return;
        }
        ShowEditorContextMenu(message.Payload);
    }

    private void ShowEditorContextMenu(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object
            || !TryReadString(payload, "target", out var target)
            || target is not ("canvas" or "node" or "edge" or "group"))
            return;

        var targetId = payload.TryGetProperty("targetId", out var targetIdElement)
            && targetIdElement.ValueKind == JsonValueKind.String
            ? targetIdElement.GetString()
            : null;
        if (target != "canvas" && string.IsNullOrWhiteSpace(targetId)) return;

        var readOnly = ReadBoolean(payload, "readOnly");
        var hasCopiedNodes = ReadBoolean(payload, "hasCopiedNodes");
        var selectedCount = ReadInt32(payload, "selectedCount");
        var nodeCount = ReadInt32(payload, "nodeCount");
        var menu = new ContextMenu
        {
            PlacementTarget = EditorWebView,
            Placement = PlacementMode.MousePoint,
        };

        switch (target)
        {
            case "canvas":
                AddEditorMenuItem(menu.Items, "剪切", target, targetId, "cut", !readOnly && selectedCount > 0);
                AddEditorMenuItem(menu.Items, "复制", target, targetId, "copy", !readOnly && selectedCount > 0);
                AddEditorMenuItem(menu.Items, "粘贴", target, targetId, "paste", !readOnly && hasCopiedNodes);
                AddEditorMenuItem(menu.Items, "删除", target, targetId, "delete", !readOnly && selectedCount > 0);
                menu.Items.Add(new Separator());
                AddEditorMenuItem(menu.Items, "全选", target, targetId, "selectAll", !readOnly);
                AddEditorMenuItem(menu.Items, "反选", target, targetId, "invert", !readOnly);
                menu.Items.Add(new Separator());
                AddEditorMenuItem(menu.Items, "整理流程", target, targetId, "arrange", !readOnly && nodeCount >= 2);
                AddEditorMenuItem(menu.Items, "折叠", target, targetId, "group", !readOnly && selectedCount >= 2);
                break;
            case "edge":
                AddEditorMenuItem(menu.Items, "删除", target, targetId, "delete", !readOnly);
                break;
            case "group":
                AddEditorMenuItem(menu.Items, "展开/折叠卡片组", target, targetId, "toggleGroup", !readOnly);
                AddEditorMenuItem(menu.Items, "取消卡片组", target, targetId, "ungroup", !readOnly);
                break;
            default:
                AddEditorMenuItem(menu.Items, "剪切", target, targetId, "cut", !readOnly);
                AddEditorMenuItem(menu.Items, "复制", target, targetId, "copy", !readOnly);
                AddEditorMenuItem(menu.Items, "删除", target, targetId, "delete", !readOnly);
                menu.Items.Add(new Separator());
                AddEditorMenuItem(menu.Items, "属性", target, targetId, "properties");
                AddEditorMenuItem(menu.Items, "折叠", target, targetId, "group", !readOnly && selectedCount >= 2);
                break;
        }

        menu.IsOpen = true;
    }

    private void AddEditorMenuItem(
        ItemCollection items,
        string header,
        string target,
        string? targetId,
        string action,
        bool isEnabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = isEnabled };
        item.Click += (_, _) => SendEditorContextMenuAction(target, targetId, action);
        items.Add(item);
    }

    private async void SendEditorContextMenuAction(string target, string? targetId, string action)
    {
        try
        {
            await _editor.SendAsync("context_menu_action", new { target, targetId, action });
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Failed to send editor context menu action '{action}': {exception}");
        }
    }

    private static bool TryReadString(JsonElement source, string propertyName, out string value)
    {
        if (source.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString() ?? string.Empty;
            return value.Length > 0;
        }
        value = string.Empty;
        return false;
    }

    private static bool ReadBoolean(JsonElement source, string propertyName) =>
        source.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.True;

    private static int ReadInt32(JsonElement source, string propertyName) =>
        source.TryGetProperty(propertyName, out var property)
        && property.ValueKind == JsonValueKind.Number
        && property.TryGetInt32(out var value)
            ? value
            : 0;

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        if (_closePreparationStarted || !_viewModel.CanClose()) return;

        _closePreparationStarted = true;
        IsEnabled = false;
        try
        {
            await _viewModel.PrepareForCloseAsync();
            if (Application.Current is App app)
                await app.ShutdownHostAsync();
            _allowClose = true;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(exception.Message, "关闭前保存状态失败", MessageBoxButton.OK, MessageBoxImage.Error);
            _closePreparationStarted = false;
            IsEnabled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _editor.MessageReceived -= OnEditorMessage;
        if (_propertiesWindow is not null)
        {
            _propertiesWindow.Closed -= PropertiesWindowClosed;
            _propertiesWindow.Close();
            _propertiesWindow = null;
        }
        if (_logsWindow is not null)
        {
            _logsWindow.Closed -= LogsWindowClosed;
            _logsWindow.Close();
            _logsWindow = null;
        }
        base.OnClosed(e);
    }
}
