using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Contracts.Nodes;
using GameFlowStudio.Contracts.Recording;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Workflow.Validation;
using WorkflowModel = GameFlowStudio.Contracts.Projects.Workflow;

namespace GameFlowStudio.Workflow.Tests;

public sealed class RecordedScriptFactoryTests
{
    [Fact]
    public void RecordedActionsCreateAValidLinearScriptWithCapturedTiming()
    {
        RecordedInputAction[] actions =
        [
            new()
            {
                Kind = RecordedInputActionKind.MouseClick,
                OffsetMilliseconds = 100,
                X = -25,
                Y = 40,
                Button = MouseButtonType.Right
            },
            new()
            {
                Kind = RecordedInputActionKind.MouseDrag,
                OffsetMilliseconds = 1000,
                DurationMilliseconds = 300,
                X = 10,
                Y = 20,
                EndX = 200,
                EndY = 220
            },
            new()
            {
                Kind = RecordedInputActionKind.KeyPress,
                OffsetMilliseconds = 1400,
                DurationMilliseconds = 100,
                Key = "Ctrl+A"
            },
            new()
            {
                Kind = RecordedInputActionKind.MouseScroll,
                OffsetMilliseconds = 1600,
                X = 300,
                Y = 400,
                Delta = -120
            }
        ];

        var script = RecordedScriptFactory.Create("录制 1", "2", actions);
        var project = new TestWorkflow();
        project.Scripts.Add(script);
        project.SelectScript(script);

        Assert.Equal(0, script.Workflow.Settings.DefaultNodeDelayMs);
        Assert.Equal(
            [
                NodeTypes.Start,
                NodeTypes.MouseClick,
                NodeTypes.Wait,
                NodeTypes.MouseDrag,
                NodeTypes.Wait,
                NodeTypes.KeyPress,
                NodeTypes.Wait,
                NodeTypes.MouseScroll,
                NodeTypes.End
            ],
            script.Workflow.Nodes.Select(node => node.Type));
        Assert.Equal(900, script.Workflow.Nodes[2].Data.Parameters["durationMs"].GetInt32());
        Assert.Equal(100, script.Workflow.Nodes[4].Data.Parameters["durationMs"].GetInt32());
        Assert.Equal(100, script.Workflow.Nodes[6].Data.Parameters["durationMs"].GetInt32());
        Assert.Equal("absolute", script.Workflow.Nodes[1].Data.Parameters["coordinateMode"].GetString());
        Assert.Equal(ScriptInteractionMode.Foreground, script.Workflow.Settings.InteractionMode);
        Assert.DoesNotContain("clickMode", script.Workflow.Nodes[1].Data.Parameters.Keys);
        Assert.DoesNotContain("inputMode", script.Workflow.Nodes[3].Data.Parameters.Keys);
        Assert.DoesNotContain("inputMode", script.Workflow.Nodes[5].Data.Parameters.Keys);
        Assert.DoesNotContain("inputMode", script.Workflow.Nodes[7].Data.Parameters.Keys);
        Assert.Equal(-25, script.Workflow.Nodes[1].Data.Parameters["x"].GetInt32());
        Assert.Equal("right", script.Workflow.Nodes[1].Data.Parameters["button"].GetString());
        Assert.Equal(script.Workflow.Nodes.Count - 1, script.Workflow.Edges.Count);
        Assert.All(
            script.Workflow.Edges.Select((edge, index) => (edge, index)),
            item =>
            {
                Assert.Equal(script.Workflow.Nodes[item.index].Id, item.edge.Source);
                Assert.Equal(script.Workflow.Nodes[item.index + 1].Id, item.edge.Target);
            });
        Assert.True(new WorkflowValidator().Validate(project).IsValid);
    }

