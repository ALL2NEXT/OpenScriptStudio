using GameFlowStudio.Contracts.Nodes;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Storage.Projects;

namespace GameFlowStudio.Desktop.Services;

internal static class ProjectFactory
{
    public static ProjectSession CreateSession()
    {
        var project = new Project { Metadata = new ProjectMetadata { Id = PersistentIds.NewProjectId() } };
        var script = CreateScript("主流程", PersistentIds.NewScriptId());
        project.Scripts.Add(script);
        return new ProjectSession(project, new ProjectAssetStore(), filePath: null, revision: 1, savedRevision: 0);
    }

    public static Script CreateScript(string name, string? id = null)
    {
        var script = new Script { Identity = new ScriptIdentity { Id = id ?? PersistentIds.NewScriptId(), Name = name } };
        var start = Node(NodeTypes.Start, "开始");
        var end = Node(NodeTypes.End, "结束");
        script.Workflow.Nodes.Add(start);
        script.Workflow.Nodes.Add(end);
        script.Layout.Nodes[start.Id] = new NodeLayout { X = 120, Y = 180 };
        script.Layout.Nodes[end.Id] = new NodeLayout { X = 310, Y = 180 };
        script.Workflow.Edges.Add(new WorkflowEdge
        {
            Id = PersistentIds.NewEdgeId(),
            Source = start.Id,
            Target = end.Id
        });
        return script;
    }

    private static WorkflowNode Node(string type, string name) => new()
    {
        Id = PersistentIds.NewNodeId(),
        Type = type,
        Data = new WorkflowNodeData { DisplayName = name, Enabled = true }
    };
}
