using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Results;
using GameFlowStudio.Contracts.Services;
using WorkflowModel = GameFlowStudio.Contracts.Projects.Workflow;

namespace GameFlowStudio.Workflow.Tests;

/// <summary>测试夹具：允许按脚本书写用例，执行前统一转换为冻结 ExecutionSnapshot。</summary>
internal sealed class TestWorkflow
{
    public ProjectMetadata Project { get; set; } = new() { Id = "test", Name = "test" };
    public List<TestScript> Scripts { get; set; } = [];
    public Dictionary<string, ProjectVariable> Variables { get; set; } = new(StringComparer.Ordinal);
    public List<WorkflowNode> Nodes { get; set; } = [];
    public List<WorkflowEdge> Edges { get; set; } = [];
    public string? SelectedScriptId { get; set; }
    public ScriptWindowScope? WindowScope { get; set; }
    public int? DefaultNodeDelayMs { get; set; }
    public ScriptInteractionMode InteractionMode { get; set; } = ScriptInteractionMode.Foreground;

    public void SelectScript(TestScript script)
    {
        SelectedScriptId = script.Id;
        Variables = script.Variables;
        Nodes = script.Nodes;
        Edges = script.Edges;
        WindowScope = script.WindowScope;
        DefaultNodeDelayMs = script.DefaultNodeDelayMs;
        InteractionMode = script.InteractionMode;
    }

    public void SelectScript(Script script)
    {
        SelectedScriptId = script.Identity.Id;
        Variables = script.Workflow.Variables;
        Nodes = script.Workflow.Nodes;
        Edges = script.Workflow.Edges;
        WindowScope = script.Workflow.Settings.WindowScope;
        DefaultNodeDelayMs = script.Workflow.Settings.DefaultNodeDelayMs;
        InteractionMode = script.Workflow.Settings.InteractionMode;
    }

    public ExecutionSnapshot ToSnapshot(string? startScriptId = null, bool includeAllScripts = false)
    {
        if (SelectedScriptId is not null)
        {
            var active = Scripts.FirstOrDefault(script => script.Id == SelectedScriptId);
            if (active is not null)
            {
                active.Variables = Variables;
                active.Nodes = Nodes;
                active.Edges = Edges;
                active.WindowScope = WindowScope ?? active.WindowScope;
                active.DefaultNodeDelayMs = DefaultNodeDelayMs ?? active.DefaultNodeDelayMs;
                active.InteractionMode = InteractionMode;
            }
        }

        var scripts = Scripts.Count > 0
            ? Scripts
            : [new TestScript
            {
                Id = "script-test",
                Name = Project.Name,
                WindowScope = WindowScope ?? new(),
                DefaultNodeDelayMs = DefaultNodeDelayMs ?? 0,
                InteractionMode = InteractionMode,
                Variables = Variables,
                Nodes = Nodes,
                Edges = Edges
            }];
        var startId = startScriptId ?? SelectedScriptId ?? scripts[0].Id;
        var selectedScripts = scripts;
        if (!includeAllScripts && SelectedScriptId is not null && scripts.Any(script => script.Id == SelectedScriptId))
        {
            var byId = scripts.GroupBy(script => script.Id).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<TestScript>();
            queue.Enqueue(byId[SelectedScriptId]);
            visited.Add(SelectedScriptId);
            selectedScripts = [];
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                selectedScripts.Add(current);
                foreach (var jump in current.Nodes.Where(node => node.Type == GameFlowStudio.Contracts.Nodes.NodeTypes.Jump))
                {
                    if (!jump.Data.Parameters.TryGetValue("scriptId", out var value)
                        || value.ValueKind != System.Text.Json.JsonValueKind.String)
                        continue;
                    var targetId = value.GetString();
                    if (targetId is not null && visited.Add(targetId) && byId.TryGetValue(targetId, out var target))
                        queue.Enqueue(target);
                }
            }
        }
        var snapshot = new ExecutionSnapshot
        {
            ProjectId = Project.Id,
            ProjectName = Project.Name,
            StartScriptId = startId,
            Revision = 1,
            Scripts = selectedScripts.Select(script => new ExecutionScript
            {
                Id = script.Id,
                Name = script.Name,
                Settings = new WorkflowExecutionSettings
                {
                    WindowScope = script.WindowScope ?? new(),
                    InteractionMode = script.InteractionMode,
                    DefaultNodeDelayMs = script.DefaultNodeDelayMs
                },
                Variables = script.Variables,
                Nodes = script.Nodes,
                Edges = script.Edges
            }).ToList()
        };
        foreach (var assetId in snapshot.Scripts.SelectMany(script => ProjectAssetReferences.Find(new WorkflowModel { Nodes = script.Nodes })))
        {
            snapshot.Assets.Add(new ExecutionAsset
            {
                AssetId = assetId,
                Format = "png",
                ContentHash = new string('0', 64),
                Content = TestAssetBytes
            });
        }
        return snapshot;
    }

    private static readonly byte[] TestAssetBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01
    ];
}

