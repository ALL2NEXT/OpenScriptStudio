using System.Collections.Concurrent;
using GameFlowStudio.Contracts.Results;
using GameFlowStudio.Contracts.Services;

namespace GameFlowStudio.Contracts.Projects;

/// <summary>运行时所需的完整冻结输入。仅包含执行逻辑和实际依赖的内部资源。</summary>
public sealed class ExecutionSnapshot
{
    public string ProjectId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string SnapshotId { get; set; } = $"snapshot-{Guid.NewGuid():N}";
    public long Revision { get; set; }
    public string StartScriptId { get; set; } = string.Empty;
    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<ExecutionScript> Scripts { get; set; } = [];
    public List<ExecutionAsset> Assets { get; set; } = [];

    public ExecutionScript? FindScript(string? scriptId) =>
        string.IsNullOrWhiteSpace(scriptId)
            ? null
            : Scripts.FirstOrDefault(script => string.Equals(script.Id, scriptId, StringComparison.Ordinal));

    public ExecutionScript RequireStartScript()
    {
        if (string.IsNullOrWhiteSpace(StartScriptId))
            throw new InvalidDataException("执行快照没有起始脚本。");
        return FindScript(StartScriptId)
            ?? throw new InvalidDataException($"执行快照中不存在起始脚本 {StartScriptId}。");
    }
}

public sealed class ExecutionScript
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public WorkflowExecutionSettings Settings { get; set; } = new();
    public Dictionary<string, ProjectVariable> Variables { get; set; } = new(StringComparer.Ordinal);
    public List<WorkflowNode> Nodes { get; set; } = [];
    public List<WorkflowEdge> Edges { get; set; } = [];
}

public sealed class ExecutionAsset
{
    public string AssetId { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
}

public sealed record WorkflowRunContext(string SnapshotId, string ProjectId, string StartScriptId)
{
    public IAssetResolver? Assets { get; init; }
}

/// <summary>一次运行使用的脚本索引，由 Runtime 在验证后构建并交给 WorkflowRunner。</summary>
public sealed class WorkflowExecutionPlan
{
    private readonly Dictionary<string, ScriptExecutionGraph> _scripts;

    public WorkflowExecutionPlan(ExecutionSnapshot snapshot, string startScriptId)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var scripts = new Dictionary<string, ScriptExecutionGraph>(StringComparer.Ordinal);
        foreach (var script in snapshot.Scripts)
        {
            if (script is null || string.IsNullOrWhiteSpace(script.Id) || scripts.ContainsKey(script.Id)) continue;
            scripts.Add(script.Id, new ScriptExecutionGraph(script));
        }

        _scripts = scripts;
        InitialGraph = scripts.TryGetValue(startScriptId, out var indexed)
            ? indexed
            : throw new InvalidDataException($"执行计划中不存在起始脚本 {startScriptId}。");
    }

    public ScriptExecutionGraph InitialGraph { get; }

    public (ScriptExecutionGraph Graph, WorkflowNode Node) ResolveJump(WorkflowJumpTarget target)
    {
        if (string.IsNullOrWhiteSpace(target.ScriptId) || !_scripts.TryGetValue(target.ScriptId, out var graph))
            throw new InvalidOperationException($"跳转目标脚本不存在：{target.ScriptId}。");

        return (graph, graph.ResolveJumpTarget(target.ActionId));
    }
}

public sealed class ScriptExecutionGraph
{
    private readonly Dictionary<string, WorkflowNode[]> _nodes;
    private readonly Dictionary<(string SourceId, string SourceHandle), WorkflowEdge[]> _outgoingEdges;
    private readonly WorkflowNode[] _startNodes;

    public ScriptExecutionGraph(ExecutionScript script)
    {
        Script = script;
        var nodes = script.Nodes ?? [];
        var edges = script.Edges ?? [];
        _nodes = nodes
            .Where(node => node is not null && node.Id is not null)
            .GroupBy(node => node.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        _outgoingEdges = edges
            .Where(edge => edge is not null)
            .GroupBy(edge => (edge.Source, edge.SourceHandle))
            .ToDictionary(group => group.Key, group => group.ToArray());
        _startNodes = nodes
            .Where(node => node is not null && node.Type == Contracts.Nodes.NodeTypes.Start)
            .ToArray();
    }

    public ExecutionScript Script { get; }

    public WorkflowNode StartNode => _startNodes.Length switch
    {
        1 => _startNodes[0],
        0 => throw new InvalidOperationException($"脚本 {Script.Id} 没有开始节点。"),
        _ => throw new InvalidOperationException($"脚本 {Script.Id} 包含多个开始节点。")
    };

    public WorkflowNode ResolveJumpTarget(string nodeId)
    {
        if (string.IsNullOrWhiteSpace(nodeId) || !_nodes.TryGetValue(nodeId, out var matches))
            throw new InvalidOperationException($"跳转目标动作不存在：{nodeId}（脚本 {Script.Id}）。");
        if (matches.Length != 1)
            throw new InvalidOperationException($"跳转目标动作不唯一：{nodeId}（脚本 {Script.Id}）。");
        return matches[0];
    }

    public WorkflowNode ResolveNext(WorkflowNode current, string handle)
    {
        if (!_outgoingEdges.TryGetValue((current.Id, handle), out var edges))
            throw new InvalidOperationException($"节点 {current.Data.DisplayName} 的 {handle} 出口没有连接。");
        if (edges.Length != 1)
            throw new InvalidOperationException($"节点 {current.Data.DisplayName} 的 {handle} 出口包含多个连接。");

        var targetId = edges[0].Target;
        if (!_nodes.TryGetValue(targetId, out var targets))
            throw new InvalidOperationException(
                $"节点 {current.Data.DisplayName} 的 {handle} 出口指向不存在的节点 {targetId}。");
        if (targets.Length != 1)
            throw new InvalidOperationException(
                $"节点 {current.Data.DisplayName} 的 {handle} 出口指向重复节点 ID {targetId}。");
        return targets[0];
    }
}

/// <summary>执行快照资源解析器；不接触项目文件、磁盘路径或编辑会话。</summary>
public sealed class ExecutionSnapshotAssetResolver(ExecutionSnapshot snapshot) : IAssetResolver
{
    private readonly ConcurrentDictionary<string, ResolvedAsset?> _cache = new(StringComparer.Ordinal);

    public ValueTask<ResolvedAsset?> ResolveAsync(string assetId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_cache.TryGetValue(assetId, out var cached))
            return ValueTask.FromResult(cached);
        var asset = snapshot.Assets.FirstOrDefault(item => string.Equals(item.AssetId, assetId, StringComparison.Ordinal));
        var resolved = asset is null
            ? null
            : new ResolvedAsset(asset.AssetId, asset.Format, asset.ContentHash, asset.Content.AsMemory());
        _cache[assetId] = resolved;
        return ValueTask.FromResult(resolved);
    }
}
