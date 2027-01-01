using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Contracts.Events;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Results;
using GameFlowStudio.Contracts.States;
using GameFlowStudio.Contracts.Recording;
using GameFlowStudio.Contracts.Appearance;

namespace GameFlowStudio.Contracts.Services;

/// <summary>验证并异步执行脚本工作流。</summary>
public interface IWorkflowRunner
{
    WorkflowExecutionState State { get; }
    event EventHandler<NodeExecutionEventArgs>? NodeStarted;
    event EventHandler<NodeExecutionEventArgs>? NodeCompleted;
    event EventHandler<NodeExecutionEventArgs>? NodeFailed;
    event EventHandler<WorkflowStateChangedEventArgs>? StateChanged;
    Task RunAsync(WorkflowExecutionPlan plan, WorkflowRunContext context, CancellationToken cancellationToken);
    Task PauseAsync();
    Task ResumeAsync();
    Task StopAsync();
}

/// <summary>捕获桌面像素。实现层负责处理 DPI、多显示器和屏幕坐标。</summary>
public interface IDesktopCaptureService
{
    CaptureRegion VirtualScreenBounds { get; }
    Task<CapturedFrame> CaptureAsync(CaptureRegion region, CancellationToken cancellationToken);
}

/// <summary>不激活目标窗口，直接请求窗口绘制并读取指定的屏幕坐标区域。</summary>
public interface IWindowCaptureService
{
    Task<CapturedFrame> CaptureAsync(
        nint windowHandle,
        CaptureRegion region,
        CancellationToken cancellationToken);
}

/// <summary>读取图片检测器使用的模板图片。</summary>
public interface IImageTemplateProvider
{
    Task<DetectorImage> LoadAsync(ReadOnlyMemory<byte> content, string format, CancellationToken cancellationToken);
}

/// <summary>在指定屏幕区域执行 OCR。具体引擎由宿主注入，可接入云端或其他 OCR 服务。</summary>
public interface IOcrService
{
    Task<OcrRecognitionResult> RecognizeAsync(CapturedFrame frame, CancellationToken cancellationToken);
}

/// <summary>本地 OCR 实现。当前版本先提供占位服务，后续可替换为实际本地引擎。</summary>
public interface ILocalOcrService : IOcrService
{
}

/// <summary>可根据目标文本在多个 OCR 预处理结果中选择更合适结果的 OCR 服务。</summary>
public interface ITargetAwareOcrService
{
    Task<OcrRecognitionResult> RecognizeAsync(CapturedFrame frame, string targetText, CancellationToken cancellationToken);
}

public interface IStateDetector
{
    DetectorType Type { get; }
    Task<DetectorEvaluationResult> EvaluateAsync(DetectorDefinition detector, DetectorEvaluationContext context, CancellationToken cancellationToken);
}

public interface IStateDetectorService
{
    Task<DetectorEvaluationResult> EvaluateAsync(DetectorDefinition detector, DetectorEvaluationContext context, CancellationToken cancellationToken);
}

public interface IDetectorEvaluator
{
    Task<DetectorEvaluationResult> EvaluateAsync(
        DetectorDefinition detector,
        IReadOnlyList<nint> windowHandles,
        ScriptInteractionMode scriptInteractionMode,
        IAssetResolver? assets,
        CancellationToken cancellationToken);
}

/// <summary>执行一种节点类型。</summary>
public interface INodeExecutor
{
    string NodeType { get; }
    Task<NodeExecutionResult> ExecuteAsync(WorkflowNode node, WorkflowExecutionContext context, CancellationToken cancellationToken);
}

/// <summary>执行前验证工作流结构和参数。</summary>
public interface IWorkflowValidator
{
    WorkflowValidationResult Validate(ExecutionSnapshot snapshot, string startScriptId);
}

/// <summary>隔离 Windows 输入自动化。</summary>
public interface IInputAutomationService
{
    Task MoveMouseAsync(int x, int y, int durationMs, CancellationToken cancellationToken);
    Task ClickAsync(int x, int y, MouseButtonType button, int clickCount, int intervalMs, CancellationToken cancellationToken);
    Task DragMouseAsync(int startX, int startY, int endX, int endY, MouseButtonType button, int durationMs, CancellationToken cancellationToken);
    Task ScrollMouseAsync(int x, int y, int delta, CancellationToken cancellationToken);
    Task PressKeyAsync(string key, int durationMs, int repeatCount, int intervalMs, CancellationToken cancellationToken);
    Task TypeTextAsync(string text, int intervalMs, CancellationToken cancellationToken);
}