internal sealed class TestScript
{
    private readonly Script _model;

    public TestScript() : this(new Script())
    {
        _model.Identity.Id = "script";
        _model.Identity.Name = "script";
        _model.Workflow.Settings.DefaultNodeDelayMs = 2000;
    }

    private TestScript(Script model) => _model = model;

    public string Id { get => _model.Identity.Id; set => _model.Identity.Id = value; }
    public string Name { get => _model.Identity.Name; set => _model.Identity.Name = value; }
    public ScriptWindowScope? WindowScope
    {
        get => _model.Workflow.Settings.WindowScope;
        set => _model.Workflow.Settings.WindowScope = value ?? new();
    }
    public ScriptInteractionMode InteractionMode
    {
        get => _model.Workflow.Settings.InteractionMode;
        set => _model.Workflow.Settings.InteractionMode = value;
    }
    public int DefaultNodeDelayMs
    {
        get => _model.Workflow.Settings.DefaultNodeDelayMs;
        set => _model.Workflow.Settings.DefaultNodeDelayMs = value;
    }
    public Dictionary<string, ProjectVariable> Variables
    {
        get => _model.Workflow.Variables;
        set => _model.Workflow.Variables = value;
    }
    public List<WorkflowNode> Nodes
    {
        get => _model.Workflow.Nodes;
        set => _model.Workflow.Nodes = value;
    }
    public List<WorkflowEdge> Edges
    {
        get => _model.Workflow.Edges;
        set => _model.Workflow.Edges = value;
    }

    public static implicit operator Script(TestScript script) => script._model;

    public static implicit operator TestScript(Script script) => new(script);
}

internal static class TestWorkflowExtensions
{
    public static Task RunAsync(this IWorkflowRunner runner, TestWorkflow workflow, CancellationToken cancellationToken)
    {
        var snapshot = workflow.ToSnapshot(includeAllScripts: true);
        return runner.RunAsync(
            new WorkflowExecutionPlan(snapshot, snapshot.StartScriptId),
            new WorkflowRunContext(snapshot.SnapshotId, snapshot.ProjectId, snapshot.StartScriptId)
            {
                Assets = new ExecutionSnapshotAssetResolver(snapshot)
            },
            cancellationToken);
    }

    public static WorkflowValidationResult Validate(this IWorkflowValidator validator, TestWorkflow workflow)
    {
        var snapshot = workflow.ToSnapshot();
        return validator.Validate(snapshot, snapshot.StartScriptId);
    }

    public static WorkflowValidationResult Validate(this GameFlowStudio.Workflow.Validation.WorkflowValidator validator, TestWorkflow workflow)
    {
        var snapshot = workflow.ToSnapshot();
        return validator.Validate(snapshot, snapshot.StartScriptId);
    }
}
