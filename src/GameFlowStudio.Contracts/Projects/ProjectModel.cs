using System.Text.Json;
using System.Text.Json.Serialization;
using GameFlowStudio.Contracts.Enums;

namespace GameFlowStudio.Contracts.Projects;

public static class ProjectFormat
{
    public const string Identifier = "OpenScriptStudio";
    public const int Version = 1;
    public const string Extension = ".oss";
    public const string ManifestEntry = "manifest.json";
    public const string AssetIndexEntry = "assets/index.json";
}

/// <summary>可独立保存、移动和执行的项目文档。项目对象不持有编辑会话状态。</summary>
public sealed class Project
{
    public string Format { get; set; } = ProjectFormat.Identifier;
    public int FormatVersion { get; set; } = ProjectFormat.Version;
    public ProjectMetadata Metadata { get; set; } = new();
    public List<Script> Scripts { get; set; } = [];
    public List<ProjectAsset> Assets { get; set; } = [];

    public Script? FindScript(string? scriptId) =>
        string.IsNullOrWhiteSpace(scriptId)
            ? null
            : Scripts.FirstOrDefault(script => string.Equals(script.Identity.Id, scriptId, StringComparison.Ordinal));
}

public sealed class ProjectMetadata
{
    public string Id { get; set; } = $"project-{Guid.NewGuid():N}";
    public string Name { get; set; } = "未命名项目";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Script
{
    public ScriptIdentity Identity { get; set; } = new();
    public Workflow Workflow { get; set; } = new();
    public ScriptLayout Layout { get; set; } = new();
}

public sealed class ScriptIdentity
{
    public string Id { get; set; } = PersistentIds.NewScriptId();
    public string Name { get; set; } = "主流程";
}

public sealed class Workflow
{
    public WorkflowExecutionSettings Settings { get; set; } = new();
    public Dictionary<string, ProjectVariable> Variables { get; set; } = new(StringComparer.Ordinal);
    public List<WorkflowNode> Nodes { get; set; } = [];
    public List<WorkflowEdge> Edges { get; set; } = [];
}

public sealed class WorkflowExecutionSettings
{
    public ScriptWindowScope WindowScope { get; set; } = new();
    public ScriptInteractionMode InteractionMode { get; set; } = ScriptInteractionMode.Foreground;
    public int DefaultNodeDelayMs { get; set; } = 2000;
}

public sealed class ScriptWindowScope
{
    public bool Enabled { get; set; }
    public string MatchPattern { get; set; } = ".*";
    public string ExcludePattern { get; set; } = string.Empty;
    public WindowExecutionMode ExecutionMode { get; set; } = WindowExecutionMode.Serial;
}

public sealed class ProjectVariable
{
    public VariableType Type { get; set; }
    public JsonElement Value { get; set; }
}

public sealed class WorkflowNode
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public WorkflowNodeData Data { get; set; } = new();
}

public sealed class WorkflowNodeData
{
    public string DisplayName { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public Dictionary<string, JsonElement> Parameters { get; set; } = new(StringComparer.Ordinal);
}

public sealed class WorkflowEdge
{
    public string Id { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string SourceHandle { get; set; } = "output";
    public string Target { get; set; } = string.Empty;
    public string TargetHandle { get; set; } = "input";
}

/// <summary>纯编辑器布局数据，所有条目通过稳定 ID 关联执行模型。</summary>
public sealed class ScriptLayout
{
    public Dictionary<string, NodeLayout> Nodes { get; set; } = new(StringComparer.Ordinal);
    public List<CanvasGroup> Groups { get; set; } = [];
    public CanvasViewport? Viewport { get; set; }
}

public sealed class NodeLayout
{
    public double X { get; set; }
    public double Y { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
}

public sealed class CanvasPoint
{
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class CanvasSize
{
    public double Width { get; set; }
    public double Height { get; set; }
}

public sealed class CanvasGroup
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = "卡片组";
    public List<string> NodeIds { get; set; } = [];
    public CanvasPoint Position { get; set; } = new();
    public CanvasSize Size { get; set; } = new() { Width = 420, Height = 260 };
    public bool Collapsed { get; set; }
}

public sealed class CanvasViewport
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Zoom { get; set; } = 1;
}

public sealed class ProjectAsset
{
    public string Id { get; set; } = PersistentIds.NewAssetId();
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "imageTemplate";
    public string ContentHash { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
}

public static class PersistentIds
{
    public static string NewProjectId() => $"project-{Guid.NewGuid():N}";
    public static string NewScriptId() => $"script-{Guid.NewGuid():N}";
    public static string NewNodeId() => $"node-{Guid.NewGuid():N}";
    public static string NewEdgeId() => $"edge-{Guid.NewGuid():N}";
    public static string NewGroupId() => $"group-{Guid.NewGuid():N}";
    public static string NewAssetId() => $"asset-{Guid.NewGuid():N}";
}

/// <summary>项目数据在内存、文件协议与编辑器边界之间复用的唯一 JSON 配置。</summary>
public static class ProjectJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        MaxDepth = 64,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static JsonElement Element<T>(T value) => JsonSerializer.SerializeToElement(value, Options);

    public static T Clone<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, Options), Options)
        ?? throw new InvalidDataException("无法克隆项目数据。");
}