    [Fact]
    public void EmptyRecordingStillCreatesAValidStartToEndScript()
    {
        var script = RecordedScriptFactory.Create("空录制", "3", []);
        var project = new TestWorkflow();
        project.Scripts.Add(script);
        project.SelectScript(script);

        Assert.Equal([NodeTypes.Start, NodeTypes.End], script.Workflow.Nodes.Select(node => node.Type));
        Assert.Single(script.Workflow.Edges);
        Assert.True(new WorkflowValidator().Validate(project).IsValid);
    }

    [Fact]
    public void SubThresholdGapDoesNotCreateAWaitNode()
    {
        RecordedInputAction[] actions =
        [
            new()
            {
                Kind = RecordedInputActionKind.KeyPress,
                OffsetMilliseconds = 100,
                DurationMilliseconds = 50,
                Key = "A"
            },
            new()
            {
                Kind = RecordedInputActionKind.KeyPress,
                OffsetMilliseconds = 165,
                DurationMilliseconds = 50,
                Key = "B"
            }
        ];

        var script = RecordedScriptFactory.Create("快速按键", "4", actions);

        Assert.Equal(
            [NodeTypes.Start, NodeTypes.TextInput, NodeTypes.End],
            script.Workflow.Nodes.Select(node => node.Type));
        Assert.Equal("AB", script.Workflow.Nodes[1].Data.Parameters["text"].GetString());
    }

    [Fact]
    public void RecordedScriptUsesCompactLeftToRightRows()
    {
        var actions = Enumerable
            .Range(0, 13)
            .Select(index => new RecordedInputAction
            {
                Kind = RecordedInputActionKind.KeyPress,
                OffsetMilliseconds = index * 10,
                Key = "Ctrl+A"
            })
            .ToArray();

        var script = RecordedScriptFactory.Create("紧凑录制", "5", actions);
        Assert.All(
            script.Workflow.Nodes.Select((node, index) => (node, index)),
            item =>
            {
                var layout = script.Layout.Nodes[item.node.Id];
                Assert.Equal(48 + item.index % 6 * 190, layout.X);
                Assert.Equal(48 + item.index / 6 * 120, layout.Y);
            });
    }

    [Fact]
    public void RecordingAboveTheActionLimitIsRejected()
    {
        var action = new RecordedInputAction
        {
            Kind = RecordedInputActionKind.KeyPress,
            Key = "A"
        };
        var actions = Enumerable
            .Repeat(action, InputRecordingLimits.MaxActions + 1)
            .ToArray();

        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => RecordedScriptFactory.Create("过长录制", "6", actions));

