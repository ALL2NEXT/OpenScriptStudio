using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameFlowStudio.Desktop.Services;
using GameFlowStudio.Desktop.ViewModels;

namespace GameFlowStudio.Desktop.Views;

public partial class MainWindow : Window
{
    private const double PropertiesPopupWidth = 460;
    private const double PropertiesPopupHeight = 500;
    private const double PropertiesPopupGap = 12;
    private const double PropertiesPopupMargin = 12;
    private readonly MainViewModel _viewModel;
    private readonly IEditorBridge _editor;
    private bool _closePreparationStarted;
    private bool _allowClose;
    private bool _syncingTopPopups;
    private bool _isDraggingPropertiesPopup;
    private LogWindow? _logsWindow;
    private Point _propertiesDragStartPointer;
    private double _propertiesDragStartLeft;
    private double _propertiesDragStartTop;
    public string? StartupProjectPath { get; set; }

    public MainWindow(MainViewModel viewModel, IEditorBridge editor)
    {
        InitializeComponent(); _viewModel = viewModel; _editor = editor; DataContext = viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Loaded += OnLoaded; Closing += OnClosing; SizeChanged += OnWindowSizeChanged;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
            RebuildScriptMenu();
            SyncTopPopups();
            Width = Math.Max(MinWidth, _viewModel.Settings.WindowWidth); Height = Math.Max(MinHeight, _viewModel.Settings.WindowHeight);
            if (_viewModel.Settings.WindowLeft.HasValue && _viewModel.Settings.WindowTop.HasValue) { Left = _viewModel.Settings.WindowLeft.Value; Top = _viewModel.Settings.WindowTop.Value; }
            await _editor.InitializeAsync(EditorWebView);
            if (!string.IsNullOrWhiteSpace(StartupProjectPath))
                await _viewModel.LoadStartupProjectAsync(StartupProjectPath);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsPropertiesPaneVisible)
            or nameof(MainViewModel.PropertiesPanelAnchor)
            or nameof(MainViewModel.IsOutputPaneVisible))
            SyncTopPopups();
    }

    private void SyncTopPopups()
    {
        _syncingTopPopups = true;
        try
        {
            if (_viewModel.IsPropertiesPaneVisible) PositionPropertiesPopup();
            PropertiesPopup.IsOpen = _viewModel.IsPropertiesPaneVisible;
            if (_viewModel.IsOutputPaneVisible) ShowLogsWindow();
            else HideLogsWindow();
        }
        finally { _syncingTopPopups = false; }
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
        if (_allowClose || _syncingTopPopups || !_viewModel.IsOutputPaneVisible) return;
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
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE8C8", "复制当前脚本", _viewModel.CopyScriptCommand, activeScript));
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE9E9", "当前脚本属性", _viewModel.OpenScriptPropertiesCommand, activeScript));
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE74D", "删除当前脚本", _viewModel.DeleteScriptCommand, activeScript));
        ScriptMenu.Items.Add(new Separator());
        ScriptMenu.Items.Add(CreateScriptMenuItem("\uE77F", "粘贴脚本", _viewModel.PasteScriptCommand));
    }

    private static MenuItem CreateScriptMenuItem(string icon, string header, System.Windows.Input.ICommand command, object? parameter = null)
    {
        var item = new MenuItem
        {
            Header = header,
            Tag = icon,
            Command = command,
            CommandParameter = parameter,
        };
        item.SetResourceReference(FrameworkElement.StyleProperty, "SubmenuActionMenuItemStyle");
        return item;
    }

    private void PositionPropertiesPopup()
    {
        if (!TryGetPropertiesPopupLimits(out var maxLeft, out var maxTop)) return;
        var left = maxLeft;
        var top = PropertiesPopupMargin;

        if (_viewModel.PropertiesPanelAnchor is { } anchor)
        {
            var right = anchor.Right + PropertiesPopupGap;
            var leftSide = anchor.Left - PropertiesPopupWidth - PropertiesPopupGap;
            left = right <= maxLeft
                ? right
                : leftSide >= PropertiesPopupMargin
                    ? leftSide
                    : right;
            top = anchor.Top;
        }

        SetPropertiesPopupPosition(left, top, maxLeft, maxTop);
    }

    private void MovePropertiesPopup(double left, double top)
    {
        if (!TryGetPropertiesPopupLimits(out var maxLeft, out var maxTop)) return;
        SetPropertiesPopupPosition(left, top, maxLeft, maxTop);
    }

    private bool TryGetPropertiesPopupLimits(out double maxLeft, out double maxTop)
    {
        var availableWidth = EditorWebView.ActualWidth;
        var availableHeight = EditorWebView.ActualHeight;
        maxLeft = 0;
        maxTop = 0;
        if (availableWidth <= 0 || availableHeight <= 0) return false;
        maxLeft = Math.Max(PropertiesPopupMargin, availableWidth - PropertiesPopupWidth - PropertiesPopupMargin);
        maxTop = Math.Max(PropertiesPopupMargin, availableHeight - PropertiesPopupHeight - PropertiesPopupMargin);
        return true;
    }

    private void SetPropertiesPopupPosition(double left, double top, double maxLeft, double maxTop)
    {
        PropertiesPopup.HorizontalOffset = Math.Clamp(left, PropertiesPopupMargin, maxLeft);
        PropertiesPopup.VerticalOffset = Math.Clamp(top, PropertiesPopupMargin, maxTop);
    }

    private void PropertiesHeaderPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || sender is not IInputElement dragHandle) return;
        _isDraggingPropertiesPopup = true;
        _propertiesDragStartPointer = e.GetPosition(EditorWebView);
        _propertiesDragStartLeft = PropertiesPopup.HorizontalOffset;
        _propertiesDragStartTop = PropertiesPopup.VerticalOffset;
        dragHandle.CaptureMouse();
        e.Handled = true;
    }

    private void PropertiesHeaderPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingPropertiesPopup) return;
        var pointer = e.GetPosition(EditorWebView);
        MovePropertiesPopup(
            _propertiesDragStartLeft + pointer.X - _propertiesDragStartPointer.X,
            _propertiesDragStartTop + pointer.Y - _propertiesDragStartPointer.Y);
        e.Handled = true;
    }

    private void PropertiesHeaderPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingPropertiesPopup) return;
        _isDraggingPropertiesPopup = false;
        if (sender is IInputElement dragHandle && dragHandle.IsMouseCaptured) dragHandle.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void PropertiesHeaderLostMouseCapture(object sender, MouseEventArgs e)
    {
        _isDraggingPropertiesPopup = false;
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_viewModel.IsPropertiesPaneVisible) PositionPropertiesPopup();
    }

    private void TopPopupClosed(object? sender, EventArgs e)
    {
        if (_syncingTopPopups) return;
        if (ReferenceEquals(sender, PropertiesPopup)) _isDraggingPropertiesPopup = false;
        var closedOpenPane = ReferenceEquals(sender, PropertiesPopup) && _viewModel.IsPropertiesPaneVisible;
        if (closedOpenPane) _viewModel.CloseTopPanelsCommand.Execute(null);
    }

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
        if (_logsWindow is not null)
        {
            _logsWindow.Closed -= LogsWindowClosed;
            _logsWindow.Close();
            _logsWindow = null;
        }
        base.OnClosed(e);
    }
}
