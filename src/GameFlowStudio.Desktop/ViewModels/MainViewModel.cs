using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using GameFlowStudio.Contracts.Appearance;
using GameFlowStudio.Contracts.Editor;
using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Contracts.Nodes;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Recording;
using GameFlowStudio.Contracts.Results;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Desktop.Services;
using GameFlowStudio.Desktop.Logging;
using GameFlowStudio.Desktop.Interaction;
using GameFlowStudio.Protocol;
using GameFlowStudio.Storage.Appearance;
using GameFlowStudio.Storage.Projects;
using Microsoft.Extensions.Logging;
using ScriptInteractionModeValue = GameFlowStudio.Contracts.Enums.ScriptInteractionMode;

namespace GameFlowStudio.Desktop.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly IEditorBridge _editor;
    private readonly RuntimeProcessManager _runtime;
    private readonly IProjectStorageService _storage;
    private readonly IProjectRecoveryService _recovery;
    private readonly ISettingsStorageService _settingsStorage;
    private readonly ICanvasBackgroundAssetStore _canvasBackgroundAssets;
    private readonly IFileDialogService _dialogs;
    private readonly ICoordinatePickerService _coordinatePicker;
    private readonly IColorPickerService _colorPicker;
    private readonly IRectanglePickerService _rectanglePicker;
    private readonly IImageCaptureService _imageCapture;
    private readonly ICoordinatePickModeService _coordinatePickMode;
    private readonly IWindowSelectionService _windowSelection;
    private readonly IWindowPickerService _windows;
    private readonly IRelativeCoordinatePickerService _relativeCoordinatePicker;
    private readonly IPureRunWindowLauncher _runtimeLauncher;
    private readonly IInputRecordingService _inputRecorder;
    private readonly ILogger<MainViewModel> _logger;
    private readonly object _settingsSaveSync = new();
    private readonly SemaphoreSlim _recoveryGate = new(1, 1);
    private readonly ConcurrentDictionary<(string ScriptId, string NodeId), byte> _failedExecutionNodes = new();
    private Task _settingsSaveChain = Task.CompletedTask;
    private (string Id, string ProjectId, List<CopiedAsset> Assets)? _nodeClipboard;
    private ProjectSession _session = ProjectFactory.CreateSession();
    private CancellationTokenSource? _recoverySchedule;
    private Task? _recoveryTask;
    private string _projectName = "未命名项目";
    private string _stateText = "未运行";
    private string _activeNavigationItem = "scripts";
    private string _currentNodeText = "—";
    private string _elapsedText = "—";
    private int _canvasNodeCount;
    private bool _runtimeLaunchInProgress;
    private bool _isProjectOperationInProgress;
    private bool _deferCommandStateNotifications;
    private bool _isWorkspaceInputBlocked;
    private bool _isRecordingStarting;
    private bool _isRecordingFinalizing;
    private bool _editorReadOnlyRequested;
    private CopiedProjectPackage? _copiedProject;
    private CopiedScriptPackage? _copiedScript;
    private int _recordedActionCount;
    private int _recordingStatusNotificationPending;
    private InputRecordingScope _recordingScope = InputRecordingScope.Screen;
    private WindowInfo? _recordingWindow;
    private string? _recordingScriptId;
    private string? _recordingTargetEndNodeId;
    private SelectedNodeViewModel? _selectedNode;
    private bool _suppressSelectedNodeUpdates;
    private readonly Stopwatch _executionTimer = new();
    private WorkflowExecutionState _runtimeState = WorkflowExecutionState.Idle;
    private string? _activeRunId;
    private TaskCompletionSource<RuntimeEventPayload>? _runCompletion;
    private long _lastRuntimeLogSequence;
    private long _lastRuntimeEventSequence;
    private string? _lastRuntimeEventRunId;
    private readonly HashSet<long> _runtimeLogSequences = [];
    private GridLength _toolboxPaneWidth = new(220);
    private GridLength _propertiesPaneWidth = new(320);
    private GridLength _outputPaneHeight = new(220);
    private GridLength _lastToolboxPaneWidth = new(220);
    private GridLength _lastPropertiesPaneWidth = new(320);
    private GridLength _lastOutputPaneHeight = new(220);
    private GridLength _projectFilesPaneWidth = new(210);
    private GridLength _scriptListPaneWidth = new(220);
    private GridLength _lastProjectFilesPaneWidth = new(210);
    private GridLength _lastScriptListPaneWidth = new(220);
    private bool _isProjectFilesPaneVisible = true;
    private bool _isScriptListPaneVisible = true;
    private bool _isToolboxPaneVisible = true;
    private bool _isPropertiesPaneVisible = true;
    private bool _isOutputPaneVisible = true;
    private bool _isHorizontalStepLayout;
    private bool _isScriptPropertiesVisible;
    private bool _scriptWindowScopeEnabled;
    private string _scriptWindowMatchPattern = ".*";
    private string _scriptWindowExcludePattern = string.Empty;
    private WindowExecutionMode _scriptOperationFlow = WindowExecutionMode.Serial;
    private ScriptInteractionModeValue _scriptInteractionMode = ScriptInteractionModeValue.Foreground;
    private string _activeScriptName = string.Empty;
    private int _scriptDefaultNodeDelayMs = 2000;

    public MainViewModel(IEditorBridge editor, RuntimeProcessManager runtime, IProjectStorageService storage, IProjectRecoveryService recovery,
        ISettingsStorageService settingsStorage, ICanvasBackgroundAssetStore canvasBackgroundAssets, IFileDialogService dialogs, ICoordinatePickerService coordinatePicker,
        IColorPickerService colorPicker,
        IRectanglePickerService rectanglePicker, IImageCaptureService imageCapture,
        ICoordinatePickModeService coordinatePickMode,
        IWindowSelectionService windowSelection, IWindowPickerService windows, IRelativeCoordinatePickerService relativeCoordinatePicker,
        IPureRunWindowLauncher runtimeLauncher, IInputRecordingService inputRecorder,
        GameFlowLogProvider logProvider, ILogger<MainViewModel> logger)
    {
        _editor = editor; _runtime = runtime; _storage = storage; _recovery = recovery; _settingsStorage = settingsStorage;
        _canvasBackgroundAssets = canvasBackgroundAssets;
        _dialogs = dialogs; _coordinatePicker = coordinatePicker; _colorPicker = colorPicker; _rectanglePicker = rectanglePicker; _imageCapture = imageCapture;
        _coordinatePickMode = coordinatePickMode; _windowSelection = windowSelection; _windows = windows; _relativeCoordinatePicker = relativeCoordinatePicker; _runtimeLauncher = runtimeLauncher; _inputRecorder = inputRecorder; _logger = logger;
        ToolboxGroups = NodeCatalog.Groups;
        EnsureSessionScripts();
        InitializeCommands();
        SubscribeToEvents(logProvider);
        RestoreLogEntries(logProvider);
    }

    public ObservableCollection<DisplayLogEntry> Logs { get; } = [];
    public ObservableCollection<ScriptListItem> Scripts { get; } = [];
    private static readonly IReadOnlyList<OperationFlowModeOption> ForegroundOperationFlowModes =
    [
        new(WindowExecutionMode.PseudoParallel, "伪并行", "每个窗口依次切换进行操作，实现操作进度一致。"),
        new(WindowExecutionMode.Serial, "串行", "每个窗口完整执行完操作，再进行下一个窗口。")
    ];
    private static readonly IReadOnlyList<OperationFlowModeOption> BackgroundOperationFlowModes =
    [
        new(WindowExecutionMode.Parallel, "并行", "每个窗口同时进行操作。")
    ];
    public IReadOnlyList<OperationFlowModeOption> OperationFlowModes =>
        ScriptInteractionMode == ScriptInteractionModeValue.Background
            ? BackgroundOperationFlowModes
            : ForegroundOperationFlowModes;
    public IReadOnlyList<ScriptInteractionModeOption> ScriptInteractionModes { get; } =
    [
        new(ScriptInteractionModeValue.Foreground, "前台"),
        new(ScriptInteractionModeValue.Background, "后台")
    ];
    public IReadOnlyList<ToolboxGroup> ToolboxGroups { get; }
    public AppSettings Settings { get; private set; } = new();
    public string ProjectName { get => _projectName; private set => Set(ref _projectName, value); }
    public string ActiveScriptId => ActiveScript.Identity.Id;
    public string ActiveScriptName
    {
        get => _activeScriptName;
        set
        {
            var normalized = NormalizeScriptName(value);
            if (!Set(ref _activeScriptName, normalized)) return;
            ActiveScript.Identity.Name = normalized;
            var listItem = Scripts.FirstOrDefault(script => script.Id == ActiveScript.Identity.Id);
            if (listItem is not null) listItem.Name = normalized;
            MarkScriptSettingsChanged();
        }
    }
    public string CurrentFileName => _session.FilePath is null ? $"{ProjectName}.oss" : Path.GetFileName(_session.FilePath);
    public string CurrentPathText => _session.FilePath ?? "尚未保存到磁盘";
    public string StateText { get => _stateText; private set => Set(ref _stateText, value); }
    public string CurrentNodeText { get => _currentNodeText; private set => Set(ref _currentNodeText, value); }
    public string ElapsedText { get => _elapsedText; private set => Set(ref _elapsedText, value); }
    public string PauseResumeText => _runtimeState == WorkflowExecutionState.Paused ? "继续" : "暂停";
    public string PauseResumeGlyph => _runtimeState == WorkflowExecutionState.Paused ? "\uE768" : "\uE769";
    public int CanvasNodeCount
    {
        get => _canvasNodeCount;
        private set
        {
            if (!Set(ref _canvasNodeCount, Math.Max(0, value))) return;
            Raise(nameof(CanArrangeCanvas));
            (ArrangeCanvasCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }
    public bool CanArrangeCanvas => IsProjectEditingEnabled && CanvasNodeCount >= 2;
    public bool IsRecording => _isRecordingStarting || _inputRecorder.IsRecording || _isRecordingFinalizing;
    // 录制时允许当前脚本卡片上的“停止”按钮继续响应；画布自身仍由只读状态保护。
    public bool IsEditorInteractionEnabled => IsRecording || IsProjectEditingEnabled;
    public bool IsWorkspaceInputEnabled => !_isWorkspaceInputBlocked;
    public string RecordingStatusText => _isRecordingStarting
        ? "正在准备录制…"
        : _isRecordingFinalizing
            ? "正在把录制步骤追加到当前脚本…"
            : $"正在录制（{RecordingScopeLabel()}） · {Volatile.Read(ref _recordedActionCount)} 个操作 · F7 停止";
    public SelectedNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        private set
        {
            if (Set(ref _selectedNode, value))
            {
                Raise(nameof(HasSelectedNode));
                Raise(nameof(HasPropertySelection));
                Raise(nameof(HasDetectorConditionSelection));
                Raise(nameof(IsRegularNodeSelection));
                RaiseCommandStates();
            }
        }
    }
    public bool HasSelectedNode => SelectedNode is not null;
    public bool HasDetectorConditionSelection => SelectedNode?.IsDetectorCondition == true;
    public bool IsRegularNodeSelection => SelectedNode is { IsDetectorCondition: false };
    public bool HasPropertySelection => HasSelectedNode || IsScriptPropertiesVisible;
    public bool IsProjectEditingEnabled =>
        !IsWorkflowActive()
        && !IsRecording
        && !_runtimeLaunchInProgress
        && !_isProjectOperationInProgress;
    public bool IsScriptPropertiesVisible
    {
        get => _isScriptPropertiesVisible;
        private set
        {
            if (Set(ref _isScriptPropertiesVisible, value)) Raise(nameof(HasPropertySelection));
        }
    }
    public bool ScriptWindowScopeEnabled
    {
        get => _scriptWindowScopeEnabled;
        set
        {
            if (!Set(ref _scriptWindowScopeEnabled, value)) return;
            ActiveScript.Workflow.Settings.WindowScope.Enabled = value;
            Raise(nameof(UseWholeScreen));
            MarkScriptSettingsChanged();
        }
    }
    public bool UseWholeScreen
    {
        get => !ScriptWindowScopeEnabled;
        set
        {
            if (value) ScriptWindowScopeEnabled = false;
            else ScriptWindowScopeEnabled = true;
        }
    }
    public string ScriptWindowMatchPattern
    {
        get => _scriptWindowMatchPattern;
        set { if (Set(ref _scriptWindowMatchPattern, value)) { ActiveScript.Workflow.Settings.WindowScope.MatchPattern = value; MarkScriptSettingsChanged(); } }
    }
    public string ScriptWindowExcludePattern
    {
        get => _scriptWindowExcludePattern;
        set { if (Set(ref _scriptWindowExcludePattern, value)) { ActiveScript.Workflow.Settings.WindowScope.ExcludePattern = value; MarkScriptSettingsChanged(); } }
    }
    public WindowExecutionMode ScriptOperationFlow
    {
        get => _scriptOperationFlow;
        set
        {
            var normalized = NormalizeOperationFlow(ScriptInteractionMode, value);
            if (!Set(ref _scriptOperationFlow, normalized)) return;
            ActiveScript.Workflow.Settings.WindowScope.ExecutionMode = normalized;
            Raise(nameof(ScriptOperationFlowDescription));
            MarkScriptSettingsChanged();
        }
    }
    public string ScriptOperationFlowDescription =>
        OperationFlowModes.FirstOrDefault(mode => mode.Value == ScriptOperationFlow)?.Description ?? string.Empty;
    public ScriptInteractionModeValue ScriptInteractionMode
    {
        get => _scriptInteractionMode;
        set
        {
            if (!Set(ref _scriptInteractionMode, value)) return;
            ActiveScript.Workflow.Settings.InteractionMode = value;
            var normalizedFlow = NormalizeOperationFlow(value, _scriptOperationFlow);
            if (_scriptOperationFlow != normalizedFlow)
            {
                _scriptOperationFlow = normalizedFlow;
                ActiveScript.Workflow.Settings.WindowScope.ExecutionMode = normalizedFlow;
                Raise(nameof(ScriptOperationFlow));
            }
            Raise(nameof(OperationFlowModes));
            Raise(nameof(ScriptOperationFlowDescription));
            MarkScriptSettingsChanged();
        }
    }
    public int ScriptDefaultNodeDelayMs
    {
        get => _scriptDefaultNodeDelayMs;
        set
        {
            var normalized = Math.Clamp(value, 0, 60000);
            if (Set(ref _scriptDefaultNodeDelayMs, normalized)) { ActiveScript.Workflow.Settings.DefaultNodeDelayMs = normalized; MarkScriptSettingsChanged(); }
        }
    }
    public GridLength ToolboxPaneWidth { get => _toolboxPaneWidth; set { if (Set(ref _toolboxPaneWidth, value)) Raise(nameof(LeftSidebarWidth)); } }
    public GridLength PropertiesPaneWidth { get => _propertiesPaneWidth; set => Set(ref _propertiesPaneWidth, value); }
    public GridLength OutputPaneHeight { get => _outputPaneHeight; set => Set(ref _outputPaneHeight, value); }
    public GridLength ProjectFilesPaneWidth { get => _projectFilesPaneWidth; set { if (Set(ref _projectFilesPaneWidth, value)) Raise(nameof(LeftSidebarWidth)); } }
    public GridLength ScriptListPaneWidth { get => _scriptListPaneWidth; set { if (Set(ref _scriptListPaneWidth, value)) Raise(nameof(LeftSidebarWidth)); } }
    public GridLength LeftSidebarWidth
    {
        get => ActiveNavigationItem switch
        {
            "project" => ProjectFilesPaneWidth,
            "scripts" => ScriptListPaneWidth,
            "toolbox" => ToolboxPaneWidth,
            _ => new GridLength(0)
        };
        set
        {
            switch (ActiveNavigationItem)
            {
                case "project": ProjectFilesPaneWidth = value; break;
                case "scripts": ScriptListPaneWidth = value; break;
                case "toolbox": ToolboxPaneWidth = value; break;
            }
        }
    }
    public bool IsProjectFilesPaneVisible
    {
        get => _isProjectFilesPaneVisible;
        private set
        {
            if (!Set(ref _isProjectFilesPaneVisible, value)) return;
            RaiseLeftSidebarLayout();
        }
    }
    public bool IsScriptListPaneVisible
    {
        get => _isScriptListPaneVisible;
        private set
        {
            if (!Set(ref _isScriptListPaneVisible, value)) return;
            RaiseLeftSidebarLayout();
        }
    }
    public bool IsToolboxPaneVisible { get => _isToolboxPaneVisible; private set { if (Set(ref _isToolboxPaneVisible, value)) RaiseLeftSidebarLayout(); } }
    public bool IsPropertiesPaneVisible
    {
        get => _isPropertiesPaneVisible;
        private set
        {
            if (!Set(ref _isPropertiesPaneVisible, value)) return;
            Raise(nameof(PropertiesPaneMinWidth));
            Raise(nameof(IsPropertiesNavigationActive));
            Raise(nameof(IsAnyTopPanelOpen));
        }
    }
    public bool IsOutputPaneVisible
    {
        get => _isOutputPaneVisible;
        private set
        {
            if (!Set(ref _isOutputPaneVisible, value)) return;
            Raise(nameof(OutputPaneMinHeight));
            Raise(nameof(IsOutputNavigationActive));
            Raise(nameof(IsAnyTopPanelOpen));
        }
    }
    public string ActiveNavigationItem
    {
        get => _activeNavigationItem;
        private set
        {
            if (!Set(ref _activeNavigationItem, value)) return;
            Raise(nameof(IsProjectFilesNavigationActive));
            Raise(nameof(IsScriptListNavigationActive));
            Raise(nameof(IsToolboxNavigationActive));
            RaiseLeftSidebarLayout();
        }
    }
    public bool IsProjectFilesNavigationActive => ActiveNavigationItem == "project";
    public bool IsScriptListNavigationActive => ActiveNavigationItem == "scripts";
    public bool IsToolboxNavigationActive => ActiveNavigationItem == "toolbox";
    public bool IsPropertiesNavigationActive => IsPropertiesPaneVisible;
    public bool IsOutputNavigationActive => IsOutputPaneVisible;
    public bool IsHorizontalStepLayout { get => _isHorizontalStepLayout; private set => Set(ref _isHorizontalStepLayout, value); }
    public double PropertiesPaneMinWidth => IsPropertiesPaneVisible ? 220 : 0;
    public double OutputPaneMinHeight => IsOutputPaneVisible ? 120 : 0;
    public double LeftSidebarMinWidth => IsLeftSidebarVisible ? 190 : 0;
    public bool IsLeftSidebarVisible => IsProjectFilesPaneVisible || IsScriptListPaneVisible || IsToolboxPaneVisible;
    public bool IsAnyTopPanelOpen => IsLeftSidebarVisible || IsPropertiesPaneVisible || IsOutputPaneVisible;
    public ICommand NewCommand { get; private set; } = null!; public ICommand OpenCommand { get; private set; } = null!; public ICommand SaveCommand { get; private set; } = null!;
    public ICommand SaveAsCommand { get; private set; } = null!; public ICommand OpenSampleCommand { get; private set; } = null!; public ICommand RunCommand { get; private set; } = null!;
    public ICommand SwitchToRunnerCommand { get; private set; } = null!;
    public ICommand StartRecordingCommand { get; private set; } = null!;
    public ICommand StopRecordingCommand { get; private set; } = null!;
    public ICommand PauseResumeCommand { get; private set; } = null!; public ICommand StopCommand { get; private set; } = null!;
    public ICommand AddNodeCommand { get; private set; } = null!; public ICommand PickCoordinateCommand { get; private set; } = null!; public ICommand SelectProgramPathCommand { get; private set; } = null!;
    public ICommand NewScriptCommand { get; private set; } = null!;
    public ICommand SelectScriptCommand { get; private set; } = null!;
    public ICommand OpenScriptPropertiesCommand { get; private set; } = null!;
    public ICommand DeleteScriptCommand { get; private set; } = null!;
    public ICommand CopyProjectCommand { get; private set; } = null!;
    public ICommand PasteProjectCommand { get; private set; } = null!;
    public ICommand CopyScriptCommand { get; private set; } = null!;
    public ICommand PasteScriptCommand { get; private set; } = null!;
    public ICommand ToggleProjectFilesPaneCommand { get; private set; } = null!;
    public ICommand ToggleScriptListPaneCommand { get; private set; } = null!;
    public ICommand SettingsCommand { get; private set; } = null!;
    public ICommand HelpCommand { get; private set; } = null!;
    public ICommand ToggleToolboxPaneCommand { get; private set; } = null!;
    public ICommand TogglePropertiesPaneCommand { get; private set; } = null!;
    public ICommand ToggleOutputPaneCommand { get; private set; } = null!;
    public ICommand NavigatePaneCommand { get; private set; } = null!;
    public ICommand CloseTopPanelsCommand { get; private set; } = null!;
    public ICommand ArrangeCanvasCommand { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Settings = await _settingsStorage.LoadAsync(CancellationToken.None);
        Settings.CanvasAppearance = CanvasAppearanceBridge.PrepareForEditor(Settings.CanvasAppearance, _canvasBackgroundAssets);
        _canvasBackgroundAssets.DeleteUnused(
            CanvasAppearanceBridge.GetReferencedAssetIds(
                Settings.CanvasAppearance,
                Settings.CanvasAppearanceCustomPresets));
        ApplyPaneLayout();
        ApplyStepLayout();
        ProjectName = _session.Project.Metadata.Name;
        if (_editor.IsReady) await _editor.SendAsync(EditorProtocol.LoadScriptDocument, CreateEditorDocument(ActiveScript));
    }

    public Task LoadStartupProjectAsync(string path) =>
        LoadProjectAsync(path, rememberPath: true, markDirty: false);

    public async Task LoadDefaultProjectAsync()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "default-project.oss");
        if (!File.Exists(path))
        {
            _logger.LogWarning("默认项目模板不存在：{Path}", path);
            return;
        }
        await LoadProjectAsync(path, rememberPath: false, markDirty: false);
    }

    public bool CanClose()
    {
        if (!_runtimeLaunchInProgress
            && (_isRecordingStarting || _isRecordingFinalizing || _isProjectOperationInProgress))
            return false;
        if (_inputRecorder.IsRecording && !_dialogs.ConfirmDiscardRecording()) return false;
        if (!_runtimeLaunchInProgress
            && (_isRecordingStarting || _isRecordingFinalizing || _isProjectOperationInProgress))
            return false;
        if (!_runtimeLaunchInProgress && _session.HasUnsavedChanges && !_dialogs.ConfirmDiscardChanges()) return false;
        if (!_runtimeLaunchInProgress
            && (_isRecordingStarting || _isRecordingFinalizing || _isProjectOperationInProgress))
            return false;
        return true;
    }

    public async Task PrepareForCloseAsync()
    {
        StopActiveRecording();
        if (IsWorkflowActive())
        {
            using var stopTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await _runtime.StopRunAsync(stopTimeout.Token); }
            catch (Exception exception) { _logger.LogWarning(exception, "Runtime did not acknowledge stop before Desktop closed"); }
        }
        CaptureWindowSettings();
        CapturePaneLayout();
        PersistSettings();
        await WaitForPendingSettingsSavesAsync();
        CancelRecoverySchedule();
        await CloseCurrentSessionAsync();
    }

    private async void OnEditorMessage(object? sender, EditorMessage message)
    {
        try
        {
            switch (message.Type)
            {
                  case "editor_ready":
                      await _editor.SendAsync(EditorProtocol.LoadScriptDocument, CreateEditorDocument(ActiveScript));
                      await SyncCanvasAppearanceAsync(Settings.CanvasAppearance);
                      if (_editorReadOnlyRequested)
                          await SetEditorReadOnlyAsync(true);
                      break;
                  case "copy_node_assets":
                      await CopyNodeAssetsAsync(message.Payload);
                      break;
                  case "paste_node_assets":
                      await PasteNodeAssetsAsync(message.Payload);
                      break;
                  case "document_changed":
                      if (message.Payload.ValueKind == JsonValueKind.Object
                          && TryReadString(message.Payload, "projectId", out var projectId)
                          && projectId == _session.Project.Metadata.Id
                          && message.Payload.TryGetProperty("scriptId", out var changedScriptId)
                          && changedScriptId.GetString() == ActiveScriptId)
                      {
                          _session.Touch();
                          ScheduleRecoverySnapshot();
                      }
                      break;
                  case "editor_error":
                      _logger.LogError("Editor reported an error: {Payload}", message.Payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? "unknown" : message.Payload.GetRawText());
                      break;
                  case "node_selected": ReadSelection(message.Payload); break;
                  case "node_context_menu":
                      ReadSelection(message.Payload);
                      if (!IsPropertiesPaneVisible) TogglePropertiesPane();
                      break;
                  case "canvas_stats_changed":
                      ReadCanvasStats(message.Payload);
                      break;
                  case "canvas_preset_apply":
                      if (TryReadString(message.Payload, "presetId", out var presetId))
                          await ApplyCanvasPresetAsync(presetId);
                      break;
                  case "canvas_grid_visibility":
                      if (TryReadBoolean(message.Payload, "visible", out var visible))
                          await SetCanvasGridVisibilityAsync(visible);
                      break;
                  case "canvas_reset_appearance":
                      await ApplyCanvasPresetAsync(CanvasAppearanceDefaults.DefaultPresetId);
                      break;
                  case "open_canvas_appearance_settings":
                      await EditSettingsAsync(SettingsPage.CanvasAppearance);
                      break;
              }
        }
        catch (Exception ex) { _logger.LogError(ex, "处理编辑器消息失败"); }
    }

    private void ReadCanvasStats(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object) return;
        if (payload.TryGetProperty("nodeCount", out var nodeCount)
            && nodeCount.ValueKind == JsonValueKind.Number
            && nodeCount.TryGetInt32(out var nodeCountValue))
            CanvasNodeCount = nodeCountValue;
    }

    private static bool TryReadString(JsonElement payload, string propertyName, out string value)
    {
        value = string.Empty;
        if (payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.String) return false;
        value = property.GetString()?.Trim() ?? string.Empty;
        return value.Length > 0;
    }

    private static bool TryReadBoolean(JsonElement payload, string propertyName, out bool value)
    {
        value = false;
        if (payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty(propertyName, out var property)
            || property.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        value = property.GetBoolean();
        return true;
    }

    private void ReadSelection(JsonElement payload)
    {
        if (payload.ValueKind == JsonValueKind.Null || payload.ValueKind == JsonValueKind.Undefined) { SelectedNode = null; IsScriptPropertiesVisible = false; return; }
        if (payload.TryGetProperty("scriptId", out var selectedScriptId)
            && selectedScriptId.ValueKind == JsonValueKind.String
            && !string.Equals(selectedScriptId.GetString(), ActiveScriptId, StringComparison.Ordinal))
            return;
        IsScriptPropertiesVisible = false;
        var data = payload.GetProperty("data");
        var selected = new SelectedNodeViewModel { Id = payload.GetProperty("nodeId").GetString()!, Type = payload.GetProperty("nodeType").GetString()!, DisplayName = data.GetProperty("displayName").GetString() ?? string.Empty };
        selected.SetChangedHandler(OnSelectedNodeEditorChanged);
        if (data.TryGetProperty("parameters", out var parameters))
        {
            foreach (var property in parameters.EnumerateObject())
            {
                var displayValue = DisplayValue(property.Value);
                var value = property.Name switch
                {
                    "coordinateMode" => displayValue,
                    _ => displayValue
                };
                selected.Parameters.Add(new(property.Name, value, property.Value.ValueKind, OnSelectedNodeEditorChanged));
            }
        }
        if (selected.SupportsCoordinateMode && !selected.Parameters.Any(parameter => parameter.Name == "coordinateMode"))
            selected.Parameters.Insert(0, new("coordinateMode", "followScript", JsonValueKind.String, OnSelectedNodeEditorChanged));
        if (selected.Type == NodeTypes.ImageCondition && !selected.Parameters.Any(parameter => parameter.Name == "imageSearchMode"))
            selected.Parameters.Insert(selected.Parameters.Any(parameter => parameter.Name == "coordinateMode") ? 1 : 0, new("imageSearchMode", "fixed", JsonValueKind.String, OnSelectedNodeEditorChanged));
        if (selected.Type == NodeTypes.ImageCondition && !selected.Parameters.Any(parameter => parameter.Name == "imageMatchEngine"))
            selected.Parameters.Add(new("imageMatchEngine", "custom", JsonValueKind.String, OnSelectedNodeEditorChanged));
        if (selected.Type == NodeTypes.OcrCondition && !selected.Parameters.Any(parameter => parameter.Name == "textSearchMode"))
            selected.Parameters.Insert(selected.Parameters.Any(parameter => parameter.Name == "coordinateMode") ? 1 : 0, new("textSearchMode", "fixed", JsonValueKind.String, OnSelectedNodeEditorChanged));
        if (selected.Type == NodeTypes.OcrCondition && !selected.Parameters.Any(parameter => parameter.Name == "ocrEngine"))
            selected.Parameters.Add(new("ocrEngine", "gemini", JsonValueKind.String, OnSelectedNodeEditorChanged));
        if (selected.IsDetectorCondition)
        {
            var confidenceName = selected.Type == NodeTypes.ColorCondition ? "minMatchRatio" : "matchThreshold";
            var defaultConfidence = selected.Type == NodeTypes.ColorCondition ? "1" : selected.Type == NodeTypes.OcrCondition ? "0.8" : "0.95";
            if (!selected.Parameters.Any(parameter => parameter.Name == confidenceName))
                selected.Parameters.Add(new(confidenceName, defaultConfidence, JsonValueKind.Number, OnSelectedNodeEditorChanged));
        }
        SelectedNode = selected;
    }

    private void OnSelectedNodeEditorChanged()
    {
        SelectedNode?.RefreshParameterViews();
        if (!_suppressSelectedNodeUpdates)
            ObserveTask(UpdateSelectedNodeAsync(), "更新节点属性失败");
    }

    private async Task UpdateSelectedNodeAsync()
    {
        if (SelectedNode is null) return;
        if (!NodeParameterCodec.TryParse(SelectedNode.Parameters, out var parameters, out _)) return;

        await _editor.SendAsync("update_node_data", new { projectId = _session.Project.Metadata.Id, scriptId = ActiveScriptId, nodeId = SelectedNode.Id, data = new { displayName = SelectedNode.DisplayName, parameters } });
    }

    private async Task PickCoordinateAsync()
    {
        if (SelectedNode is null) return;
        var mode = _coordinatePickMode.Select();
        if (mode is null) return;

        WindowInfo? window = null;
        if (mode == CoordinatePickMode.Window)
        {
            window = _windowSelection.SelectWindow();
            if (window is null) return;
        }

        if (SelectedNode.Type == NodeTypes.ColorCondition)
        {
            await PickColorAsync(mode.Value, window);
            return;
        }

        if (SelectedNode.Type == NodeTypes.ImageCondition)
        {
            await PickImageAsync(mode.Value, window);
            return;
        }

        if (SelectedNode.Type == NodeTypes.OcrCondition)
        {
            await PickOcrRegionAsync(mode.Value, window);
            return;
        }

        var first = await PickCoordinateAsync(mode.Value, window);
        if (first is null) return;
        CoordinatePickResult? second = null;
        if (SelectedNode.Type == NodeTypes.MouseDrag)
        {
            second = await PickCoordinateAsync(mode.Value, window);
            if (second is null) return;
        }

        await ApplySelectedNodeChangesAsync(() =>
        {
            SetParameter("coordinateMode", mode == CoordinatePickMode.Screen ? "absolute" : "relative");
            if (second is not null)
            {
                SetParameter("startX", first.X); SetParameter("startY", first.Y);
                SetParameter("endX", second.X); SetParameter("endY", second.Y);
            }
            else
            {
                SetParameter("x", first.X); SetParameter("y", first.Y);
            }
        });
    }

    private async Task SelectProgramPathAsync()
    {
        if (SelectedNode?.CanPickProgramPath != true) return;

        var currentPath = SelectedNode.GetParameterValue("path", string.Empty);
        var initialDirectory = Path.GetDirectoryName(currentPath);
        var path = _dialogs.OpenProgram(initialDirectory);
        if (path is null) return;

        await ApplySelectedNodeChangesAsync(() => SetParameter("path", path));
    }

    private async Task PickColorAsync(CoordinatePickMode mode, WindowInfo? window)
    {
        WindowBounds? bounds = window is null ? null : _windows.GetWindowBounds(window.Handle);
        var result = await _colorPicker.PickAsync(bounds);
        if (result is null) return;

        var x = mode == CoordinatePickMode.Screen ? result.X : result.X - bounds!.Left;
        var y = mode == CoordinatePickMode.Screen ? result.Y : result.Y - bounds!.Top;
        await ApplySelectedNodeChangesAsync(() =>
        {
            SetParameter("coordinateMode", mode == CoordinatePickMode.Screen ? "absolute" : "relative");
            SetParameter("x", x);
            SetParameter("y", y);
            if (result.Color is not null) SetParameter("targetColor", result.Color);
        });
    }

    private async Task PickImageAsync(CoordinatePickMode mode, WindowInfo? window)
    {
        WindowBounds? bounds = window is null ? null : _windows.GetWindowBounds(window.Handle);
        CaptureRegion region;
        string assetId;

        try
        {
            if (await _rectanglePicker.PickAndCaptureAsync(bounds) is not { } selection) return;

            region = selection.Region;
            var png = await _imageCapture.EncodePngAsync(selection.Frame);
            var asset = await _session.Assets.CreateAsync(
                $"{ActiveScript.Identity.Name} 图片模板 {DateTime.Now:HH:mm:ss}",
                "imageTemplate",
                png,
                CancellationToken.None);
            SyncProjectAssets();
            assetId = asset.Id;
            _session.Touch();
            ScheduleRecoverySnapshot();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "保存图判断模板截图失败");
            _dialogs.ShowError($"保存截图失败：{exception.Message}");
            return;
        }

        var x = mode == CoordinatePickMode.Screen ? region.X : region.X - bounds!.Left;
        var y = mode == CoordinatePickMode.Screen ? region.Y : region.Y - bounds!.Top;
        await ApplySelectedNodeChangesAsync(() =>
        {
            SetParameter("coordinateMode", mode == CoordinatePickMode.Screen ? "absolute" : "relative");
            SetParameter("x", x);
            SetParameter("y", y);
            SetParameter("width", region.Width);
            SetParameter("height", region.Height);
            SetParameter("imageAssetId", assetId);
        });
    }

    private async Task PickOcrRegionAsync(CoordinatePickMode mode, WindowInfo? window)
    {
        WindowBounds? bounds = window is null ? null : _windows.GetWindowBounds(window.Handle);
        if (await _rectanglePicker.PickAsync(bounds) is not { } region) return;

        var x = mode == CoordinatePickMode.Screen ? region.X : region.X - bounds!.Left;
        var y = mode == CoordinatePickMode.Screen ? region.Y : region.Y - bounds!.Top;
        await ApplySelectedNodeChangesAsync(() =>
        {
            SetParameter("coordinateMode", mode == CoordinatePickMode.Screen ? "absolute" : "relative");
            SetParameter("x", x);
            SetParameter("y", y);
            SetParameter("width", region.Width);
            SetParameter("height", region.Height);
        });
    }

    private Task<CoordinatePickResult?> PickCoordinateAsync(CoordinatePickMode mode, WindowInfo? window)
    {
        return mode == CoordinatePickMode.Window && window is not null
            ? _relativeCoordinatePicker.PickAsync(window)
            : _coordinatePicker.PickAsync();
    }

    private async Task ApplySelectedNodeChangesAsync(Action changes)
    {
        _suppressSelectedNodeUpdates = true;
        try { changes(); }
        finally { _suppressSelectedNodeUpdates = false; }
        await UpdateSelectedNodeAsync();
    }

    private void SetParameter(string name, int value)
    {
        var item = SelectedNode!.Parameters.FirstOrDefault(p => p.Name == name);
        if (item is null) SelectedNode.Parameters.Add(new(name, value.ToString(CultureInfo.InvariantCulture), JsonValueKind.Number, OnSelectedNodeEditorChanged)); else item.Value = value.ToString(CultureInfo.InvariantCulture);
    }

    private void SetParameter(string name, string value)
    {
        var item = SelectedNode!.Parameters.FirstOrDefault(p => p.Name == name);
        if (item is null) SelectedNode.Parameters.Add(new(name, value, JsonValueKind.String, OnSelectedNodeEditorChanged)); else item.Value = value;
    }

    private async Task NewAsync()
    {
        if (_session.HasUnsavedChanges && !_dialogs.ConfirmDiscardChanges()) return;
        var candidate = ProjectFactory.CreateSession();
        try
        {
            await ImportEditorDocumentAsync(EditorDocumentMapper.Create(candidate.Project, candidate.ActiveScript!, candidate.Revision));
            await CloseCurrentSessionAsync();
        }
        catch
        {
            candidate.Dispose();
            throw;
        }
        _session = candidate;
        RefreshScripts();
        RefreshScriptSettings();
        RefreshSessionState();
        SelectedNode = null;
        IsScriptPropertiesVisible = false;
        if (IsProjectFilesPaneVisible) ToggleProjectFilesPane();
    }

    private async Task CopyProjectAsync()
    {
        var project = await CommitActiveEditorAsync();
        SyncProjectAssets();
        var storeSnapshot = _session.Assets.ExportSnapshot();
        var blobs = storeSnapshot.Blobs.ToDictionary(blob => blob.ContentHash, StringComparer.Ordinal);
        var assets = new List<CopiedAsset>();
        foreach (var asset in project.Assets)
        {
            if (!blobs.TryGetValue(asset.ContentHash, out var blob)) continue;
            assets.Add(new CopiedAsset(
                new ProjectAsset
                {
                    Id = asset.Id,
                    Name = asset.Name,
                    Type = asset.Type,
                    ContentHash = asset.ContentHash,
                    Format = asset.Format,
                    SizeBytes = asset.SizeBytes,
                    Width = asset.Width,
                    Height = asset.Height
                },
                blob.Content.ToArray()));
        }
        _copiedProject = new CopiedProjectPackage(ProjectJson.Clone(project), assets, ActiveScriptId);
        RaiseCommandStates();
        _logger.LogInformation("已复制项目 {ProjectName}", project.Metadata.Name);
    }

    private async Task PasteProjectAsync()
    {
        if (_copiedProject is null) return;
        if (_session.HasUnsavedChanges && !_dialogs.ConfirmDiscardChanges()) return;
        var package = _copiedProject;
        var project = ProjectJson.Clone(package.Project);
        var now = DateTimeOffset.UtcNow;
        project.Metadata.Id = PersistentIds.NewProjectId();
        project.Metadata.Name = CreateProjectCopyName(project.Metadata.Name);
        project.Metadata.CreatedAt = now;
        project.Metadata.UpdatedAt = now;

        if (project.Scripts.Count == 0)
            throw new InvalidDataException("复制的项目不包含脚本。");
        var copiedStore = new ProjectAssetStore();
        try
        {
            var assetIdMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var copiedAsset in package.Assets)
            {
                var restored = copiedStore.CopyAsset(copiedAsset.Asset, copiedAsset.Content);
                assetIdMap[copiedAsset.Asset.Id] = restored.Id;
            }
            var activeScriptId = RegenerateCopiedProjectIds(project, package.ActiveScriptId, assetIdMap);
            project.Assets = copiedStore.Assets.ToList();
            var candidateSession = new ProjectSession(project, copiedStore, filePath: null, revision: 1, savedRevision: 0);
            var activeScript = project.FindScript(activeScriptId) ?? project.Scripts[0];
            candidateSession.SelectScript(activeScript.Identity.Id);
            var document = EditorDocumentMapper.Create(project, activeScript, candidateSession.Revision);
            await ImportEditorDocumentAsync(document);
            await CloseCurrentSessionAsync();
            _session = candidateSession;
            copiedStore = null!;
            SelectedNode = null;
            IsScriptPropertiesVisible = false;
            RefreshScripts();
            RefreshScriptSettings();
            ProjectName = project.Metadata.Name;
            Raise(nameof(CurrentFileName));
            Raise(nameof(CurrentPathText));
            _logger.LogInformation("已粘贴项目副本 {ProjectName}", project.Metadata.Name);
            if (IsProjectFilesPaneVisible) ToggleProjectFilesPane();
        }
        finally
        {
            copiedStore?.Dispose();
        }
    }

    private async Task OpenAsync()
    {
        if (_session.HasUnsavedChanges && !_dialogs.ConfirmDiscardChanges()) return;
        var path = _dialogs.OpenProject(Settings.DefaultProjectDirectory); if (path is null) return;
        await LoadProjectAsync(path);
    }

    private async Task OpenSampleAsync()
    {
        if (_session.HasUnsavedChanges && !_dialogs.ConfirmDiscardChanges()) return;
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "basic-example.oss");
        if (!File.Exists(path)) { _dialogs.ShowError("找不到示例项目文件。"); return; }
        await LoadProjectAsync(path, false);
    }

    private async Task LoadProjectAsync(
        string path,
        bool rememberPath = true,
        bool markDirty = false)
    {
        var reopening = rememberPath && string.Equals(Path.GetFullPath(path), _session.FilePath, StringComparison.OrdinalIgnoreCase);
        var sessionId = reopening ? _session.SessionId : Guid.NewGuid().ToString("N");
        OpenedProject? opened = null;
        try
        {
            opened = rememberPath
                ? await _storage.OpenProjectAsync(path, sessionId, CancellationToken.None)
                : await _storage.LoadProjectAsync(path, CancellationToken.None);
            var revision = 1L;
            var dirty = markDirty || opened.RecoveredFromBackup;
            if (!rememberPath)
            {
                opened.Project.Metadata.Id = PersistentIds.NewProjectId();
                opened.Project.Metadata.CreatedAt = opened.Project.Metadata.UpdatedAt = DateTimeOffset.UtcNow;
            }
            else if (!reopening && !markDirty)
            {
                try
                {
                    var recovery = await _recovery.FindRecoveryAsync(path, CancellationToken.None);
                    if (recovery is not null)
                    {
                        var recovered = await _storage.LoadProjectAsync(recovery.RecoveryPath, CancellationToken.None);
                        if (recovered.Project.Metadata.Id == opened.Project.Metadata.Id
                            && recovered.UpdatedAt == recovery.SavedAt && !recovered.RecoveredFromBackup)
                        {
                            opened.Assets.Dispose();
                            opened = recovered with { FilePath = opened.FilePath };
                            revision = recovery.Revision;
                            dirty = true;
                            _logger.LogWarning("已恢复 {Path} 的未保存恢复快照", path);
                        }
                        else recovered.Assets.Dispose();
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
                {
                    _logger.LogWarning(ex, "恢复快照不可用，继续打开正式项目 {Path}", path);
                }
            }
            var session = new ProjectSession(opened.Project, opened.Assets, rememberPath ? opened.FilePath : null,
                sessionId, revision, dirty ? 0 : revision);
            if (opened.RecoveredFromBackup) _logger.LogWarning("项目 {Path} 主文件无效，已从 .bak 恢复", path);
            if (_editor.IsReady)
                await ImportEditorDocumentAsync(EditorDocumentMapper.Create(session.Project, session.ActiveScript!, revision));
            await CloseCurrentSessionAsync(keepOwnership: reopening);
            _session = session;
            opened = null;
            RefreshScripts();
            RefreshScriptSettings();
            RefreshSessionState();
            SelectedNode = null;
            IsScriptPropertiesVisible = false;
            _logger.LogInformation("已打开项目 {Path}", path);
            if (IsProjectFilesPaneVisible) ToggleProjectFilesPane();
        }
        catch (Exception ex) { ReportOperationError(ex, "打开项目失败"); }
        finally
        {
            if (opened is not null)
            {
                opened.Assets.Dispose();
                if (rememberPath && !reopening) await _storage.ReleaseProjectAsync(opened.FilePath, sessionId);
            }
        }
    }

    private async Task SaveAsync(bool saveAs)
    {
        try
        {
            var project = await CommitActiveEditorAsync();
            SyncProjectAssets();
            var path = ResolveSavePath(saveAs);
            if (path is null) return;
            var revision = _session.Revision;
            _session.BeginSave();
            try
            {
                var receipt = await _storage.SaveProjectAsync(
                    new ProjectSaveRequest(_session.SessionId, path, revision, project, _session.Assets),
                    CancellationToken.None);
                var previousOwnedPath = _session.FilePath;
                _session.MarkSaved(receipt.Revision, receipt.FilePath);
                CancelRecoverySchedule();
                await WaitForRecoveryTaskAsync();
                if (previousOwnedPath is not null
                    && !string.Equals(previousOwnedPath, receipt.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    await _recovery.DeleteRecoveryAsync(previousOwnedPath, CancellationToken.None);
                    await _storage.ReleaseProjectAsync(previousOwnedPath, _session.SessionId);
                }
                await _recovery.DeleteRecoveryAsync(receipt.FilePath, CancellationToken.None);
                RefreshSessionState();
                if (_session.HasUnsavedChanges) ScheduleRecoverySnapshot();
            }
            catch
            {
                _session.CancelSave();
                throw;
            }
        }
        catch (Exception ex) { ReportOperationError(ex, "保存项目失败"); }
    }

    private async Task RunAsync()
    {
        try
        {
            var project = await CommitActiveEditorAsync();
            SyncProjectAssets();
            _failedExecutionNodes.Clear();
            await _editor.SendAsync("clear_execution_state");
            var snapshot = await CreateExecutionSnapshotAsync(project);
            if (!await ValidateForRunAsync(snapshot)) return;
            await ExecuteWorkflowAsync(snapshot, Guid.NewGuid().ToString("N"));
        }
        catch (Exception ex) { ReportOperationError(ex, "运行失败"); }
        finally { await FinishRunAsync(); }
    }

    private async Task SwitchToRunnerAsync()
    {
        if (IsWorkflowActive()) return;

        try
        {
            var project = await CommitActiveEditorAsync();
            SyncProjectAssets();
            var snapshot = await CreateExecutionSnapshotAsync(project);
            if (!await ValidateForRunAsync(snapshot)) return;
            if (_session.HasUnsavedChanges || _session.FilePath is null)
            {
                await SaveAsync(false);
                if (_session.HasUnsavedChanges || _session.FilePath is null) return;
            }
            await _runtimeLauncher.LaunchAsync(_session.FilePath, _session.FilePath, ActiveScriptId, CancellationToken.None);
            _runtimeLaunchInProgress = true;
            await PrepareForCloseAsync();
            if (Application.Current is App app)
                await app.ShutdownHostAsync();
            Application.Current?.Shutdown();
        }
        catch (Exception exception)
        {
            ReportOperationError(exception, "切换到运行器失败");
        }
    }

    private Task TogglePauseResumeAsync() => _runtimeState switch
    {
        WorkflowExecutionState.Running => _runtime.PauseRunAsync(),
        WorkflowExecutionState.Paused => _runtime.ResumeRunAsync(),
        _ => Task.CompletedTask,
    };

    private async Task AddNodeAsync(ToolboxItem? item)
    {
        if (item is null) return;
        await _editor.SendAsync("add_node", new { nodeType = item.Type });
        if (IsToolboxPaneVisible) CloseTopPanels();
    }

    private async Task StartRecordingAsync()
    {
        if (IsRecording || IsWorkflowActive()) return;
        var mode = _coordinatePickMode.Select();
        if (mode is null) return;

        WindowInfo? window = null;
        if (mode == CoordinatePickMode.Window)
        {
            window = _windowSelection.SelectWindow();
            if (window is null) return;
        }

        _isRecordingStarting = true;
        Interlocked.Exchange(ref _recordedActionCount, 0);
        RaiseRecordingState();
        Exception? failure = null;
        try
        {
            await SetEditorReadOnlyAsync(true);
            await CommitActiveEditorAsync();
            _recordingScope = mode == CoordinatePickMode.Window
                ? InputRecordingScope.Window
                : InputRecordingScope.Screen;
            _recordingWindow = window;
            _recordingScriptId = ActiveScript.Identity.Id;
            _recordingTargetEndNodeId = ResolveRecordingTargetEndNodeId();
            _inputRecorder.Start(new InputRecordingOptions
            {
                Scope = _recordingScope,
                TargetWindowHandle = window?.Handle ?? nint.Zero
            });
            _logger.LogInformation(
                "已开始录制键鼠操作，范围：{RecordingScope}；按 F7 停止录制。",
                RecordingScopeLabel());
        }
        catch (Exception exception) { failure = exception; }
        finally
        {
            _isRecordingStarting = false;
            try
            {
                if (!_inputRecorder.IsRecording && _editorReadOnlyRequested)
                    await SetEditorReadOnlyAsync(false);
            }
            catch (Exception unlockException)
            {
                _logger.LogError(unlockException, "录制启动失败后恢复编辑器只读状态失败");
                failure ??= unlockException;
            }
            finally
            {
                if (!_inputRecorder.IsRecording) ClearRecordingContext();
                RaiseRecordingState();
            }
        }
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private async Task StopRecordingAsync()
    {
        if (!_inputRecorder.IsRecording || _isRecordingFinalizing) return;
        _isRecordingFinalizing = true;
        RaiseRecordingState();
        Exception? failure = null;
        try
        {
            var actions = _inputRecorder.Stop();
            Interlocked.Exchange(ref _recordedActionCount, actions.Count);
            Raise(nameof(RecordingStatusText));
            if (actions.Count == 0)
            {
                _logger.LogInformation("录制结束，未捕获到可回放操作，当前脚本未发生变化。");
            }
            else
            {
                if (_recordingScriptId is null
                    || _recordingTargetEndNodeId is null
                    || ActiveScript.Identity.Id != _recordingScriptId)
                    throw new InvalidOperationException("录制期间当前脚本发生变化，无法安全追加录制步骤。");

                var current = ActiveScript;
                var candidate = RecordedScriptFactory.Append(
                    current,
                    actions,
                    new RecordedScriptAppendOptions
                    {
                        TargetEndNodeId = _recordingTargetEndNodeId,
                        Scope = _recordingScope,
                        WindowTitle = _recordingWindow?.Title,
                        RecordWaitTime = Settings.RecordWaitTimeDuringRecording,
                        MergeKeyboardInput = Settings.MergeContinuousKeyboardInput
                    });
                await ImportEditorDocumentAsync(EditorDocumentMapper.Create(_session.Project, candidate, _session.Revision));
                var scriptIndex = _session.Project.Scripts.FindIndex(script => script.Identity.Id == current.Identity.Id);
                if (scriptIndex < 0)
                    throw new InvalidOperationException("找不到录制开始时的当前脚本。");
                _session.Project.Scripts[scriptIndex] = candidate;
                _session.Touch();
                ScheduleRecoverySnapshot();
                RefreshScripts();
                RefreshScriptSettings();
                SelectedNode = null;
                _logger.LogInformation(
                    "录制完成，已向当前脚本 {ScriptName} 追加 {ActionCount} 个操作，范围：{RecordingScope}。",
                    candidate.Identity.Name,
                    actions.Count,
                    RecordingScopeLabel());
            }
        }
        catch (Exception exception)
        {
            failure = exception;
            _logger.LogError(
                exception,
                "录制步骤未能追加到当前脚本，原脚本保持不变。");
        }
        finally
        {
            try
            {
                await SetEditorReadOnlyAsync(false);
            }
            catch (Exception unlockException)
            {
                _logger.LogError(unlockException, "录制结束后恢复编辑器只读状态失败");
                failure ??= unlockException;
            }
            finally
            {
                ClearRecordingContext();
                _isRecordingFinalizing = false;
                RaiseRecordingState();
            }
        }
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private string ResolveRecordingTargetEndNodeId()
    {
        var endNodes = ActiveScript.Workflow.Nodes
            .Where(node => node.Type == NodeTypes.End)
            .ToArray();
        var selectedEnd = SelectedNode?.Type == NodeTypes.End
            ? endNodes.FirstOrDefault(node => node.Id == SelectedNode.Id)
            : null;
        var target = selectedEnd ?? (endNodes.Length == 1 ? endNodes[0] : null);
        if (target is null)
            throw new InvalidOperationException(
                endNodes.Length == 0
                    ? "当前脚本没有结束节点，无法追加录制步骤。"
                    : "当前脚本有多个结束节点，请先在画布中选中要追加录制步骤的结束节点。");
        if (!ActiveScript.Workflow.Edges.Any(edge => edge.Target == target.Id))
            throw new InvalidOperationException("选中的结束节点没有输入连接，无法追加录制步骤。");
        return target.Id;
    }

    private string RecordingScopeLabel() =>
        _recordingScope == InputRecordingScope.Window
            ? $"窗口：{_recordingWindow?.Title ?? "未知窗口"}"
            : "整个屏幕";

    private void ClearRecordingContext()
    {
        _recordingScope = InputRecordingScope.Screen;
        _recordingWindow = null;
        _recordingScriptId = null;
        _recordingTargetEndNodeId = null;
    }

    private async Task NewScriptAsync()
    {
        await CommitActiveEditorAsync();
        var name = CreateScriptName();
        var script = ProjectFactory.CreateScript(name, PersistentIds.NewScriptId());
        await ImportEditorDocumentAsync(CreateEditorDocument(script));
        _session.Project.Scripts.Add(script);
        _session.SelectScript(script.Identity.Id);
        _session.Touch();
        ScheduleRecoverySnapshot();
        RefreshScripts();
        RefreshScriptSettings();
        SelectedNode = null;
        IsScriptPropertiesVisible = true;
        if (IsScriptListPaneVisible) ToggleScriptListPane();
    }

    private async Task CopyNodeAssetsAsync(JsonElement payload)
    {
        _nodeClipboard = null;
        if (!TryReadString(payload, "clipboardId", out var id)
            || !TryReadString(payload, "projectId", out var projectId) || projectId != _session.Project.Metadata.Id
            || !payload.TryGetProperty("assetIds", out var ids) || ids.ValueKind != JsonValueKind.Array) return;

        var session = _session;
        var metadata = session.Assets.Assets.ToDictionary(asset => asset.Id, StringComparer.Ordinal);
        var assets = new List<CopiedAsset>();
        foreach (var assetId in ids.EnumerateArray().Select(item => item.GetString()).Distinct())
        {
            if (assetId is null || !metadata.TryGetValue(assetId, out var asset)) continue;
            var resolved = await session.Assets.ResolveAsync(assetId, CancellationToken.None);
            if (resolved is not null) assets.Add(new(asset, resolved.Content.ToArray()));
        }
        if (_session == session) _nodeClipboard = (id, projectId, assets);
    }

    private async Task PasteNodeAssetsAsync(JsonElement payload)
    {
        if (_nodeClipboard is not { } package || !IsProjectEditingEnabled
            || !TryReadString(payload, "clipboardId", out var clipboardId) || clipboardId != package.Id
            || !TryReadString(payload, "projectId", out var projectId) || projectId != _session.Project.Metadata.Id
            || !TryReadString(payload, "scriptId", out var scriptId) || scriptId != ActiveScriptId) return;
        var assetIds = ImportCopiedAssets(package.Assets, package.ProjectId == projectId);
        if (assetIds.Count > 0)
        {
            _session.Touch();
            ScheduleRecoverySnapshot();
        }
        await _editor.SendAsync("node_assets_ready", new { clipboardId, projectId, scriptId, assetIds });
    }

    private Dictionary<string, string> ImportCopiedAssets(IEnumerable<CopiedAsset> resources, bool sameProject)
    {
        var existing = _session.Assets.Assets.Select(asset => asset.Id).ToHashSet(StringComparer.Ordinal);
        var copied = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var resource in resources)
        {
            if (sameProject && existing.Contains(resource.Asset.Id)) continue;
            copied[resource.Asset.Id] = _session.Assets.CopyAsset(resource.Asset, resource.Content).Id;
        }
        SyncProjectAssets();
        return copied;
    }

    private async Task CopyScriptAsync(ScriptListItem? item)
    {
        if (item is null) return;
        await CommitActiveEditorAsync();
        var script = _session.Project.FindScript(item.Id);
        if (script is null) return;
        var resources = new List<CopiedAsset>();
        foreach (var assetId in ProjectAssetReferences.Find(script.Workflow))
        {
            var resolved = await _session.Assets.ResolveAsync(assetId, CancellationToken.None);
            if (resolved is null) continue;
            var metadata = _session.Project.Assets.FirstOrDefault(asset => asset.Id == assetId);
            if (metadata is null) continue;
            resources.Add(new CopiedAsset(ProjectJson.Clone(metadata), resolved.Content.ToArray()));
        }
        _copiedScript = new CopiedScriptPackage(
            ProjectJson.Clone(script),
            resources,
            _session.Project.Metadata.Id,
            script.Identity.Id);
        RaiseCommandStates();
        _logger.LogInformation("已复制脚本 {ScriptName}", script.Identity.Name);
    }

    private async Task PasteScriptAsync()
    {
        if (_copiedScript is null) return;
        await CommitActiveEditorAsync();
        var package = _copiedScript;
        var script = ProjectJson.Clone(package.Script);
        var isSameProject = string.Equals(package.SourceProjectId, _session.Project.Metadata.Id, StringComparison.Ordinal);
        var newScriptId = PersistentIds.NewScriptId();
        var nodeIdMap = RegenerateCopiedScriptIds(script, newScriptId);
        RewriteCopiedScriptJumps(
            script,
            package.SourceScriptId,
            newScriptId,
            isSameProject,
            nodeIdMap);
        var copiedResources = ImportCopiedAssets(package.Resources, isSameProject);
        foreach (var node in script.Workflow.Nodes)
            foreach (var (name, value) in node.Data.Parameters.ToArray())
                if (name.EndsWith("AssetId", StringComparison.OrdinalIgnoreCase)
                    && value.ValueKind == JsonValueKind.String
                    && value.GetString() is { } oldAssetId
                    && copiedResources.TryGetValue(oldAssetId, out var newAssetId))
                    node.Data.Parameters[name] = ProjectJson.Element(newAssetId);

        script.Identity.Name = CreateScriptCopyName(script.Identity.Name);
        try
        {
            await ImportEditorDocumentAsync(CreateEditorDocument(script));
        }
        catch
        {
            foreach (var id in copiedResources.Values) _session.Assets.Delete(_session.Project, id);
            SyncProjectAssets();
            throw;
        }
        _session.Project.Scripts.Add(script);
        _session.SelectScript(script.Identity.Id);
        _session.Touch();
        ScheduleRecoverySnapshot();
        RefreshScripts();
        RefreshScriptSettings();
        SelectedNode = null;
        IsScriptPropertiesVisible = true;
        _logger.LogInformation("已粘贴脚本副本 {ScriptName}", script.Identity.Name);
    }

    private async Task SelectScriptAsync(ScriptListItem? item)
    {
        if (item is null) return;
        if (item.Id == ActiveScriptId)
        {
            SelectedNode = null;
            IsScriptPropertiesVisible = true;
            if (IsScriptListPaneVisible) ToggleScriptListPane();
            return;
        }
        await CommitActiveEditorAsync();
        var script = _session.Project.FindScript(item.Id);
        if (script is null) return;

        // 编辑器确认目标脚本导入成功后再切换活动状态，避免模型与画布错位。
        await ImportEditorDocumentAsync(EditorDocumentMapper.Create(_session.Project, script, _session.Revision));
        _session.SelectScript(script.Identity.Id);
        RefreshScripts();
        RefreshScriptSettings();
        SelectedNode = null;
        IsScriptPropertiesVisible = true;
        if (IsScriptListPaneVisible) ToggleScriptListPane();
    }

    private async Task OpenScriptPropertiesAsync(ScriptListItem? item)
    {
        if (item is null) return;
        await SelectScriptAsync(item);
        SelectedNode = null;
        IsScriptPropertiesVisible = true;
        if (!IsPropertiesPaneVisible) TogglePropertiesPane();
    }

    private async Task DeleteScriptAsync(ScriptListItem? item)
    {
        if (item is null) return;
        if (_session.Project.Scripts.Count <= 1) { _dialogs.ShowError("项目至少需要保留一个脚本。"); return; }
        await CommitActiveEditorAsync();
        var index = _session.Project.Scripts.FindIndex(script => script.Identity.Id == item.Id);
        if (index < 0) return;
        var deletingActive = item.Id == ActiveScriptId;
        if (deletingActive)
        {
            var next = _session.Project.Scripts[index + 1 < _session.Project.Scripts.Count ? index + 1 : index - 1];
            await ImportEditorDocumentAsync(CreateEditorDocument(next));
            _session.SelectScript(next.Identity.Id);
            RefreshScriptSettings();
            SelectedNode = null;
            IsScriptPropertiesVisible = false;
        }
        _session.Project.Scripts.RemoveAt(index);
        RefreshScripts();
        SyncProjectAssets();
        _session.Touch();
        ScheduleRecoverySnapshot();
    }

    private async Task<Project> CommitActiveEditorAsync(CancellationToken cancellationToken = default)
    {
        var session = _session;
        var script = ActiveScript;
        var revision = session.Revision;
        var snapshot = await _editor.RequestAsync<EditorScriptDocument>(
            EditorProtocol.RequestExportScriptDocument,
            new { projectId = session.Project.Metadata.Id, scriptId = script.Identity.Id, revision }, cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (session != _session || session.ActiveScript != script || snapshot.Revision != revision)
            throw new InvalidOperationException("导出期间项目或脚本已切换。");
        if (EditorDocumentMapper.Apply(snapshot, script, _session.Project.Metadata.Id, script.Identity.Id))
        {
            _session.Touch();
            if (cancellationToken == default) ScheduleRecoverySnapshot();
            RefreshScripts();
        }
        return _session.Project;
    }

    private async Task SetEditorReadOnlyAsync(bool readOnly)
    {
        _editorReadOnlyRequested = readOnly;
        var response = await _editor.RequestAsync<EditorReadOnlyResponse>(
            "request_set_editor_readonly",
            new { readOnly });
        if (!response.Success || response.ReadOnly != readOnly)
            throw new InvalidOperationException(response.Error ?? "编辑器未确认只读状态。");
    }

    private async Task ImportEditorDocumentAsync(EditorScriptDocument snapshot)
    {
        var response = await _editor.RequestAsync<EditorOperationResponse>(
            EditorProtocol.RequestLoadScriptDocument,
            snapshot);
        if (!response.Success || response.ScriptId != snapshot.ScriptId)
            throw new InvalidOperationException(response.Error ?? "编辑器未确认工作流导入。");
    }

    private async Task EditSettingsAsync(SettingsPage initialPage = SettingsPage.General)
    {
        CapturePaneLayout();
        if (!_dialogs.EditSettings(Settings, PreviewCanvasAppearance, initialPage)) return;
        ApplyPaneVisibility();
        ApplyStepLayout();
        await _settingsStorage.SaveAsync(Settings, CancellationToken.None);
        await SyncCanvasAppearanceAsync(Settings.CanvasAppearance);
    }

    private void PreviewCanvasAppearance(CanvasAppearance appearance) =>
        ObserveTask(SyncCanvasAppearanceAsync(appearance), "同步画布外观预览失败");

    private Task SyncCanvasAppearanceAsync(CanvasAppearance appearance) =>
        _editor.SendAsync(
            "update_canvas_appearance",
            CanvasAppearanceBridge.CreatePayload(
                appearance,
                Settings.CanvasAppearanceCustomPresets,
                _canvasBackgroundAssets));

    private async Task ApplyCanvasPresetAsync(string presetId)
    {
        var customPresets = CanvasAppearanceValidator.NormalizeCustomPresets(Settings.CanvasAppearanceCustomPresets);
        var preset = CanvasAppearancePresets.Find(presetId)
            ?? customPresets.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, presetId, StringComparison.Ordinal));
        if (preset is null) return;

        Settings.CanvasAppearance = CanvasAppearanceBridge.PrepareForEditor(preset.Appearance, _canvasBackgroundAssets);
        await PersistCanvasAppearanceChangeAsync();
    }

    private async Task SetCanvasGridVisibilityAsync(bool visible)
    {
        Settings.CanvasAppearance = CanvasAppearanceValidator.SetGridVisible(Settings.CanvasAppearance, visible);
        await PersistCanvasAppearanceChangeAsync();
    }

    private async Task PersistCanvasAppearanceChangeAsync()
    {
        await _settingsStorage.SaveAsync(Settings, CancellationToken.None);
        _canvasBackgroundAssets.DeleteUnused(
            CanvasAppearanceBridge.GetReferencedAssetIds(
                Settings.CanvasAppearance,
                Settings.CanvasAppearanceCustomPresets));
        await SyncCanvasAppearanceAsync(Settings.CanvasAppearance);
    }

    private Script ActiveScript => _session.ActiveScript
        ?? throw new InvalidOperationException("当前项目没有活动脚本。");

    private void EnsureSessionScripts()
    {
        if (_session.Project.Scripts.Count == 0)
        {
            _session.Project.Scripts.Add(ProjectFactory.CreateScript("主流程", PersistentIds.NewScriptId()));
            _session.SelectScript(_session.Project.Scripts[0].Identity.Id);
            _session.Touch();
        }
        foreach (var script in _session.Project.Scripts)
        {
            script.Workflow ??= new Workflow();
            script.Layout ??= new ScriptLayout();
            script.Workflow.Settings ??= new WorkflowExecutionSettings();
            script.Workflow.Settings.WindowScope ??= new ScriptWindowScope();
            script.Workflow.Settings.DefaultNodeDelayMs = Math.Clamp(script.Workflow.Settings.DefaultNodeDelayMs, 0, 60000);
        }
        if (_session.ActiveScript is null)
            _session.SelectScript(_session.Project.Scripts[0].Identity.Id);
        RefreshScripts();
        RefreshScriptSettings();
    }

    private void RefreshScriptSettings()
    {
        var script = ActiveScript;
        var settings = script.Workflow.Settings;
        settings.WindowScope ??= new();
        _activeScriptName = script.Identity.Name;
        _scriptWindowScopeEnabled = settings.WindowScope.Enabled;
        _scriptWindowMatchPattern = settings.WindowScope.MatchPattern;
        _scriptWindowExcludePattern = settings.WindowScope.ExcludePattern;
        _scriptInteractionMode = settings.InteractionMode;
        _scriptOperationFlow = NormalizeOperationFlow(_scriptInteractionMode, settings.WindowScope.ExecutionMode);
        settings.WindowScope.ExecutionMode = _scriptOperationFlow;
        _scriptDefaultNodeDelayMs = Math.Clamp(settings.DefaultNodeDelayMs, 0, 60000);
        Raise(nameof(ActiveScriptName));
        Raise(nameof(ActiveScriptId));
        Raise(nameof(UseWholeScreen));
        Raise(nameof(ScriptWindowScopeEnabled));
        Raise(nameof(ScriptWindowMatchPattern));
        Raise(nameof(ScriptWindowExcludePattern));
        Raise(nameof(ScriptInteractionMode));
        Raise(nameof(OperationFlowModes));
        Raise(nameof(ScriptOperationFlow));
        Raise(nameof(ScriptOperationFlowDescription));
        Raise(nameof(ScriptDefaultNodeDelayMs));
    }

    private static WindowExecutionMode NormalizeOperationFlow(
        ScriptInteractionModeValue interactionMode,
        WindowExecutionMode operationFlow)
    {
        if (interactionMode == ScriptInteractionModeValue.Background)
            return WindowExecutionMode.Parallel;

        return operationFlow is WindowExecutionMode.PseudoParallel or WindowExecutionMode.Serial
            ? operationFlow
            : WindowExecutionMode.Serial;
    }

    private void MarkScriptSettingsChanged()
    {
        if (_session.Project.Scripts.Count == 0) return;
        _session.Touch();
        ScheduleRecoverySnapshot();
    }

    private EditorScriptDocument CreateEditorDocument(Script script) =>
        EditorDocumentMapper.Create(_session.Project, script, _session.Revision);

    private void RefreshScripts()
    {
        for (var index = 0; index < _session.Project.Scripts.Count; index++)
        {
            var script = _session.Project.Scripts[index];
            var currentIndex = -1;
            for (var candidateIndex = index; candidateIndex < Scripts.Count; candidateIndex++)
            {
                if (Scripts[candidateIndex].Id != script.Identity.Id) continue;
                currentIndex = candidateIndex;
                break;
            }

            ScriptListItem item;
            if (currentIndex < 0)
            {
                item = new ScriptListItem(script.Identity.Id, script.Identity.Name);
                Scripts.Insert(index, item);
            }
            else
            {
                if (currentIndex != index) Scripts.Move(currentIndex, index);
                item = Scripts[index];
            }

            item.Name = script.Identity.Name;
            item.IsActive = script.Identity.Id == ActiveScriptId;
        }

        while (Scripts.Count > _session.Project.Scripts.Count)
            Scripts.RemoveAt(Scripts.Count - 1);
    }

    private string CreateScriptName()
    {
        var index = _session.Project.Scripts.Count + 1;
        var name = $"脚本 {index}";
        while (_session.Project.Scripts.Any(script => string.Equals(script.Identity.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"脚本 {++index}";
        return name;
    }

    private static string CreateProjectCopyName(string sourceName)
    {
        var baseName = string.IsNullOrWhiteSpace(sourceName) ? "未命名项目" : sourceName.Trim();
        return $"{baseName} 副本";
    }

    private string CreateScriptCopyName(string sourceName)
    {
        var source = string.IsNullOrWhiteSpace(sourceName) ? "未命名脚本" : sourceName.Trim();
        var baseName = $"{source} 副本";
        var name = baseName;
        var suffix = 2;
        while (_session.Project.Scripts.Any(script => string.Equals(script.Identity.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{baseName} ({suffix++})";
        return name;
    }

    private static void RewriteCopiedScriptJumps(
        Script script,
        string? sourceScriptId,
        string newScriptId,
        bool isSameProject,
        IReadOnlyDictionary<string, string> nodeIdMap)
    {
        foreach (var node in script.Workflow.Nodes.Where(node => node.Type == NodeTypes.Jump))
        {
            if (!node.Data.Parameters.TryGetValue("scriptId", out var targetValue)
                || targetValue.ValueKind != JsonValueKind.String)
                continue;
            var targetScriptId = targetValue.GetString();
            if (string.Equals(targetScriptId, sourceScriptId, StringComparison.Ordinal))
            {
                node.Data.Parameters["scriptId"] = ProjectJson.Element(newScriptId);
                if (node.Data.Parameters.TryGetValue("actionId", out var actionValue)
                    && actionValue.ValueKind == JsonValueKind.String
                    && actionValue.GetString() is { } actionId
                    && nodeIdMap.TryGetValue(actionId, out var newActionId))
                    node.Data.Parameters["actionId"] = ProjectJson.Element(newActionId);
                continue;
            }

            if (!isSameProject && !string.IsNullOrWhiteSpace(targetScriptId))
                throw new InvalidOperationException(
                    "复制的脚本包含指向其他脚本的跳转，不能直接粘贴到另一个项目。请先复制整个项目，或移除跨脚本跳转。");
        }
    }

    private static Dictionary<string, string> RegenerateCopiedScriptIds(Script script, string newScriptId)
    {
        script.Identity.Id = newScriptId;
        var nodeIdMap = script.Workflow.Nodes.ToDictionary(node => node.Id, _ => PersistentIds.NewNodeId(), StringComparer.Ordinal);
        foreach (var node in script.Workflow.Nodes)
            node.Id = nodeIdMap[node.Id];
        foreach (var edge in script.Workflow.Edges)
        {
            edge.Id = PersistentIds.NewEdgeId();
            edge.Source = nodeIdMap.GetValueOrDefault(edge.Source, edge.Source);
            edge.Target = nodeIdMap.GetValueOrDefault(edge.Target, edge.Target);
        }
        script.Layout.Nodes = script.Layout.Nodes.ToDictionary(
            pair => nodeIdMap.GetValueOrDefault(pair.Key, pair.Key),
            pair => pair.Value,
            StringComparer.Ordinal);
        foreach (var group in script.Layout.Groups)
        {
            group.Id = PersistentIds.NewGroupId();
            group.NodeIds = group.NodeIds.Select(id => nodeIdMap.GetValueOrDefault(id, id)).ToList();
        }
        return nodeIdMap;
    }

    private string NormalizeScriptName(string value)
    {
        var baseName = string.IsNullOrWhiteSpace(value) ? "未命名脚本" : value.Trim();
        var name = baseName;
        var suffix = 2;
        while (_session.Project.Scripts.Any(script => script.Identity.Id != ActiveScriptId
                                                       && string.Equals(script.Identity.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{baseName} ({suffix++})";
        return name;
    }

    private void RaiseCommandStates()
    {
        if (_deferCommandStateNotifications) return;
        foreach (var command in new[]
        {
            NewCommand, OpenCommand, SaveCommand, SaveAsCommand, OpenSampleCommand,
            RunCommand, SwitchToRunnerCommand, StartRecordingCommand, StopRecordingCommand,
            PauseResumeCommand, StopCommand, AddNodeCommand, PickCoordinateCommand,
            SelectProgramPathCommand, NewScriptCommand, SelectScriptCommand, OpenScriptPropertiesCommand,
            DeleteScriptCommand, CopyProjectCommand, PasteProjectCommand, CopyScriptCommand,
            PasteScriptCommand, SettingsCommand
        })
            if (command is AsyncRelayCommand asyncCommand)
                asyncCommand.RaiseCanExecuteChanged();
        (ArrangeCanvasCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }
    private static string StateLabel(WorkflowExecutionState state) => state switch { WorkflowExecutionState.Running => "正在运行", WorkflowExecutionState.Paused => "已暂停", WorkflowExecutionState.Stopping => "正在停止", WorkflowExecutionState.Completed => "已完成", WorkflowExecutionState.Failed => "执行失败", _ => "未运行" };
    private static string DisplayValue(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();

    private void InitializeCommands()
    {
        NewCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(NewAsync), _ => IsProjectEditingEnabled); OpenCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(OpenAsync), _ => IsProjectEditingEnabled);
        SaveCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(() => SaveAsync(false)), _ => IsProjectEditingEnabled); SaveAsCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(() => SaveAsync(true)), _ => IsProjectEditingEnabled);
        OpenSampleCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(OpenSampleAsync), _ => IsProjectEditingEnabled); RunCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(RunAsync), _ => IsProjectEditingEnabled);
        SwitchToRunnerCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(SwitchToRunnerAsync), _ => IsProjectEditingEnabled);
        StartRecordingCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(StartRecordingAsync), _ => IsProjectEditingEnabled);
        StopRecordingCommand = CreateAsyncCommand(_ => StopRecordingAsync(), _ => _inputRecorder.IsRecording && !_isRecordingFinalizing);
        PauseResumeCommand = CreateAsyncCommand(_ => TogglePauseResumeAsync(), _ => _runtimeState is WorkflowExecutionState.Running or WorkflowExecutionState.Paused);
        StopCommand = CreateAsyncCommand(_ => _runtime.StopRunAsync(), _ => IsWorkflowActive());
        AddNodeCommand = CreateAsyncCommand(item => ExecuteProjectOperationAsync(() => AddNodeAsync(item as ToolboxItem)), _ => IsProjectEditingEnabled);
        PickCoordinateCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(PickCoordinateAsync), _ => IsProjectEditingEnabled && SelectedNode?.CanPickCoordinate == true);
        SelectProgramPathCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(SelectProgramPathAsync), _ => IsProjectEditingEnabled && SelectedNode?.CanPickProgramPath == true);
        NewScriptCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(NewScriptAsync), _ => IsProjectEditingEnabled);
        SelectScriptCommand = CreateAsyncCommand(
            item => ExecuteProjectOperationAsync(
                () => SelectScriptAsync(item as ScriptListItem),
                notifyBusyState: false),
            _ => IsProjectEditingEnabled,
            disableWhileRunning: false);
        OpenScriptPropertiesCommand = CreateAsyncCommand(
            item => ExecuteProjectOperationAsync(
                () => OpenScriptPropertiesAsync(item as ScriptListItem),
                notifyBusyState: false),
            _ => IsProjectEditingEnabled,
            disableWhileRunning: false);
        DeleteScriptCommand = CreateAsyncCommand(item => ExecuteProjectOperationAsync(() => DeleteScriptAsync(item as ScriptListItem)), _ => IsProjectEditingEnabled);
        CopyProjectCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(CopyProjectAsync), _ => IsProjectEditingEnabled);
        PasteProjectCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(PasteProjectAsync), _ => IsProjectEditingEnabled && _copiedProject is not null);
        CopyScriptCommand = CreateAsyncCommand(item => ExecuteProjectOperationAsync(() => CopyScriptAsync(item as ScriptListItem)), item => IsProjectEditingEnabled && item is ScriptListItem);
        PasteScriptCommand = CreateAsyncCommand(_ => ExecuteProjectOperationAsync(PasteScriptAsync), _ => IsProjectEditingEnabled && _copiedScript is not null);
        SettingsCommand = CreateAsyncCommand(_ => EditSettingsAsync(), _ => !IsRecording && !_isProjectOperationInProgress);
        HelpCommand = new RelayCommand(_ => _dialogs.ShowHelp());
        ToggleProjectFilesPaneCommand = new RelayCommand(_ => ToggleProjectFilesPane());
        ToggleScriptListPaneCommand = new RelayCommand(_ => ToggleScriptListPane());
        ToggleToolboxPaneCommand = new RelayCommand(_ => ToggleToolboxPane());
        TogglePropertiesPaneCommand = new RelayCommand(_ => TogglePropertiesPane());
        ToggleOutputPaneCommand = new RelayCommand(_ => ToggleOutputPane());
        NavigatePaneCommand = new RelayCommand(NavigatePane);
        CloseTopPanelsCommand = new RelayCommand(_ => CloseTopPanels());
        ArrangeCanvasCommand = new RelayCommand(_ => SendCanvasAction("arrange"), _ => CanArrangeCanvas);
    }

    private AsyncRelayCommand CreateAsyncCommand(
        Func<object?, Task> execute,
        Func<object?, bool>? canExecute = null,
        bool disableWhileRunning = true) =>
        new(
            execute,
            canExecute,
            exception => ReportOperationError(exception, "命令执行失败"),
            disableWhileRunning);

    private async Task ExecuteProjectOperationAsync(
        Func<Task> operation,
        bool notifyBusyState = true)
    {
        if (_isProjectOperationInProgress) return;
        _isProjectOperationInProgress = true;
        if (notifyBusyState)
            RaiseProjectOperationState();
        else
        {
            _deferCommandStateNotifications = true;
            _isWorkspaceInputBlocked = true;
            Raise(nameof(IsWorkspaceInputEnabled));
        }
        try { await operation(); }
        finally
        {
            _isProjectOperationInProgress = false;
            if (notifyBusyState)
            {
                RaiseProjectOperationState();
            }
            else
            {
                _isWorkspaceInputBlocked = false;
                Raise(nameof(IsWorkspaceInputEnabled));
                _deferCommandStateNotifications = false;
                RaiseCommandStates();
            }
        }
    }

    private void RaiseProjectOperationState()
    {
        Raise(nameof(IsProjectEditingEnabled));
        Raise(nameof(IsEditorInteractionEnabled));
        RaiseCommandStates();
    }

    private void SubscribeToEvents(GameFlowLogProvider logProvider)
    {
        _editor.MessageReceived += OnEditorMessage;
        _runtime.RuntimeEventReceived += OnRuntimeEventReceived;
        _runtime.StatusRecovered += OnRuntimeStatusRecovered;
        _runtime.RunSnapshotRecovered += OnRuntimeRunSnapshotRecovered;
        _runtime.ConnectionLost += OnRuntimeConnectionLost;
        _inputRecorder.ActionRecorded += OnRecordedAction;
        _inputRecorder.StopRequested += OnRecordingStopRequested;
        logProvider.EntryAdded += OnLogEntryAdded;
    }

    private void RestoreLogEntries(GameFlowLogProvider logProvider)
    {
        foreach (var entry in logProvider.Entries) Logs.Add(entry);
    }

    private void OnRuntimeStatusRecovered(RuntimeStatusResponse status)
    {
        var wasRunning = _runtimeState is WorkflowExecutionState.Running or WorkflowExecutionState.Paused or WorkflowExecutionState.Stopping;
        var interrupted = wasRunning && _activeRunId is not null
            && !string.Equals(status.RunId, _activeRunId, StringComparison.Ordinal)
            && status.State is nameof(WorkflowExecutionState.Idle) or nameof(WorkflowExecutionState.Completed) or nameof(WorkflowExecutionState.Failed);
        if (Enum.TryParse<WorkflowExecutionState>(status.State, out var state))
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                if (interrupted)
                {
                    _runtimeState = state;
                    StateText = StateLabel(state);
                    Raise(nameof(IsProjectEditingEnabled));
                    Raise(nameof(IsEditorInteractionEnabled));
                    RaiseCommandStates();
                    _runCompletion?.TrySetException(new IOException("Runtime 连接中断后发现本次运行已结束，运行状态可能未完整同步。"));
                }
                else ApplyRuntimeState(state);
            });
        }
        _ = RestoreRuntimeLogsAsync();
    }

    private void OnRuntimeRunSnapshotRecovered(RuntimeRunSnapshot snapshot)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        _ = dispatcher.BeginInvoke(() => ApplyRuntimeSnapshot(snapshot));
    }

    private void ApplyRuntimeSnapshot(RuntimeRunSnapshot snapshot)
    {
        var wasRunning = _runtimeState is WorkflowExecutionState.Running or WorkflowExecutionState.Paused or WorkflowExecutionState.Stopping;
        var interrupted = wasRunning && _activeRunId is not null
            && !string.Equals(snapshot.RunId, _activeRunId, StringComparison.Ordinal)
            && snapshot.State is nameof(WorkflowExecutionState.Idle) or nameof(WorkflowExecutionState.Completed) or nameof(WorkflowExecutionState.Failed);

        _lastRuntimeEventRunId = snapshot.RunId;
        _lastRuntimeEventSequence = snapshot.Sequence;
        CurrentNodeText = snapshot.CurrentNodeName ?? snapshot.CurrentNodeId ?? "—";
        _failedExecutionNodes.Clear();
        ObserveTask(_editor.SendAsync("clear_execution_state"), "清除旧的节点运行状态失败");
        foreach (var node in snapshot.Nodes.Where(node => string.Equals(node.ScriptId, ActiveScriptId, StringComparison.Ordinal)))
        {
            var key = (node.ScriptId, node.NodeId);
            switch (node.State)
            {
                case "Running":
                    ObserveTask(_editor.SendAsync("highlight_node", new { scriptId = node.ScriptId, nodeId = node.NodeId }), "恢复运行节点状态失败");
                    break;
                case "Completed":
                    ObserveTask(_editor.SendAsync("mark_node_success", new { scriptId = node.ScriptId, nodeId = node.NodeId }), "恢复成功节点状态失败");
                    break;
                case "Failed":
                    _failedExecutionNodes.TryAdd(key, 0);
                    ObserveTask(_editor.SendAsync("mark_node_error", new { scriptId = node.ScriptId, nodeId = node.NodeId }), "恢复失败节点状态失败");
                    break;
            }
        }
        foreach (var log in snapshot.Logs) AppendRuntimeLog(log);

        if (interrupted)
        {
            _runCompletion?.TrySetException(new IOException("Runtime restarted while this workflow was active; the run was interrupted."));
            _logger.LogError("Runtime restarted while run {RunId} was active; automatic replay was skipped.", _activeRunId);
        }
        if (Enum.TryParse<WorkflowExecutionState>(snapshot.State, out var state)) ApplyRuntimeState(state);
        if (_runCompletion is not null && snapshot.RunId == _activeRunId)
        {
            if (state == WorkflowExecutionState.Failed)
                _runCompletion.TrySetException(new InvalidOperationException(snapshot.Nodes.FirstOrDefault(node => node.State == "Failed")?.Error ?? "Runtime run failed."));
            else if (state is WorkflowExecutionState.Idle or WorkflowExecutionState.Completed)
                _runCompletion.TrySetResult(new RuntimeEventPayload { RunId = snapshot.RunId, State = snapshot.State });
        }
    }

    private void OnRuntimeConnectionLost(Exception? exception)
    {
        if (exception is not null) _logger.LogWarning(exception, "Runtime IPC 连接已断开，正在尝试重新连接");
    }

    private void OnRuntimeEventReceived(ProtocolMessage message)
    {
        RuntimeEventPayload? payload;
        try { payload = message.Payload.Deserialize<RuntimeEventPayload>(ProtocolJson.Options); }
        catch (Exception exception) { _logger.LogWarning(exception, "无法解析 Runtime 事件 {EventType}", message.Type); return; }
        if (payload is null) return;
        Application.Current?.Dispatcher.BeginInvoke(() => ApplyRuntimeEvent(message.Type, payload, message.Sequence));
    }

    private void ApplyRuntimeEvent(string eventType, RuntimeEventPayload payload, long envelopeSequence)
    {
        var sequence = envelopeSequence > 0 ? envelopeSequence : payload.Sequence;
        if (sequence > 0)
        {
            if (sequence <= _lastRuntimeEventSequence) return;
            _lastRuntimeEventSequence = sequence;
        }
        if (payload.RunId is not null)
        {
            if (_activeRunId is not null && !string.Equals(payload.RunId, _activeRunId, StringComparison.Ordinal)) return;
            _lastRuntimeEventRunId = payload.RunId;
        }
        switch (eventType)
        {
            case RuntimeEvents.StateChanged:
                if (Enum.TryParse<WorkflowExecutionState>(payload.State, out var state)) ApplyRuntimeState(state);
                break;
            case RuntimeEvents.NodeStarted:
                if (payload.NodeId is { } startedId)
                {
                    var key = (payload.ScriptId ?? ActiveScriptId, startedId);
                    if (_failedExecutionNodes.ContainsKey(key)) break;
                    CurrentNodeText = payload.NodeName ?? startedId;
                    if (string.Equals(key.Item1, ActiveScriptId, StringComparison.Ordinal))
                        ObserveTask(_editor.SendAsync("highlight_node", new { scriptId = key.Item1, nodeId = startedId }), "同步节点运行状态失败");
                }
                break;
            case RuntimeEvents.NodeCompleted:
                var completedKey = (payload.ScriptId ?? ActiveScriptId, payload.NodeId ?? string.Empty);
                if (payload.NodeId is { } completedId && !_failedExecutionNodes.ContainsKey(completedKey)
                    && string.Equals(completedKey.Item1, ActiveScriptId, StringComparison.Ordinal))
                    ObserveTask(_editor.SendAsync("mark_node_success", new { scriptId = completedKey.Item1, nodeId = completedId }), "同步节点成功状态失败");
                break;
            case RuntimeEvents.NodeFailed:
                if (payload.NodeId is { } failedId)
                {
                    var failedKey = (payload.ScriptId ?? ActiveScriptId, failedId);
                    _failedExecutionNodes.TryAdd(failedKey, 0);
                    if (string.Equals(failedKey.Item1, ActiveScriptId, StringComparison.Ordinal))
                        ObserveTask(_editor.SendAsync("mark_node_error", new { scriptId = failedKey.Item1, nodeId = failedId }), "同步节点失败状态失败");
                }
                if (payload.Error is { Length: > 0 } nodeError) _logger.LogError("节点执行失败：{Error}", nodeError);
                break;
            case RuntimeEvents.LogReceived when payload.Log is { } log:
                AppendRuntimeLog(log);
                break;
            case RuntimeEvents.RunCompleted:
                _runCompletion?.TrySetResult(payload);
                break;
            case RuntimeEvents.RunFailed:
                _runCompletion?.TrySetException(new InvalidOperationException(payload.Error ?? "Runtime 执行失败。"));
                break;
        }
    }

    private void ApplyRuntimeState(WorkflowExecutionState state)
    {
        _runtimeState = state;
        StateText = StateLabel(state);
        Raise(nameof(PauseResumeText));
        Raise(nameof(PauseResumeGlyph));
        if (state is WorkflowExecutionState.Idle or WorkflowExecutionState.Completed)
            _runCompletion?.TrySetResult(new RuntimeEventPayload { RunId = _activeRunId, State = state.ToString() });
        Raise(nameof(IsProjectEditingEnabled));
        Raise(nameof(IsEditorInteractionEnabled));
        RaiseCommandStates();
    }

    private async Task RestoreRuntimeLogsAsync()
    {
        try
        {
            var entries = await _runtime.GetLogsAsync(_lastRuntimeLogSequence);
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                foreach (var entry in entries)
                    AppendRuntimeLog(entry);
            });
        }
        catch (Exception exception) { _logger.LogDebug(exception, "重连后恢复 Runtime 日志失败"); }
    }

    private static LogLevel ParseLogLevel(string level) =>
        Enum.TryParse<LogLevel>(level, out var parsed) ? parsed : LogLevel.Information;

    private void AppendRuntimeLog(RuntimeLogInfo entry)
    {
        if (!_runtimeLogSequences.Add(entry.Sequence)) return;
        _lastRuntimeLogSequence = Math.Max(_lastRuntimeLogSequence, entry.Sequence);
        Logs.Add(new DisplayLogEntry(entry.Timestamp, ParseLogLevel(entry.Level), entry.Category, entry.Message, entry.Exception));
        while (Logs.Count > 1000) Logs.RemoveAt(0);
    }

    private void OnRecordedAction(object? sender, RecordedInputActionEventArgs args)
    {
        _ = args;
        Interlocked.Increment(ref _recordedActionCount);
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        if (Interlocked.Exchange(ref _recordingStatusNotificationPending, 1) != 0) return;
        _ = dispatcher.BeginInvoke(() =>
        {
            Interlocked.Exchange(ref _recordingStatusNotificationPending, 0);
            Raise(nameof(RecordingStatusText));
        });
    }

    private void OnRecordingStopRequested(object? sender, EventArgs args)
    {
        _ = sender;
        _ = args;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        _ = dispatcher.BeginInvoke(() =>
        {
            if (StopRecordingCommand.CanExecute(null))
                StopRecordingCommand.Execute(null);
        });
    }

    private void RaiseRecordingState()
    {
        Raise(nameof(IsRecording));
        Raise(nameof(IsEditorInteractionEnabled));
        Raise(nameof(RecordingStatusText));
        Raise(nameof(IsProjectEditingEnabled));
        RaiseCommandStates();
    }

    private void OnLogEntryAdded(object? sender, DisplayLogEntry entry) =>
        Application.Current.Dispatcher.Invoke(() => { Logs.Add(entry); while (Logs.Count > 1000) Logs.RemoveAt(0); });

    private void SendCanvasAction(string action) =>
        ObserveTask(_editor.SendAsync("canvas_action", new { action }), "画布操作失败");

    private void ObserveTask(Task task, string operation) => _ = ObserveTaskAsync(task, operation);

    private async Task ObserveTaskAsync(Task task, string operation)
    {
        try { await task; }
        catch (Exception exception) { _logger.LogError(exception, "{Operation}", operation); }
    }

    private void StopActiveRecording()
    {
        if (!_inputRecorder.IsRecording) return;
        try { _ = _inputRecorder.Stop(); }
        catch (Exception exception) { _logger.LogError(exception, "关闭前停止操作录制失败"); }
    }

    private bool IsWorkflowActive() => _runtimeState is WorkflowExecutionState.Running or WorkflowExecutionState.Paused or WorkflowExecutionState.Stopping;

    private void CaptureWindowSettings()
    {
        var window = Application.Current.MainWindow;
        Settings.WindowWidth = window.Width; Settings.WindowHeight = window.Height;
        Settings.WindowLeft = window.Left; Settings.WindowTop = window.Top;
    }

    private void ApplyPaneLayout()
    {
        _lastToolboxPaneWidth = new GridLength(ClampPaneSize(Settings.ToolboxPaneWidth, 220, 170, 480));
        _lastPropertiesPaneWidth = new GridLength(ClampPaneSize(Settings.PropertiesPaneWidth, 320, 220, 560));
        _lastOutputPaneHeight = new GridLength(ClampPaneSize(Settings.OutputPaneHeight, 220, 120, 520));
        _lastProjectFilesPaneWidth = new GridLength(210);
        _lastScriptListPaneWidth = new GridLength(220);
        ApplyPaneVisibility();
    }

    private void RaiseLeftSidebarLayout()
    {
        Raise(nameof(LeftSidebarWidth));
        Raise(nameof(LeftSidebarMinWidth));
        Raise(nameof(IsLeftSidebarVisible));
        Raise(nameof(IsAnyTopPanelOpen));
    }

    private void ApplyPaneVisibility()
    {
        // 顶部弹出面板按需展开，启动时让流程画布占满工作区。
        SetSidebarPanel(string.Empty);
        PropertiesPaneWidth = new GridLength(0);
        OutputPaneHeight = new GridLength(0);
        IsPropertiesPaneVisible = false;
        IsOutputPaneVisible = false;
        Settings.IsProjectFilesPaneVisible = IsProjectFilesPaneVisible;
        Settings.IsScriptListPaneVisible = IsScriptListPaneVisible;
        Settings.IsToolboxPaneVisible = IsToolboxPaneVisible;
        Settings.IsPropertiesPaneVisible = IsPropertiesPaneVisible;
        Settings.IsOutputPaneVisible = IsOutputPaneVisible;
    }

    private void ApplyStepLayout() =>
        IsHorizontalStepLayout = string.Equals(Settings.StepCategoryLayout, "horizontal", StringComparison.OrdinalIgnoreCase);

    private void CapturePaneLayout()
    {
        if (IsProjectFilesPaneVisible && ProjectFilesPaneWidth.Value > 0) _lastProjectFilesPaneWidth = ProjectFilesPaneWidth;
        if (IsScriptListPaneVisible && ScriptListPaneWidth.Value > 0) _lastScriptListPaneWidth = ScriptListPaneWidth;
        if (IsToolboxPaneVisible && ToolboxPaneWidth.Value > 0) _lastToolboxPaneWidth = ToolboxPaneWidth;
        if (IsPropertiesPaneVisible && PropertiesPaneWidth.Value > 0) _lastPropertiesPaneWidth = PropertiesPaneWidth;
        if (IsOutputPaneVisible && OutputPaneHeight.Value > 0) _lastOutputPaneHeight = OutputPaneHeight;
        Settings.ToolboxPaneWidth = _lastToolboxPaneWidth.Value;
        Settings.PropertiesPaneWidth = _lastPropertiesPaneWidth.Value;
        Settings.OutputPaneHeight = _lastOutputPaneHeight.Value;
        Settings.IsProjectFilesPaneVisible = IsProjectFilesPaneVisible;
        Settings.IsScriptListPaneVisible = IsScriptListPaneVisible;
        Settings.IsToolboxPaneVisible = IsToolboxPaneVisible;
        Settings.IsPropertiesPaneVisible = IsPropertiesPaneVisible;
        Settings.IsOutputPaneVisible = IsOutputPaneVisible;
    }

    private void NavigatePane(object? parameter)
    {
        if (parameter is not string pane) return;

        switch (pane)
        {
            case "project": ToggleProjectFilesPane(); break;
            case "scripts": ToggleScriptListPane(); break;
            case "toolbox": ToggleToolboxPane(); break;
            case "properties": TogglePropertiesPane(); break;
            case "output": ToggleOutputPane(); break;
        }
    }

    private void SetSidebarPanel(string pane)
    {
        if (pane is not ("" or "project" or "scripts" or "toolbox")) return;

        // 顶部下拉面板互斥，保证画布上方一次只展开一个操作区。
        if (!string.IsNullOrEmpty(pane))
        {
            if (IsPropertiesPaneVisible)
            {
                if (PropertiesPaneWidth.Value > 0) _lastPropertiesPaneWidth = PropertiesPaneWidth;
                PropertiesPaneWidth = new GridLength(0);
                IsPropertiesPaneVisible = false;
            }
            if (IsOutputPaneVisible)
            {
                if (OutputPaneHeight.Value > 0) _lastOutputPaneHeight = OutputPaneHeight;
                OutputPaneHeight = new GridLength(0);
                IsOutputPaneVisible = false;
            }
        }

        IsProjectFilesPaneVisible = pane == "project";
        IsScriptListPaneVisible = pane == "scripts";
        IsToolboxPaneVisible = pane == "toolbox";
        ProjectFilesPaneWidth = IsProjectFilesPaneVisible ? _lastProjectFilesPaneWidth : new GridLength(0);
        ScriptListPaneWidth = IsScriptListPaneVisible ? _lastScriptListPaneWidth : new GridLength(0);
        ToolboxPaneWidth = IsToolboxPaneVisible ? _lastToolboxPaneWidth : new GridLength(0);
        ActiveNavigationItem = pane;
    }

    private void ToggleProjectFilesPane()
    {
        if (IsProjectFilesPaneVisible)
        {
            if (ProjectFilesPaneWidth.Value > 0) _lastProjectFilesPaneWidth = ProjectFilesPaneWidth;
            SetSidebarPanel(string.Empty);
        }
        else SetSidebarPanel("project");
        CapturePaneLayout(); PersistSettings();
    }

    private void ToggleScriptListPane()
    {
        if (IsScriptListPaneVisible)
        {
            if (ScriptListPaneWidth.Value > 0) _lastScriptListPaneWidth = ScriptListPaneWidth;
            SetSidebarPanel(string.Empty);
        }
        else SetSidebarPanel("scripts");
        CapturePaneLayout(); PersistSettings();
    }

    private void ToggleToolboxPane()
    {
        if (IsToolboxPaneVisible)
        {
            if (ToolboxPaneWidth.Value > 0) _lastToolboxPaneWidth = ToolboxPaneWidth;
            SetSidebarPanel(string.Empty);
        }
        else SetSidebarPanel("toolbox");
        CapturePaneLayout(); PersistSettings();
    }

    private void TogglePropertiesPane()
    {
        if (IsPropertiesPaneVisible)
        {
            if (PropertiesPaneWidth.Value > 0) _lastPropertiesPaneWidth = PropertiesPaneWidth;
            PropertiesPaneWidth = new GridLength(0);
            IsPropertiesPaneVisible = false;
        }
        else
        {
            SetSidebarPanel(string.Empty);
            if (IsOutputPaneVisible)
            {
                if (OutputPaneHeight.Value > 0) _lastOutputPaneHeight = OutputPaneHeight;
                OutputPaneHeight = new GridLength(0);
                IsOutputPaneVisible = false;
            }
            PropertiesPaneWidth = _lastPropertiesPaneWidth;
            IsPropertiesPaneVisible = true;
        }
        CapturePaneLayout(); PersistSettings();
    }

    private void ToggleOutputPane()
    {
        if (IsOutputPaneVisible)
        {
            if (OutputPaneHeight.Value > 0) _lastOutputPaneHeight = OutputPaneHeight;
            OutputPaneHeight = new GridLength(0);
            IsOutputPaneVisible = false;
        }
        else
        {
            SetSidebarPanel(string.Empty);
            if (IsPropertiesPaneVisible)
            {
                if (PropertiesPaneWidth.Value > 0) _lastPropertiesPaneWidth = PropertiesPaneWidth;
                PropertiesPaneWidth = new GridLength(0);
                IsPropertiesPaneVisible = false;
            }
            OutputPaneHeight = _lastOutputPaneHeight;
            IsOutputPaneVisible = true;
        }
        CapturePaneLayout(); PersistSettings();
    }

    private void CloseTopPanels()
    {
        if (!IsAnyTopPanelOpen) return;

        SetSidebarPanel(string.Empty);
        if (IsPropertiesPaneVisible)
        {
            if (PropertiesPaneWidth.Value > 0) _lastPropertiesPaneWidth = PropertiesPaneWidth;
            PropertiesPaneWidth = new GridLength(0);
            IsPropertiesPaneVisible = false;
        }
        if (IsOutputPaneVisible)
        {
            if (OutputPaneHeight.Value > 0) _lastOutputPaneHeight = OutputPaneHeight;
            OutputPaneHeight = new GridLength(0);
            IsOutputPaneVisible = false;
        }
        CapturePaneLayout();
        PersistSettings();
    }

    private static double ClampPaneSize(double value, double fallback, double minimum, double maximum) =>
        double.IsFinite(value) && value >= minimum && value <= maximum ? value : fallback;

    private void PersistSettings()
    {
        var save = _settingsStorage.SaveAsync(Settings, CancellationToken.None);
        lock (_settingsSaveSync)
            _settingsSaveChain = Task.WhenAll(_settingsSaveChain, save);
    }

    private async Task WaitForPendingSettingsSavesAsync()
    {
        Task pending;
        lock (_settingsSaveSync)
            pending = _settingsSaveChain;

        try
        {
            await pending;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "退出前保存设置失败");
        }
    }

    private string? ResolveSavePath(bool saveAs)
    {
        if (!saveAs && _session.FilePath is not null) return _session.FilePath;
        var suggestedPath = _session.FilePath;
        if (suggestedPath is null)
        {
            var directory = string.IsNullOrWhiteSpace(Settings.DefaultProjectDirectory)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Settings.DefaultProjectDirectory;
            suggestedPath = Path.Combine(directory, $"{ProjectName}.oss");
        }
        return _dialogs.SaveProject(suggestedPath);
    }

    private void SyncProjectAssets() =>
        _session.Project.Assets = _session.Assets.Assets.ToList();

    private void RefreshSessionState()
    {
        ProjectName = _session.Project.Metadata.Name;
        Raise(nameof(CurrentFileName));
        Raise(nameof(CurrentPathText));
        RaiseCommandStates();
    }

    private Task<ExecutionSnapshot> CreateExecutionSnapshotAsync(Project project) =>
        ExecutionSnapshotBuilder.CreateAsync(
            project,
            _session.Assets,
            ActiveScriptId,
            _session.Revision,
            CancellationToken.None);

    private async Task<bool> ValidateForRunAsync(ExecutionSnapshot snapshot)
    {
        _ = await _runtime.LoadSnapshotAsync(snapshot, snapshot.StartScriptId);
        var validation = await _runtime.ValidateAsync(snapshot.StartScriptId);
        if (validation.IsValid) return true;
        foreach (var error in validation.Errors)
        {
            _logger.LogError("验证失败：{Message}", error.Message);
            if (error.NodeId is not null)
                await _editor.SendAsync("mark_node_error", new { scriptId = snapshot.StartScriptId, nodeId = error.NodeId });
        }
        _dialogs.ShowError("工作流验证失败，请查看日志和红色节点。");
        return false;
    }

    private async Task ExecuteWorkflowAsync(ExecutionSnapshot snapshot, string runId)
    {
        await SetEditorReadOnlyAsync(true);
        _executionTimer.Restart();
        _activeRunId = runId;
        _runCompletion = new TaskCompletionSource<RuntimeEventPayload>(TaskCreationOptions.RunContinuationsAsynchronously);
        var accepted = await _runtime.StartRunAsync(runId, snapshot.StartScriptId);
        if (!accepted.Accepted) throw new InvalidOperationException("Runtime 拒绝开始工作流。");
        ApplyRuntimeState(WorkflowExecutionState.Running);
        await _runCompletion.Task;
    }

    private async Task FinishRunAsync()
    {
        _executionTimer.Stop(); ElapsedText = $"{_executionTimer.ElapsedMilliseconds} ms";
        _activeRunId = null;
        _runCompletion = null;
        _runtime.ClearLoadedInput();
        await SetEditorReadOnlyAsync(false);
        RaiseCommandStates();
    }

    private void ScheduleRecoverySnapshot()
    {
        if (_session.FilePath is null || !_session.HasUnsavedChanges) return;
        CancelRecoverySchedule();
        var schedule = new CancellationTokenSource();
        _recoverySchedule = schedule;
        _recoveryTask = SaveRecoveryAfterDelayAsync(schedule.Token);
    }

    private void CancelRecoverySchedule()
    {
        var schedule = Interlocked.Exchange(ref _recoverySchedule, null);
        if (schedule is null) return;
        schedule.Cancel();
        schedule.Dispose();
    }

    private async Task WaitForRecoveryTaskAsync()
    {
        var task = _recoveryTask;
        _recoveryTask = null;
        if (task is null) return;
        try { await task; }
        catch (OperationCanceledException) { }
    }

    private async Task SaveRecoveryAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            if (_session.FilePath is null || !_session.HasUnsavedChanges) return;
            if (_isProjectOperationInProgress)
            {
                ScheduleRecoverySnapshot();
                return;
            }
            await CommitActiveEditorAsync(cancellationToken);
            SyncProjectAssets();
            await _recoveryGate.WaitAsync(cancellationToken);
            try
            {
                await _recovery.SaveRecoveryAsync(
                    new ProjectSaveRequest(
                        _session.SessionId,
                        _session.FilePath,
                        _session.Revision,
                        _session.Project,
                        _session.Assets),
                    cancellationToken);
            }
            finally
            {
                _recoveryGate.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception) { _logger.LogWarning(exception, "写入自动恢复快照失败"); }
    }

    private async Task CloseCurrentSessionAsync(bool keepOwnership = false)
    {
        CancelRecoverySchedule();
        await WaitForRecoveryTaskAsync();
        if (_session.FilePath is { } ownedPath)
        {
            if (_session.HasUnsavedChanges)
                await _recovery.DeleteRecoveryAsync(ownedPath, CancellationToken.None);
            if (!keepOwnership) await _storage.ReleaseProjectAsync(ownedPath, _session.SessionId);
        }
        _runtime.ClearLoadedInput();
        _session.Close();
    }

    private static string RegenerateCopiedProjectIds(
        Project project,
        string? preferredActiveScriptId,
        IReadOnlyDictionary<string, string> assetIdMap)
    {
        var scriptIdMap = project.Scripts.ToDictionary(
            script => script.Identity.Id,
            _ => PersistentIds.NewScriptId(),
            StringComparer.Ordinal);
        var nodeIdMaps = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var script in project.Scripts)
        {
            var oldScriptId = script.Identity.Id;
            var nodeIdMap = script.Workflow.Nodes.ToDictionary(
                node => node.Id,
                _ => PersistentIds.NewNodeId(),
                StringComparer.Ordinal);
            nodeIdMaps[oldScriptId] = nodeIdMap;
            foreach (var node in script.Workflow.Nodes)
            {
                node.Id = nodeIdMap[node.Id];
                foreach (var (name, value) in node.Data.Parameters.ToArray())
                {
                    if (name.EndsWith("AssetId", StringComparison.OrdinalIgnoreCase)
                        && value.ValueKind == JsonValueKind.String
                        && value.GetString() is { } assetId
                        && assetIdMap.TryGetValue(assetId, out var newAssetId))
                        node.Data.Parameters[name] = ProjectJson.Element(newAssetId);
                }
            }
            foreach (var edge in script.Workflow.Edges)
            {
                edge.Id = PersistentIds.NewEdgeId();
                edge.Source = nodeIdMap.GetValueOrDefault(edge.Source, edge.Source);
                edge.Target = nodeIdMap.GetValueOrDefault(edge.Target, edge.Target);
            }
            script.Layout.Nodes = script.Layout.Nodes.ToDictionary(
                pair => nodeIdMap.GetValueOrDefault(pair.Key, pair.Key),
                pair => pair.Value,
                StringComparer.Ordinal);
            foreach (var group in script.Layout.Groups)
            {
                group.Id = PersistentIds.NewGroupId();
                group.NodeIds = group.NodeIds.Select(id => nodeIdMap.GetValueOrDefault(id, id)).ToList();
            }
            script.Identity.Id = scriptIdMap[oldScriptId];
        }
        foreach (var script in project.Scripts)
        {
            foreach (var node in script.Workflow.Nodes.Where(node => node.Type == NodeTypes.Jump))
            {
                if (!node.Data.Parameters.TryGetValue("scriptId", out var scriptValue)
                    || scriptValue.ValueKind != JsonValueKind.String
                    || scriptValue.GetString() is not { } oldTargetScriptId)
                    continue;
                if (node.Data.Parameters.TryGetValue("actionId", out var actionValue)
                    && actionValue.ValueKind == JsonValueKind.String
                    && actionValue.GetString() is { } oldActionId
                    && nodeIdMaps.TryGetValue(oldTargetScriptId, out var targetNodes)
                    && targetNodes.TryGetValue(oldActionId, out var newActionId))
                    node.Data.Parameters["actionId"] = ProjectJson.Element(newActionId);
                if (scriptIdMap.TryGetValue(oldTargetScriptId, out var newTargetScriptId))
                    node.Data.Parameters["scriptId"] = ProjectJson.Element(newTargetScriptId);
            }
        }
        return preferredActiveScriptId is not null
               && scriptIdMap.TryGetValue(preferredActiveScriptId, out var mapped)
            ? mapped
            : project.Scripts[0].Identity.Id;
    }

    private void ReportOperationError(Exception exception, string operation)
    {
        _logger.LogError(exception, "{Operation}", operation);
        _dialogs.ShowError(exception.Message);
    }

    private sealed record EditorOperationResponse(bool Success, string? Error, string? ScriptId);
    private sealed record EditorReadOnlyResponse(bool Success, bool ReadOnly, string? Error);
    private sealed record CopiedAsset(ProjectAsset Asset, byte[] Content);
    private sealed record CopiedProjectPackage(Project Project, IReadOnlyList<CopiedAsset> Assets, string ActiveScriptId);
    private sealed record CopiedScriptPackage(Script Script, IReadOnlyList<CopiedAsset> Resources, string SourceProjectId, string SourceScriptId);
}