        Assert.Contains(InputRecordingLimits.MaxActions.ToString(), error.Message);
    }

    [Fact]
    public void ScreenRecordingIsAppendedBeforeCurrentEndWithoutChangingScriptSettings()
    {
        var source = CreateBaseScript();
        source.Workflow.Settings.DefaultNodeDelayMs = 1350;
        source.Workflow.Settings.InteractionMode = ScriptInteractionMode.Background;
        source.Workflow.Settings.WindowScope = new()
        {
            Enabled = true,
            MatchPattern = "^原窗口$",
            ExcludePattern = "测试窗口$",
            ExecutionMode = WindowExecutionMode.Parallel
        };
        source.Workflow.Variables["保留"] = new()
        {
            Type = VariableType.Number,
            Value = ProjectJson.Element(7)
        };
        RecordedInputAction[] actions =
        [
            new()
            {
                Kind = RecordedInputActionKind.MouseClick,
                OffsetMilliseconds = 120,
                X = 320,
                Y = 240
            }
        ];

        var appended = RecordedScriptFactory.Append(
            source,
            actions,
            new()
            {
                TargetEndNodeId = "end",
                Scope = InputRecordingScope.Screen,
                SessionId = "screen-session"
            });

        Assert.Equal("script", appended.Identity.Id);
        Assert.Equal("当前脚本", appended.Identity.Name);
        Assert.Equal(1350, appended.Workflow.Settings.DefaultNodeDelayMs);
        Assert.Equal(ScriptInteractionMode.Background, appended.Workflow.Settings.InteractionMode);
        Assert.True(appended.Workflow.Settings.WindowScope.Enabled);
        Assert.Equal("^原窗口$", appended.Workflow.Settings.WindowScope.MatchPattern);
        Assert.Equal("测试窗口$", appended.Workflow.Settings.WindowScope.ExcludePattern);
        Assert.Equal(WindowExecutionMode.Parallel, appended.Workflow.Settings.WindowScope.ExecutionMode);
        Assert.Equal(7, appended.Workflow.Variables["保留"].Value.GetInt32());
        Assert.Equal([NodeTypes.Start, NodeTypes.End], source.Workflow.Nodes.Select(node => node.Type));
        Assert.Equal("end", source.Workflow.Edges.Single().Target);

        var ordered = FollowLinearPath(appended);
        Assert.Equal(
            [NodeTypes.Start, NodeTypes.Wait, NodeTypes.Wait, NodeTypes.MouseClick, NodeTypes.Wait, NodeTypes.End],
            ordered.Select(node => node.Type));
        Assert.Equal("录制开始 · 整个屏幕", ordered[1].Data.DisplayName);
        Assert.Equal(120, ordered[2].Data.Parameters["durationMs"].GetInt32());
        Assert.Equal("absolute", ordered[3].Data.Parameters["coordinateMode"].GetString());
        Assert.Equal("录制结束 · 整个屏幕", ordered[4].Data.DisplayName);
        Assert.All(
            ordered.Skip(1).Take(4),
            node => Assert.Equal(
                "screen-session",
                node.Data.Parameters[RecordedScriptFactory.RecordingSessionParameter].GetString()));
        Assert.True(Validate(appended).IsValid);
    }

    [Fact]
    public void WindowRecordingUsesScriptWindowScopeAndRelativeCoordinates()
    {
        var source = CreateBaseScript();
        var action = new RecordedInputAction
        {
            Kind = RecordedInputActionKind.MouseDrag,
            X = 15,
            Y = 25,
            EndX = 115,
            EndY = 125,
            DurationMilliseconds = 300
        };

        var appended = RecordedScriptFactory.Append(
            source,
            [action],
            new()
            {
                TargetEndNodeId = "end",
                Scope = InputRecordingScope.Window,
                WindowTitle = "Game [1].*",
                SessionId = "window-session"
            });

        var ordered = FollowLinearPath(appended);
        Assert.Equal(
            [NodeTypes.Start, NodeTypes.Wait, NodeTypes.MouseDrag, NodeTypes.Wait, NodeTypes.End],
            ordered.Select(node => node.Type));
        Assert.Equal("start", ordered[0].Id);
        Assert.Equal("end", ordered[^1].Id);
        Assert.Equal(ordered.Count, ordered.Select(node => node.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(ordered.Skip(1).Take(3), node => Assert.StartsWith("node-", node.Id));
        Assert.False(appended.Workflow.Settings.WindowScope.Enabled);
        Assert.Equal(".*", appended.Workflow.Settings.WindowScope.MatchPattern);
        Assert.Equal(string.Empty, appended.Workflow.Settings.WindowScope.ExcludePattern);
        Assert.Equal("录制开始 · 窗口：Game [1].*", ordered[1].Data.DisplayName);
        Assert.Equal("relative", ordered[2].Data.Parameters["coordinateMode"].GetString());
        Assert.Equal(15, ordered[2].Data.Parameters["startX"].GetInt32());
        Assert.Equal(125, ordered[2].Data.Parameters["endY"].GetInt32());
        Assert.Equal("录制结束 · 窗口：Game [1].*", ordered[3].Data.DisplayName);
        Assert.True(Validate(appended).IsValid);
    }

    [Fact]
    public void AppendingBeforeSharedEndPreservesConditionalSourceHandles()
    {
        var source = CreateBranchedScript();

        var appended = RecordedScriptFactory.Append(
            source,
            [
                new RecordedInputAction
                {
                    Kind = RecordedInputActionKind.KeyPress,
                    Key = "A"
                }
            ],
            new()
            {
                TargetEndNodeId = "end",
                Scope = InputRecordingScope.Screen,
                SessionId = "branch-session"
            });

        var boundary = appended.Workflow.Nodes.Single(node =>
            node.Data.Parameters.TryGetValue(
                RecordedScriptFactory.RecordingBoundaryParameter,
                out var value)
            && value.GetString() == "start");
        var redirected = appended.Workflow.Edges
            .Where(edge => edge.Source == "condition")
            .OrderBy(edge => edge.SourceHandle)
            .ToArray();
        Assert.Equal(2, redirected.Length);
        Assert.All(redirected, edge => Assert.Equal(boundary.Id, edge.Target));
        Assert.Equal(["false", "true"], redirected.Select(edge => edge.SourceHandle));
        Assert.True(Validate(appended).IsValid);
    }

    [Fact]
    public void AppendRejectsAnEndWithoutAnIncomingConnection()
    {
        var source = CreateBaseScript();
        source.Workflow.Edges.Clear();

        var error = Assert.Throws<InvalidOperationException>(() =>
            RecordedScriptFactory.Append(
                source,
                [new RecordedInputAction { Kind = RecordedInputActionKind.KeyPress, Key = "A" }],
                new()
                {
                    TargetEndNodeId = "end",
                    Scope = InputRecordingScope.Screen,
                    SessionId = "invalid-session"
                }));

        Assert.Contains("输入连接", error.Message);
    }

    private static Script CreateBaseScript()
    {
        var script = new Script
        {
            Identity = new ScriptIdentity { Id = "script", Name = "当前脚本" },
            Workflow = new WorkflowModel
            {
                Nodes =
                [
                    new()
                    {
                        Id = "start",
                        Type = NodeTypes.Start,
                        Data = new() { DisplayName = "开始", Enabled = true }
                    },
                    new()
                    {
                        Id = "end",
                        Type = NodeTypes.End,
                        Data = new() { DisplayName = "结束", Enabled = true }
                    }
                ],
                Edges =
                [
                    new() { Id = "start-end", Source = "start", Target = "end" }
                ]
            },
            Layout = new ScriptLayout
            {
                Nodes =
                {
                    ["start"] = new() { X = 48, Y = 48 },
                    ["end"] = new() { X = 238, Y = 48 }
                }
            }
        };
        return script;
    }

    private static Script CreateBranchedScript()
    {
        var script = CreateBaseScript();
        script.Workflow.Nodes.Insert(1, new WorkflowNode
        {
            Id = "condition",
            Type = NodeTypes.ColorCondition,
            Data = new()
            {
                DisplayName = "判断",
                Enabled = true,
                Parameters = new()
                {
                    ["coordinateMode"] = ProjectJson.Element("absolute")
                }
            }
        });
        script.Layout.Nodes["condition"] = new() { X = 238, Y = 48 };
        script.Workflow.Edges =
        [
            new() { Id = "start-condition", Source = "start", Target = "condition" },
            new() { Id = "condition-true", Source = "condition", SourceHandle = "true", Target = "end" },
            new() { Id = "condition-false", Source = "condition", SourceHandle = "false", Target = "end" }
        ];
        return script;
    }

    private static IReadOnlyList<WorkflowNode> FollowLinearPath(Script script)
    {
        var byId = script.Workflow.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var outgoing = script.Workflow.Edges
            .GroupBy(edge => edge.Source, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var result = new List<WorkflowNode>();
        var current = script.Workflow.Nodes.Single(node => node.Type == NodeTypes.Start);
        while (true)
        {
            result.Add(current);
            if (!outgoing.TryGetValue(current.Id, out var edges) || edges.Length == 0) break;
            Assert.Single(edges);
            current = byId[edges[0].Target];
        }
        return result;
    }

    private static Contracts.Results.WorkflowValidationResult Validate(Script script)
    {
        var project = new TestWorkflow();
        project.Scripts.Add(script);
        project.SelectScript(script);
        return new WorkflowValidator().Validate(project);
    }
}