/// <summary>通过目标窗口的消息队列投递鼠标点击，不移动真实鼠标或激活窗口。</summary>
public interface IBackgroundMouseClickService
{
    Task ClickAsync(
        nint windowHandle,
        int screenX,
        int screenY,
        MouseButtonType button,
        int clickCount,
        int intervalMs,
        CancellationToken cancellationToken);
}

/// <summary>通过目标窗口消息队列投递键鼠操作，不移动真实鼠标或主动激活窗口。</summary>
public interface IBackgroundInputAutomationService : IBackgroundMouseClickService
{
    Task MoveMouseAsync(
        nint windowHandle,
        int screenX,
        int screenY,
        int durationMs,
        CancellationToken cancellationToken);

    Task DragMouseAsync(
        nint windowHandle,
        int startScreenX,
        int startScreenY,
        int endScreenX,
        int endScreenY,
        MouseButtonType button,
        int durationMs,
        CancellationToken cancellationToken);

    Task ScrollMouseAsync(
        nint windowHandle,
        int screenX,
        int screenY,
        int delta,
        CancellationToken cancellationToken);

    Task PressKeyAsync(
        nint windowHandle,
        string key,
        int durationMs,
        int repeatCount,
        int intervalMs,
        CancellationToken cancellationToken);

    Task TypeTextAsync(
        nint windowHandle,
        string text,
        int intervalMs,
        CancellationToken cancellationToken);
}

/// <summary>在当前 Windows 交互桌面按屏幕或指定窗口范围录制可回放键鼠操作。</summary>
public interface IInputRecordingService : IDisposable
{
    bool IsRecording { get; }
    event EventHandler<RecordedInputActionEventArgs>? ActionRecorded;
    event EventHandler? StopRequested;
    void Start(InputRecordingOptions options);
    IReadOnlyList<RecordedInputAction> Stop();
}

public interface IWindowAutomationService
{
    IReadOnlyList<WindowInfo> GetOpenWindows();
    bool ActivateWindow(nint handle);
    bool CloseWindow(nint handle);
    bool MinimizeWindow(nint handle);
    bool ArrangeWindows(IReadOnlyList<nint> handles, int x, int y, int offsetY);
    bool SetWindowResolution(nint handle, int width, int height);
    WindowBounds GetWindowBounds(nint handle);
}

public interface IProgramAutomationService
{
    Task StartAsync(string filePath, string arguments, CancellationToken cancellationToken);
}

/// <summary>通过窗口标题包含与排除规则解析自动化操作的目标窗口作用域。</summary>
public interface IWindowScopeService
{
    IReadOnlyList<nint> ResolveWindowHandles(string matchPattern, string excludePattern = "");
}

public sealed record ResolvedAsset(string AssetId, string Format, string ContentHash, ReadOnlyMemory<byte> Content);

public sealed record AssetBlob(string ContentHash, string Format, byte[] Content);

public sealed record ProjectAssetStoreSnapshot(IReadOnlyList<ProjectAsset> Assets, IReadOnlyList<AssetBlob> Blobs);

public interface IAssetResolver
{
    ValueTask<ResolvedAsset?> ResolveAsync(string assetId, CancellationToken cancellationToken);
}

