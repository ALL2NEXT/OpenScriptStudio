using GameFlowStudio.Contracts.Nodes;
using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Workflow.Validation;
using System.Text.Json;
using GameFlowStudio.Contracts.Projects;

namespace GameFlowStudio.Workflow.Tests;

public sealed class WorkflowValidatorTests
{
    private readonly WorkflowValidator _validator = new();

    [Fact] public void MissingStartFails() { var p = WorkflowEngineTests.NewProject(); p.Nodes.Add(WorkflowEngineTests.Node("end", NodeTypes.End)); Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "start_missing"); }
    [Fact] public void MultipleStartsFail() { var p = WorkflowEngineTests.NewProject(); p.Nodes = [WorkflowEngineTests.Node("a",NodeTypes.Start), WorkflowEngineTests.Node("b",NodeTypes.Start)]; Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "start_multiple"); }
    [Fact] public void InvalidEdgeTargetFails() { var p = Valid(); p.Edges[0].Target = "missing"; Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "edge_target"); }
    [Fact] public void OrphanNodeFails() { var p = Valid(); p.Nodes.Add(WorkflowEngineTests.Action("orphan")); Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "orphan"); }
    [Fact] public void NegativeWaitFails() { var wait = WorkflowEngineTests.Node("wait",NodeTypes.Wait,("durationMs",-1)); var p = ValidWith(wait); Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "parameters"); }
    [Fact] public void DisabledStructuralNodeFails() { var p = Valid(); p.Nodes[0].Data.Enabled = false; Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "structural_disabled"); }
    [Fact] public void OrdinaryCycleFails() { var p = ValidWith(WorkflowEngineTests.Action("a"), WorkflowEngineTests.Action("b")); p.Edges[^1].Target = "a"; Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "cycle"); }
    [Fact] public async Task SuppliedSampleIsValid() { var storage = new GameFlowStudio.Storage.Projects.ProjectStorageService(Microsoft.Extensions.Logging.Abstractions.NullLogger<GameFlowStudio.Storage.Projects.ProjectStorageService>.Instance); var opened = await storage.LoadProjectAsync(Path.Combine(AppContext.BaseDirectory,"samples","basic-example.oss"),CancellationToken.None); try { var script = Assert.Single(opened.Project.Scripts); var snapshot = await ExecutionSnapshotBuilder.CreateAsync(opened.Project,opened.Assets,script.Identity.Id,1,CancellationToken.None); var result = _validator.Validate(snapshot,script.Identity.Id); Assert.True(result.IsValid, string.Join(" | ", result.Errors.Select(e=>e.Message))); } finally { opened.Assets.Dispose(); } }
    [Fact] public async Task SuppliedDefaultProjectIsValidAndUsesStartEndTemplate() { var storage = new GameFlowStudio.Storage.Projects.ProjectStorageService(Microsoft.Extensions.Logging.Abstractions.NullLogger<GameFlowStudio.Storage.Projects.ProjectStorageService>.Instance); var opened = await storage.LoadProjectAsync(Path.Combine(AppContext.BaseDirectory,"samples","default-project.oss"),CancellationToken.None); try { Assert.Equal("默认项目", opened.Project.Metadata.Name); var script = Assert.Single(opened.Project.Scripts); Assert.Equal("主流程", script.Identity.Name); Assert.Equal([NodeTypes.Start, NodeTypes.End], script.Workflow.Nodes.Select(node => node.Type)); var snapshot = await ExecutionSnapshotBuilder.CreateAsync(opened.Project,opened.Assets,script.Identity.Id,1,CancellationToken.None); Assert.True(_validator.Validate(snapshot, script.Identity.Id).IsValid); } finally { opened.Assets.Dispose(); } }
    [Fact] public void InvalidInlineColorParametersFail() { var color = WorkflowEngineTests.Node("color", NodeTypes.ColorCondition, ("targetColor", "not-a-color")); var p = ValidWith(color); Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "detector_parameters" && e.NodeId == "color"); }
    [Fact] public void MouseClickWithoutNodeModeIsValid() { var click = WorkflowEngineTests.Node("click", NodeTypes.MouseClick, ("x", 10), ("y", 20)); Assert.True(_validator.Validate(ValidWith(click)).IsValid); }
    [Fact] public void NumericMouseButtonOutsideEnumFails() { var click = WorkflowEngineTests.Node("click", NodeTypes.MouseClick, ("button", "999"), ("x", 10), ("y", 20)); Assert.Contains(_validator.Validate(ValidWith(click)).Errors, e => e.Code == "parameters" && e.NodeId == "click"); }
    [Fact] public void BackgroundMouseClickCountAboveSafetyLimitFails() { var click = WorkflowEngineTests.Node("click", NodeTypes.MouseClick, ("x", 10), ("y", 20), ("clickCount", 101)); var project = ValidWith(click); project.InteractionMode = ScriptInteractionMode.Background; Assert.Contains(_validator.Validate(project).Errors, e => e.Code == "parameters" && e.NodeId == "click"); }
    [Fact] public void ForegroundMouseClickAllowsLargeCount() { var click = WorkflowEngineTests.Node("click", NodeTypes.MouseClick, ("x", 10), ("y", 20), ("clickCount", 101)); var project = ValidWith(click); project.InteractionMode = ScriptInteractionMode.Foreground; Assert.True(_validator.Validate(project).IsValid); }
    [Fact] public void BackgroundMouseScrollOutsideMessageRangeFails() { var scroll = WorkflowEngineTests.Node("scroll", NodeTypes.MouseScroll, ("x", 10), ("y", 20), ("delta", 40000)); var project = ValidWith(scroll); project.InteractionMode = ScriptInteractionMode.Background; Assert.Contains(_validator.Validate(project).Errors, e => e.Code == "parameters" && e.NodeId == "scroll"); }
    [Fact] public void ForegroundMouseScrollAllowsLargeDelta() { var scroll = WorkflowEngineTests.Node("scroll", NodeTypes.MouseScroll, ("x", 10), ("y", 20), ("delta", 40000)); var project = ValidWith(scroll); project.InteractionMode = ScriptInteractionMode.Foreground; Assert.True(_validator.Validate(project).IsValid); }
    [Fact] public void InvalidRuntimeWindowExecutionModeFails() { var project = Valid(); project.WindowScope = new() { ExecutionMode = (WindowExecutionMode)999 }; Assert.Contains(_validator.Validate(project).Errors, error => error.Code == "window_execution_mode"); }
    [Fact] public void InvalidScriptWindowExecutionModeFails() { var project = Valid(); project.Scripts = [new TestScript { Id = "invalid-mode", WindowScope = new() { ExecutionMode = (WindowExecutionMode)999 } }]; Assert.Contains(_validator.Validate(project).Errors, error => error.Code == "window_execution_mode"); }
    [Fact] public void NegativeDefaultDelayFails() { var project = Valid(); project.DefaultNodeDelayMs = -1; Assert.Contains(_validator.Validate(project).Errors, error => error.Code == "default_delay"); }
    [Fact] public void RemovedWindowScopeNodeFails() { var scope = WorkflowEngineTests.Node("scope", "windowScope"); var project = ValidWith(scope); Assert.Contains(_validator.Validate(project).Errors, error => error.Code == "node_type" && error.NodeId == "scope"); }
    [Fact]
    public void NullPersistedWindowScopePatternsFail()
    {
        var project = Valid();
        project.Scripts =
        [
            new TestScript
            {
                Id = "invalid-patterns",
                WindowScope = new() { MatchPattern = null!, ExcludePattern = null! }
            }
        ];

        Assert.Equal(2, _validator.Validate(project).Errors.Count(error => error.Code == "window_scope_pattern"));
    }
    [Fact]
    public void NullRuntimeWindowScopePatternsFail()
    {
        var project = Valid();
        project.WindowScope = new() { MatchPattern = null!, ExcludePattern = null! };

        Assert.Equal(2, _validator.Validate(project).Errors.Count(error => error.Code == "window_scope_pattern"));
    }
    [Theory]
    [InlineData(ScriptInteractionMode.Foreground, WindowExecutionMode.Parallel)]
    [InlineData(ScriptInteractionMode.Background, WindowExecutionMode.Serial)]
    [InlineData(ScriptInteractionMode.Background, WindowExecutionMode.PseudoParallel)]
    public void RuntimeInteractionModeAndOperationFlowMustMatch(
        ScriptInteractionMode interactionMode,
        WindowExecutionMode operationFlow)
    {
        var project = Valid();
        project.InteractionMode = interactionMode;
        project.WindowScope = new() { ExecutionMode = operationFlow };

        Assert.Contains(_validator.Validate(project).Errors, error => error.Code == "operation_flow");
    }

    [Theory]
    [InlineData(ScriptInteractionMode.Foreground, WindowExecutionMode.Parallel)]
    [InlineData(ScriptInteractionMode.Background, WindowExecutionMode.Serial)]
    [InlineData(ScriptInteractionMode.Background, WindowExecutionMode.PseudoParallel)]
    public void PersistedScriptInteractionModeAndOperationFlowMustMatch(
        ScriptInteractionMode interactionMode,
        WindowExecutionMode operationFlow)
    {
        var project = Valid();
        project.Scripts =
        [
            new TestScript
            {
                Id = "invalid-flow",
                InteractionMode = interactionMode,
                WindowScope = new() { ExecutionMode = operationFlow }
            }
        ];

        Assert.Contains(_validator.Validate(project).Errors, error => error.Code == "operation_flow");
    }

    [Theory]
    [InlineData("interaction")]
    [InlineData("flow")]
    [InlineData("enabled")]
    [InlineData("match")]
    [InlineData("exclude")]
    public void IncompatibleCrossScriptSchedulingFailsValidation(string mismatch)
    {
        var (project, source, target) = JumpProject();
        var targetScope = target.WindowScope!;
        switch (mismatch)
        {
            case "interaction":
                target.InteractionMode = ScriptInteractionMode.Background;
                targetScope.ExecutionMode = WindowExecutionMode.Parallel;
                break;
            case "flow":
                targetScope.ExecutionMode = WindowExecutionMode.PseudoParallel;
                break;
            case "enabled":
                targetScope.Enabled = false;
                break;
            case "match":
                targetScope.MatchPattern = "^Other$";
                break;
            case "exclude":
                targetScope.ExcludePattern = "测试服$";
                break;
        }

        var result = _validator.Validate(project);

        Assert.Contains(result.Errors, error => error.Code == "jump_incompatible" && error.NodeId == "jump");
    }

    [Fact]
    public void BlankCrossScriptPatternsEqualTheirDefaults()
    {
        var (project, source, target) = JumpProject();
        var sourceScope = source.WindowScope!;
        var targetScope = target.WindowScope!;
        sourceScope.MatchPattern = "   ";
        targetScope.MatchPattern = ".*";
        sourceScope.ExcludePattern = "   ";
        targetScope.ExcludePattern = string.Empty;

        var result = _validator.Validate(project);

        Assert.DoesNotContain(result.Errors, error => error.Code == "jump_incompatible");
    }

    [Fact]
    public void ReachableTargetScriptJumpCompatibilityIsValidated()
    {
        var (project, _, target) = JumpProject();
        var targetJump = WorkflowEngineTests.Node(
            "target-jump",
            NodeTypes.Jump,
            ("scriptId", "third"),
            ("actionId", "third-action"));
        target.Nodes.Add(targetJump);
        var third = new TestScript
        {
            Id = "third",
            Name = "third",
            InteractionMode = ScriptInteractionMode.Foreground,
            WindowScope = new()
            {
                Enabled = true,
                MatchPattern = "^Other$",
                ExecutionMode = WindowExecutionMode.Serial
            },
            Nodes = [WorkflowEngineTests.Action("third-action")]
        };
        project.Scripts.Add(third);

        var result = _validator.Validate(project);

        Assert.Contains(
            result.Errors,
            error => error.Code == "jump_incompatible" && error.NodeId == targetJump.Id);
    }
    [Theory]
    [InlineData("screen")]
    [InlineData("windowRelative")]
    public void RemovedCoordinateModeAliasesFail(string coordinateMode)
    {
        var move = WorkflowEngineTests.Node("move", NodeTypes.MouseMove, ("coordinateMode", coordinateMode), ("x", 10), ("y", 20));
        Assert.Contains(_validator.Validate(ValidWith(move)).Errors, error => error.Code == "parameters" && error.NodeId == move.Id);
    }
    [Fact]
    public void RemovedOcrParameterAliasesDoNotSatisfyValidation()
    {
        var ocr = WorkflowEngineTests.Node("ocr", NodeTypes.OcrCondition, ("expectedText", "开始"), ("confidenceThreshold", 0.9));
        Assert.Contains(_validator.Validate(ValidWith(ocr)).Errors, error => error.Code == "detector_parameters" && error.NodeId == ocr.Id);
    }
    [Fact]
    public void BackgroundTargetScriptLimitsAreValidatedBeforeJumpExecution()
    {
        var jump = WorkflowEngineTests.Node(
            "jump",
            NodeTypes.Jump,
            ("scriptId", "target"),
            ("actionId", "target-click"));
        var project = ValidWith(jump);
        var source = new TestScript { Id = "source", Name = "源脚本", Nodes = project.Nodes, Edges = project.Edges };
        var targetClick = WorkflowEngineTests.Node("target-click", NodeTypes.MouseClick, ("x", 10), ("y", 20), ("clickCount", 101));
        var target = new TestScript
        {
            Id = "target",
            Name = "目标脚本",
            InteractionMode = ScriptInteractionMode.Background,
            WindowScope = new() { ExecutionMode = WindowExecutionMode.Parallel },
            Nodes = [targetClick]
        };
        project.Scripts = [source, target];
        project.SelectedScriptId = source.Id;

        var result = _validator.Validate(project);

        Assert.Contains(result.Errors, error => error.Code == "parameters" && error.NodeId == targetClick.Id);
    }
    [Fact]
    public void UnrelatedDraftScriptDoesNotBlockActiveScript()
    {
        var project = Valid();
        var source = new TestScript { Id = "source", Name = "源脚本", Nodes = project.Nodes, Edges = project.Edges };
        var draft = new TestScript
        {
            Id = "draft",
            Name = "草稿脚本",
            Nodes = [WorkflowEngineTests.Node("unfinished", NodeTypes.RunProgram, ("path", ""))]
        };
        project.Scripts = [source, draft];
        project.SelectedScriptId = source.Id;

        Assert.True(_validator.Validate(project).IsValid);
    }
    [Fact] public void DuplicateScriptIdsFail() { var p = Valid(); p.Scripts = [new TestScript { Id = "same" }, new TestScript { Id = "same" }]; Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "script_id"); }
    [Fact] public void MissingActiveScriptFails() { var p = Valid(); p.Scripts = [new TestScript { Id = "one" }]; p.SelectedScriptId = "missing"; Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "active_script"); }
    [Fact] public void ActiveScriptWithoutScriptsFails() { var p = Valid(); p.SelectedScriptId = "missing"; Assert.Contains(_validator.Validate(p).Errors, e => e.Code == "active_script"); }
    [Fact]
    public void EmptyEdgeEndpointsAreAggregatedAsValidationErrors()
    {
        var p = Valid();
        p.Edges[0].Source = null!;
        p.Edges[0].Target = null!;

        var result = _validator.Validate(p);

        Assert.Contains(result.Errors, error => error.Code == "edge_source");
        Assert.Contains(result.Errors, error => error.Code == "edge_target");
    }
    [Fact]
    public void EmptyNodeIdIsReportedWithoutInterruptingValidation()
    {
        var p = Valid();
        p.Nodes[0].Id = null!;

        var result = _validator.Validate(p);

        Assert.Contains(result.Errors, error => error.Code == "node_id");
    }
    private static TestWorkflow Valid() => ValidWith();

    private static (TestWorkflow Project, TestScript Source, TestScript Target) JumpProject()
    {
        var jump = WorkflowEngineTests.Node(
            "jump",
            NodeTypes.Jump,
            ("scriptId", "target"),
            ("actionId", "target-action"));
        var project = ValidWith(jump);
        var source = new TestScript
        {
            Id = "source",
            Name = "source",
            InteractionMode = ScriptInteractionMode.Foreground,
            WindowScope = new()
            {
                Enabled = true,
                MatchPattern = "^Game$",
                ExecutionMode = WindowExecutionMode.Serial
            },
            Nodes = project.Nodes,
            Edges = project.Edges
        };
        var target = new TestScript
        {
            Id = "target",
            Name = "target",
            InteractionMode = ScriptInteractionMode.Foreground,
            WindowScope = new()
            {
                Enabled = true,
                MatchPattern = "^Game$",
                ExecutionMode = WindowExecutionMode.Serial
            },
            Nodes = [WorkflowEngineTests.Action("target-action")]
        };
        project.Scripts = [source, target];
        project.SelectScript(source);
        return (project, source, target);
    }

    private static TestWorkflow ValidWith(params WorkflowNode[] middle)
    {
        var p = WorkflowEngineTests.NewProject(); var start = WorkflowEngineTests.Node("start",NodeTypes.Start); var end = WorkflowEngineTests.Node("end",NodeTypes.End); p.Nodes = [start, .. middle, end];
        var nodes = p.Nodes; for (var i=0;i<nodes.Count-1;i++) p.Edges.Add(WorkflowEngineTests.Edge(nodes[i],"output",nodes[i+1])); return p;
    }
}
