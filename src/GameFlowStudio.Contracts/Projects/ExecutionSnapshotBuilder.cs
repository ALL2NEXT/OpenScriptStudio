using System.Text.Json;
using GameFlowStudio.Contracts.Nodes;
using GameFlowStudio.Contracts.Services;

namespace GameFlowStudio.Contracts.Projects;

public static class ExecutionSnapshotBuilder
{
    private static readonly JsonSerializerOptions CloneOptions = new(ProjectJson.Options) { WriteIndented = false };

    public static async Task<ExecutionSnapshot> CreateAsync(
        Project project,
        IProjectAssetStore assets,
        string startScriptId,
        long revision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(assets);
        ProjectIntegrityValidator.Validate(project);
        var start = project.FindScript(startScriptId)
            ?? throw new InvalidOperationException($"起始脚本 {startScriptId} 不存在。");
        var scriptById = project.Scripts.ToDictionary(script => script.Identity.Id, StringComparer.Ordinal);
        var included = new List<Script>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<Script>();
        pending.Enqueue(start);
        visited.Add(start.Identity.Id);
        while (pending.Count > 0)
        {
            var script = pending.Dequeue();
            included.Add(script);
            foreach (var node in script.Workflow.Nodes.Where(node => node.Type == NodeTypes.Jump))
            {
                if (!node.Data.Parameters.TryGetValue("scriptId", out var value)
                    || value.ValueKind != JsonValueKind.String)
                    continue;
                var (targetId, _) = GetJumpTarget(node);
                if (targetId is not null
                    && visited.Add(targetId)
                    && scriptById.TryGetValue(targetId, out var target))
                    pending.Enqueue(target);
            }
        }

        var snapshot = new ExecutionSnapshot
        {
            ProjectId = project.Metadata.Id,
            ProjectName = project.Metadata.Name,
            Revision = revision,
            StartScriptId = startScriptId,
            Scripts = included.Select(ToExecutionScript).ToList()
        };
        var referencedAssets = included
            .SelectMany(script => ProjectAssetReferences.Find(script.Workflow))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal);
        foreach (var assetId in referencedAssets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resolved = await assets.ResolveAsync(assetId, cancellationToken).ConfigureAwait(false);
            if (resolved is null) continue;
            snapshot.Assets.Add(new ExecutionAsset
            {
                AssetId = resolved.AssetId,
                Format = resolved.Format,
                ContentHash = resolved.ContentHash,
                Content = resolved.Content.ToArray()
            });
        }
        return snapshot;
    }

    private static ExecutionScript ToExecutionScript(Script script)
    {
        var serverWorkflow = new ExecutionScript
        {
            Id = script.Identity.Id,
            Name = script.Identity.Name
        };
        var workflow = script.Workflow;
        serverWorkflow.Settings = ProjectJson.Clone(workflow.Settings);
        serverWorkflow.Variables = workflow.Variables.ToDictionary(
            pair => pair.Key,
            pair => new ProjectVariable { Type = pair.Value.Type, Value = pair.Value.Value.Clone() },
            StringComparer.Ordinal);
        serverWorkflow.Nodes = workflow.Nodes.Select(node => new WorkflowNode
        {
            Id = node.Id,
            Type = node.Type,
            Data = new WorkflowNodeData
            {
                DisplayName = node.Data.DisplayName,
                Enabled = node.Data.Enabled,
                Parameters = node.Data.Parameters.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value.Clone(),
                    StringComparer.Ordinal)
            }
        }).ToList();
        serverWorkflow.Edges = JsonSerializer.Deserialize<List<WorkflowEdge>>(
            JsonSerializer.SerializeToUtf8Bytes(workflow.Edges, CloneOptions), CloneOptions) ?? [];
        return serverWorkflow;
    }

    private static (string? ScriptId, string? ActionId) GetJumpTarget(WorkflowNode node)
    {
        static string? Read(WorkflowNode value, string name) =>
            value.Data.Parameters.TryGetValue(name, out var element) && element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : null;
        return (Read(node, "scriptId"), Read(node, "actionId"));
    }
}