/// <summary>项目会话持有的逻辑资源池；内容哈希只用于二进制去重。</summary>
public interface IProjectAssetStore : IAssetResolver, IDisposable
{
    IReadOnlyList<ProjectAsset> Assets { get; }
    Task<ProjectAsset> ImportAsync(string filePath, string? name, string type, CancellationToken cancellationToken);
    Task<ProjectAsset> CreateAsync(string name, string type, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
    ProjectAsset Rename(string assetId, string name);
    Task<ProjectAsset> ReplaceAsync(string assetId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
    ProjectAsset CopyAsset(ProjectAsset source, ReadOnlyMemory<byte> content);
    IReadOnlyList<string> FindReferences(Project project, string assetId);
    bool Delete(Project project, string assetId);
    int RemoveUnreferenced(Project project);
    ProjectAssetStoreSnapshot ExportSnapshot();
}

public sealed record OpenedProject(
    Project Project,
    IProjectAssetStore Assets,
    string FilePath,
    DateTimeOffset UpdatedAt,
    bool RecoveredFromBackup = false);

public sealed record ProjectSaveRequest(
    string SessionId,
    string FilePath,
    long Revision,
    Project Project,
    IProjectAssetStore Assets);

public sealed record ProjectSaveReceipt(long Revision, DateTimeOffset UpdatedAt, string FilePath);

public interface IProjectStorageService
{
    Task<OpenedProject> OpenProjectAsync(string filePath, string sessionId, CancellationToken cancellationToken);
    Task<OpenedProject> LoadProjectAsync(string filePath, CancellationToken cancellationToken);
    Task<ProjectSaveReceipt> SaveProjectAsync(ProjectSaveRequest request, CancellationToken cancellationToken);
    Task ReleaseProjectAsync(string filePath, string sessionId);
}

public sealed record RecoveryCandidate(string OriginalPath, string RecoveryPath, long Revision, DateTimeOffset SavedAt);

public interface IProjectRecoveryService
{
    string RecoveryDirectory { get; }
    Task<RecoveryCandidate> SaveRecoveryAsync(ProjectSaveRequest request, CancellationToken cancellationToken);
    Task<RecoveryCandidate?> FindRecoveryAsync(string originalPath, CancellationToken cancellationToken);
    Task DeleteRecoveryAsync(string originalPath, CancellationToken cancellationToken);
}

public interface ISettingsStorageService
{
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken);
}

public sealed class AppSettings
{
    public double WindowWidth { get; set; } = 1400;
    public double WindowHeight { get; set; } = 900;
    public double ToolboxPaneWidth { get; set; } = 220;
    public double PropertiesPaneWidth { get; set; } = 320;
    public double OutputPaneHeight { get; set; } = 220;
    public bool IsProjectFilesPaneVisible { get; set; } = false;
    public bool IsScriptListPaneVisible { get; set; } = false;
    public bool IsToolboxPaneVisible { get; set; } = false;
    public bool IsPropertiesPaneVisible { get; set; } = false;
    public bool IsOutputPaneVisible { get; set; } = false;
    public string StepCategoryLayout { get; set; } = "vertical";
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public string DefaultProjectDirectory { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    public string GeminiApiKey { get; set; } = string.Empty;
    /// <summary>录制时是否将动作之间的空闲时间生成等待卡片。</summary>
    public bool RecordWaitTimeDuringRecording { get; set; } = true;
    /// <summary>录制时是否将连续的可输入键盘字符合并为一个文本输入卡片。</summary>
    public bool MergeContinuousKeyboardInput { get; set; } = true;
    public CanvasAppearance CanvasAppearance { get; set; } = CanvasAppearanceDefaults.Create();
    public List<CanvasAppearancePreset> CanvasAppearanceCustomPresets { get; set; } = [];

    public AppSettings Clone() => new()
    {
        WindowWidth = WindowWidth,
        WindowHeight = WindowHeight,
        ToolboxPaneWidth = ToolboxPaneWidth,
        PropertiesPaneWidth = PropertiesPaneWidth,
        OutputPaneHeight = OutputPaneHeight,
        IsProjectFilesPaneVisible = IsProjectFilesPaneVisible,
        IsScriptListPaneVisible = IsScriptListPaneVisible,
        IsToolboxPaneVisible = IsToolboxPaneVisible,
        IsPropertiesPaneVisible = IsPropertiesPaneVisible,
        IsOutputPaneVisible = IsOutputPaneVisible,
        StepCategoryLayout = StepCategoryLayout,
        WindowLeft = WindowLeft,
        WindowTop = WindowTop,
        DefaultProjectDirectory = DefaultProjectDirectory,
        GeminiApiKey = GeminiApiKey,
        RecordWaitTimeDuringRecording = RecordWaitTimeDuringRecording,
        MergeContinuousKeyboardInput = MergeContinuousKeyboardInput,
        CanvasAppearance = CanvasAppearance.Clone(),
        CanvasAppearanceCustomPresets = CanvasAppearanceCustomPresets
            .Select(preset => new CanvasAppearancePreset
            {
                Id = preset.Id,
                Name = preset.Name,
                Description = preset.Description,
                IsBuiltIn = preset.IsBuiltIn,
                Appearance = preset.Appearance.Clone()
            })
            .ToList()
    };
}
