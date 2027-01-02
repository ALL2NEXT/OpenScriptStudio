using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameFlowStudio.Contracts.Projects;

public sealed class ProjectIntegrityException(string message) : IOException(message);

/// <summary>验证项目模型自身的引用完整性；不检查流程是否完整或可执行。</summary>
public static partial class ProjectIntegrityValidator
{
    public static void Validate(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (!string.Equals(project.Format, ProjectFormat.Identifier, StringComparison.Ordinal))
            throw new ProjectIntegrityException($"不支持的项目格式：{project.Format}。");
        if (project.FormatVersion != ProjectFormat.Version)
            throw new ProjectIntegrityException($"不支持的项目格式版本：{project.FormatVersion}。");
        if (project.Metadata is null) throw new ProjectIntegrityException("项目缺少 metadata。");
        RequireObjectId(project.Metadata.Id, "项目 ID");
        if (string.IsNullOrWhiteSpace(project.Metadata.Name)) throw new ProjectIntegrityException("项目名称不能为空。");
        if (project.Scripts is not { Count: > 0 }) throw new ProjectIntegrityException("项目至少需要一个脚本。");
        if (project.Assets is null) throw new ProjectIntegrityException("assets 不能为 null。");

        var scriptIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var script in project.Scripts)
        {
            if (script is null) throw new ProjectIntegrityException("scripts 中不能包含 null。");
            if (script.Identity is null) throw new ProjectIntegrityException("脚本缺少 identity。");
            RequireScriptId(script.Identity.Id);
            if (!scriptIds.Add(script.Identity.Id)) throw new ProjectIntegrityException($"脚本 ID 重复：{script.Identity.Id}。");
            if (string.IsNullOrWhiteSpace(script.Identity.Name)) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 缺少名称。");
            ValidateScript(script);
        }

        var assetIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var asset in project.Assets)
        {
            if (asset is null) throw new ProjectIntegrityException("assets 中不能包含 null。");
            RequireObjectId(asset.Id, "资源 ID");
            if (!assetIds.Add(asset.Id)) throw new ProjectIntegrityException($"资源 ID 重复：{asset.Id}。");
            if (string.IsNullOrWhiteSpace(asset.Name)) throw new ProjectIntegrityException($"资源 {asset.Id} 缺少名称。");
            if (string.IsNullOrWhiteSpace(asset.Type)) throw new ProjectIntegrityException($"资源 {asset.Id} 缺少类型。");
            if (!HashPattern().IsMatch(asset.ContentHash)) throw new ProjectIntegrityException($"资源 {asset.Id} 的 SHA-256 无效。");
            if (!FormatPattern().IsMatch(asset.Format)) throw new ProjectIntegrityException($"资源 {asset.Id} 的格式无效。");
            if (asset.SizeBytes < 0) throw new ProjectIntegrityException($"资源 {asset.Id} 的大小无效。");
            if (asset.Width is <= 0 || asset.Height is <= 0) throw new ProjectIntegrityException($"资源 {asset.Id} 的图片尺寸无效。");
        }
    }

    private static void ValidateScript(Script script)
    {
        if (script.Workflow is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 缺少 workflow。");
        if (script.Layout is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 缺少 layout。");
        var workflow = script.Workflow;
        if (workflow.Settings is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 缺少 executionSettings。");
        if (workflow.Variables is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 的 variables 不能为 null。");
        if (workflow.Nodes is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 的 nodes 不能为 null。");
        if (workflow.Edges is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 的 edges 不能为 null。");

        foreach (var (name, variable) in workflow.Variables)
        {
            if (string.IsNullOrWhiteSpace(name) || variable is null || variable.Value.ValueKind == JsonValueKind.Undefined)
                throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 包含无效变量定义。");
        }

        var nodeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in workflow.Nodes)
        {
            if (node is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 的 nodes 中包含 null。");
            RequireObjectId(node.Id, "节点 ID");
            if (!nodeIds.Add(node.Id)) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 中节点 ID 重复：{node.Id}。");
            if (string.IsNullOrWhiteSpace(node.Type)) throw new ProjectIntegrityException($"节点 {node.Id} 缺少类型。");
            if (node.Data is null) throw new ProjectIntegrityException($"节点 {node.Id} 缺少 data。");
            if (node.Data.DisplayName is null) throw new ProjectIntegrityException($"节点 {node.Id} 缺少名称。");
            if (node.Data.Parameters is null) throw new ProjectIntegrityException($"节点 {node.Id} 的 parameters 不能为 null。");
        }

        var edgeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edge in workflow.Edges)
        {
            if (edge is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 的 edges 中包含 null。");
            RequireObjectId(edge.Id, "连线 ID");
            if (!edgeIds.Add(edge.Id)) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 中连线 ID 重复：{edge.Id}。");
            if (!nodeIds.Contains(edge.Source)) throw new ProjectIntegrityException($"连线 {edge.Id} 引用了不存在的源节点 {edge.Source}。");
            if (!nodeIds.Contains(edge.Target)) throw new ProjectIntegrityException($"连线 {edge.Id} 引用了不存在的目标节点 {edge.Target}。");
            if (string.IsNullOrWhiteSpace(edge.SourceHandle) || string.IsNullOrWhiteSpace(edge.TargetHandle))
                throw new ProjectIntegrityException($"连线 {edge.Id} 缺少端口标识。");
        }

        var layout = script.Layout;
        if (layout.Nodes is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 的 layout.nodes 不能为 null。");
        if (layout.Groups is null) throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 的 layout.groups 不能为 null。");
        foreach (var (nodeId, nodeLayout) in layout.Nodes)
        {
            if (!nodeIds.Contains(nodeId)) throw new ProjectIntegrityException($"布局引用了不存在的节点 {nodeId}。");
            if (nodeLayout is null || !double.IsFinite(nodeLayout.X) || !double.IsFinite(nodeLayout.Y))
                throw new ProjectIntegrityException($"节点 {nodeId} 的布局坐标无效。");
            if (nodeLayout.Width is <= 0 || nodeLayout.Height is <= 0 || nodeLayout.Width is { } width && !double.IsFinite(width) || nodeLayout.Height is { } height && !double.IsFinite(height))
                throw new ProjectIntegrityException($"节点 {nodeId} 的布局尺寸无效。");
        }
        if (layout.Viewport is { } viewport
            && (!double.IsFinite(viewport.X) || !double.IsFinite(viewport.Y) || !double.IsFinite(viewport.Zoom) || viewport.Zoom <= 0))
            throw new ProjectIntegrityException($"脚本 {script.Identity.Id} 的画布视角无效。");

        var groupIds = new HashSet<string>(StringComparer.Ordinal);
        var groupedNodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in layout.Groups)
        {
            if (group is null) throw new ProjectIntegrityException("layout.groups 中不能包含 null。");
            RequireObjectId(group.Id, "卡片组 ID");
            if (nodeIds.Contains(group.Id) || !groupIds.Add(group.Id)) throw new ProjectIntegrityException($"卡片组 ID 重复：{group.Id}。");
            if (group.Name is null || group.NodeIds is null || group.Position is null || group.Size is null)
                throw new ProjectIntegrityException($"卡片组 {group.Id} 缺少必要字段。");
            if (!double.IsFinite(group.Position.X) || !double.IsFinite(group.Position.Y)
                || !double.IsFinite(group.Size.Width) || !double.IsFinite(group.Size.Height)
                || group.Size.Width <= 0 || group.Size.Height <= 0)
                throw new ProjectIntegrityException($"卡片组 {group.Id} 的几何数据无效。");
            foreach (var nodeId in group.NodeIds)
            {
                if (!nodeIds.Contains(nodeId)) throw new ProjectIntegrityException($"卡片组 {group.Id} 引用了不存在的节点 {nodeId}。");
                if (!groupedNodes.Add(nodeId)) throw new ProjectIntegrityException($"节点 {nodeId} 同时属于多个卡片组或重复分组。");
            }
        }
    }

    private static void RequireScriptId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !ScriptIdPattern().IsMatch(value))
            throw new ProjectIntegrityException($"脚本 ID 无效：{value}。");
    }

    private static void RequireObjectId(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || !ObjectIdPattern().IsMatch(value))
            throw new ProjectIntegrityException($"{label}无效：{value}。");
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectIdPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ScriptIdPattern();

    [GeneratedRegex("^[a-f0-9]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex HashPattern();

    [GeneratedRegex("^[a-z0-9]{1,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex FormatPattern();
}

public static class ProjectAssetReferences
{
    public static IReadOnlySet<string> Find(Project project)
    {
        var references = new HashSet<string>(StringComparer.Ordinal);
        foreach (var script in project.Scripts)
        foreach (var node in script.Workflow.Nodes)
        foreach (var (name, value) in node.Data.Parameters)
        {
            if (!name.EndsWith("AssetId", StringComparison.OrdinalIgnoreCase)
                || value.ValueKind != JsonValueKind.String)
                continue;
            var assetId = value.GetString();
            if (!string.IsNullOrWhiteSpace(assetId)) references.Add(assetId);
        }
        return references;
    }

    public static IReadOnlySet<string> Find(Workflow workflow) => Find(workflow.Nodes);

    public static IReadOnlySet<string> Find(IEnumerable<WorkflowNode> nodes)
    {
        var references = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in nodes)
        foreach (var (name, value) in node.Data.Parameters)
        {
            if (!name.EndsWith("AssetId", StringComparison.OrdinalIgnoreCase)
                || value.ValueKind != JsonValueKind.String)
                continue;
            var assetId = value.GetString();
            if (!string.IsNullOrWhiteSpace(assetId)) references.Add(assetId);
        }
        return references;
    }
}
