using System.Globalization;
using System.Text;
using System.Text.Json;
using GameFlowStudio.Contracts.Nodes;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Recording;

namespace GameFlowStudio.Contracts.Recording;

public sealed record RecordedScriptAppendOptions
{
    public required string TargetEndNodeId { get; init; }
    public InputRecordingScope Scope { get; init; } = InputRecordingScope.Screen;
    public string? WindowTitle { get; init; }
    public string? SessionId { get; init; }
    public bool RecordWaitTime { get; init; } = true;
    public bool MergeKeyboardInput { get; init; } = true;
}

/// <summary>将输入录制快照转换为现有工作流节点，或追加到当前脚本。</summary>
public static class RecordedScriptFactory
{
    public const int MinimumWaitMilliseconds = 80;
    public const string RecordingSessionParameter = "recordingSessionId";
    public const string RecordingBoundaryParameter = "recordingBoundary";
    private const int NodesPerRow = 6;
    private const int MaximumTextInputGapMilliseconds = 250;
    private const double HorizontalStep = 190;
    private const double VerticalStep = 120;

    public static Script Create(
        string name,
        string id,
        IReadOnlyList<RecordedInputAction> actions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(actions);
        if (actions.Count > InputRecordingLimits.MaxActions)
            throw new ArgumentOutOfRangeException(
                nameof(actions),
                $"单次录制最多支持 {InputRecordingLimits.MaxActions} 个操作。");

        var script = new Script
        {
            Identity = new ScriptIdentity { Id = id, Name = name.Trim() },
            Workflow = new Workflow { Settings = new WorkflowExecutionSettings { DefaultNodeDelayMs = 0 } }
        };
        AddNode(script, NodeTypes.Start, "开始", []);

        var ordered = OrderActions(actions, mergeKeyboardInput: true);
        RecordedInputAction? previous = null;
        foreach (var action in ordered)
        {
            if (previous is not null)
            {
                var gap = action.OffsetMilliseconds
                    - previous.OffsetMilliseconds
                    - PlaybackDuration(previous);
                if (gap >= MinimumWaitMilliseconds)
                {
                    var duration = (int)Math.Min(gap, int.MaxValue);
                    AddNode(
                        script,
                        NodeTypes.Wait,
                        $"等待 {duration} ms",
                        Parameters(("durationMs", duration)));
                }
            }

            AddActionNode(script, action);
            previous = action;
        }

        AddNode(script, NodeTypes.End, "结束", []);
        for (var index = 1; index < script.Workflow.Nodes.Count; index++)
        {
            var source = script.Workflow.Nodes[index - 1];
            var target = script.Workflow.Nodes[index];
            script.Workflow.Edges.Add(new WorkflowEdge
            {
                Id = $"{id}-edge-{source.Id}-{target.Id}",
                Source = source.Id,
                Target = target.Id
            });
        }
        return script;
    }

    /// <summary>
    /// 在指定结束节点前插入录制片段。返回脚本副本，不修改传入脚本。
    /// </summary>
    public static Script Append(
        Script source,
        IReadOnlyList<RecordedInputAction> actions,
        RecordedScriptAppendOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.TargetEndNodeId);
        ValidateActionCount(actions);

        if (options.Scope == InputRecordingScope.Window
            && string.IsNullOrWhiteSpace(options.WindowTitle))
            throw new ArgumentException("窗口录制必须提供目标窗口标题。", nameof(options));

        var script = CloneScript(source, options);
        var targetEnd = script.Workflow.Nodes.FirstOrDefault(node =>
            node.Id == options.TargetEndNodeId
            && node.Type == NodeTypes.End)
            ?? throw new InvalidOperationException("找不到用于追加录制步骤的结束节点。");
        var incoming = script.Workflow.Edges
            .Where(edge => edge.Target == targetEnd.Id)
            .ToArray();
        if (incoming.Length == 0)
            throw new InvalidOperationException("录制步骤只能追加到已有输入连接的结束节点前。");

        var sessionId = string.IsNullOrWhiteSpace(options.SessionId)
            ? Guid.NewGuid().ToString("N")
            : options.SessionId.Trim();
        var fragment = CreateFragment(actions, options, sessionId);
        var edgeIds = script.Workflow.Edges.Select(edge => edge.Id).ToHashSet(StringComparer.Ordinal);
        AssignFragmentIdsAndPositions(script, fragment, targetEnd);

        foreach (var edge in incoming)
            edge.Target = fragment[0].Id;

        for (var index = 1; index < fragment.Count; index++)
        {
            var sourceNode = fragment[index - 1];
            var targetNode = fragment[index];
            script.Workflow.Edges.Add(new WorkflowEdge
            {
                Id = NextUniqueId(edgeIds, $"recording-{sessionId}-edge-{index}"),
                Source = sourceNode.Id,
                Target = targetNode.Id
            });
        }
        script.Workflow.Edges.Add(new WorkflowEdge
        {
            Id = NextUniqueId(edgeIds, $"recording-{sessionId}-edge-end"),
            Source = fragment[^1].Id,
            Target = targetEnd.Id
        });

        script.Workflow.Nodes.Remove(targetEnd);
        script.Workflow.Nodes.AddRange(fragment);
        script.Workflow.Nodes.Add(targetEnd);
        return script;
    }

    private static List<WorkflowNode> CreateFragment(
        IReadOnlyList<RecordedInputAction> actions,
        RecordedScriptAppendOptions options,
        string sessionId)
    {
        var fragmentScript = new Script();
        var scopeLabel = options.Scope == InputRecordingScope.Window
            ? $"窗口：{options.WindowTitle!.Trim()}"
            : "整个屏幕";
        AddNode(
            fragmentScript,
            NodeTypes.Wait,
            $"录制开始 · {scopeLabel}",
            Parameters(
                ("durationMs", 0),
                (RecordingSessionParameter, sessionId),
                (RecordingBoundaryParameter, "start")));

        var ordered = OrderActions(actions, options.MergeKeyboardInput);
        RecordedInputAction? previous = null;
        foreach (var action in ordered)
        {
            var gap = previous is null
                ? action.OffsetMilliseconds
                : action.OffsetMilliseconds
                    - previous.OffsetMilliseconds
                    - PlaybackDuration(previous);
            if (options.RecordWaitTime && gap >= MinimumWaitMilliseconds)
            {
                var duration = (int)Math.Min(gap, int.MaxValue);
                AddNode(
                    fragmentScript,
                    NodeTypes.Wait,
                    $"等待 {duration} ms",
                    Parameters(
                        ("durationMs", duration),
                        (RecordingSessionParameter, sessionId)));
            }

            AddActionNode(
                fragmentScript,
                action,
                options.Scope == InputRecordingScope.Window ? "relative" : "absolute",
                sessionId);
            previous = action;
        }

        AddNode(
            fragmentScript,
            NodeTypes.Wait,
            $"录制结束 · {scopeLabel}",
            Parameters(
                ("durationMs", 0),
                (RecordingSessionParameter, sessionId),
                (RecordingBoundaryParameter, "end")));
        return fragmentScript.Workflow.Nodes;
    }

    private static void AddActionNode(
        Script script,
        RecordedInputAction action,
        string coordinateMode = "absolute",
        string? recordingSessionId = null)
    {
        switch (action.Kind)
        {
            case RecordedInputActionKind.MouseClick:
                AddNode(
                    script,
                    NodeTypes.MouseClick,
                    $"{ButtonLabel(action)}点击 ({action.X}, {action.Y})",
                    RecordedParameters(
                        recordingSessionId,
                        ("coordinateMode", coordinateMode),
                        ("x", action.X),
                        ("y", action.Y),
                        ("button", action.Button.ToString().ToLowerInvariant()),
                        ("clickCount", Math.Max(1, action.ClickCount)),
                        ("intervalMs", Math.Max(0, action.IntervalMilliseconds))));
                break;
            case RecordedInputActionKind.MouseDrag:
                AddNode(
                    script,
                    NodeTypes.MouseDrag,
                    $"拖动 ({action.X}, {action.Y}) → ({action.EndX}, {action.EndY})",
                    RecordedParameters(
                        recordingSessionId,
                        ("coordinateMode", coordinateMode),
                        ("startX", action.X),
                        ("startY", action.Y),
                        ("endX", action.EndX),
                        ("endY", action.EndY),
                        ("button", action.Button.ToString().ToLowerInvariant()),
                        ("durationMs", Math.Max(0, action.DurationMilliseconds))));
                break;
            case RecordedInputActionKind.MouseScroll:
                if (action.Delta == 0) return;
                AddNode(
                    script,
                    NodeTypes.MouseScroll,
                    $"滚轮 {(action.Delta > 0 ? "+" : string.Empty)}{action.Delta} ({action.X}, {action.Y})",
                    RecordedParameters(
                        recordingSessionId,
                        ("coordinateMode", coordinateMode),
                        ("x", action.X),
                        ("y", action.Y),
                        ("delta", action.Delta)));
                break;
            case RecordedInputActionKind.KeyPress:
                if (string.IsNullOrWhiteSpace(action.Key)) return;
                AddNode(
                    script,
                    NodeTypes.KeyPress,
                    $"按键 {action.Key}",
                    RecordedParameters(
                        recordingSessionId,
                        ("key", action.Key),
                        ("durationMs", Math.Max(0, action.DurationMilliseconds)),
                        ("repeatCount", 1),
                        ("intervalMs", 0)));
                break;
            case RecordedInputActionKind.TextInput:
                if (string.IsNullOrEmpty(action.Text)) return;
                AddNode(
                    script,
                    NodeTypes.TextInput,
                    $"输入文本 {action.Text}",
                    RecordedParameters(
                        recordingSessionId,
                        ("text", action.Text),
                        ("intervalMs", 0)));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action.Kind, "不支持的录制操作类型。");
        }
    }

    private static void AddNode(
        Script script,
        string type,
        string displayName,
        Dictionary<string, JsonElement> parameters)
    {
        var index = script.Workflow.Nodes.Count;
        var row = index / NodesPerRow;
        var column = index % NodesPerRow;
        var node = new WorkflowNode
        {
            Id = PersistentIds.NewNodeId(),
            Type = type,
            Data = new WorkflowNodeData
            {
                DisplayName = displayName,
                Enabled = true,
                Parameters = parameters
            }
        };
        script.Workflow.Nodes.Add(node);
        script.Layout.Nodes[node.Id] = new NodeLayout
        {
            X = 48 + column * HorizontalStep,
            Y = 48 + row * VerticalStep
        };
    }

    private static Dictionary<string, JsonElement> RecordedParameters(
        string? recordingSessionId,
        params (string Name, object Value)[] values)
    {
        if (string.IsNullOrWhiteSpace(recordingSessionId))
            return Parameters(values);
        return Parameters(
            [.. values, (RecordingSessionParameter, recordingSessionId)]);
    }

    private static Dictionary<string, JsonElement> Parameters(
        params (string Name, object Value)[] values) =>
        values.ToDictionary(
            value => value.Name,
            value => JsonSerializer.SerializeToElement(value.Value, value.Value.GetType(), ProjectJson.Options),
            StringComparer.Ordinal);

    private static void ValidateActionCount(IReadOnlyList<RecordedInputAction> actions)
    {
        if (actions.Count > InputRecordingLimits.MaxActions)
            throw new ArgumentOutOfRangeException(
                nameof(actions),
                $"单次录制最多支持 {InputRecordingLimits.MaxActions} 个操作。");
    }

    private static Script CloneScript(Script source, RecordedScriptAppendOptions options) => new()
    {
        Identity = new ScriptIdentity { Id = source.Identity.Id, Name = source.Identity.Name },
        Workflow = new Workflow
        {
            Settings = new WorkflowExecutionSettings
            {
                InteractionMode = source.Workflow.Settings.InteractionMode,
                WindowScope = CreateScriptWindowScope(source, options),
                DefaultNodeDelayMs = source.Workflow.Settings.DefaultNodeDelayMs
            },
            Variables = source.Workflow.Variables.ToDictionary(
                pair => pair.Key,
                pair => new ProjectVariable
                {
                    Type = pair.Value.Type,
                    Value = pair.Value.Value.Clone()
                },
                StringComparer.Ordinal),
            Nodes = source.Workflow.Nodes.Select(node => new WorkflowNode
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
            }).ToList(),
            Edges = source.Workflow.Edges.Select(edge => new WorkflowEdge
            {
                Id = edge.Id,
                Source = edge.Source,
                SourceHandle = edge.SourceHandle,
                Target = edge.Target,
                TargetHandle = edge.TargetHandle
            }).ToList()
        },
        Layout = new ScriptLayout
        {
            Nodes = source.Layout.Nodes.ToDictionary(
                pair => pair.Key,
                pair => new NodeLayout
                {
                    X = pair.Value.X,
                    Y = pair.Value.Y,
                    Width = pair.Value.Width,
                    Height = pair.Value.Height
                },
                StringComparer.Ordinal),
            Groups = source.Layout.Groups.Select(group => new CanvasGroup
            {
                Id = group.Id,
                Name = group.Name,
                NodeIds = [.. group.NodeIds],
                Position = new CanvasPoint { X = group.Position.X, Y = group.Position.Y },
                Size = new CanvasSize { Width = group.Size.Width, Height = group.Size.Height },
                Collapsed = group.Collapsed
            }).ToList(),
            Viewport = source.Layout.Viewport is null ? null : new CanvasViewport
            {
                X = source.Layout.Viewport.X,
                Y = source.Layout.Viewport.Y,
                Zoom = source.Layout.Viewport.Zoom
            }
        }
    };

    private static ScriptWindowScope CreateScriptWindowScope(
        Script source,
        RecordedScriptAppendOptions options)
    {
        var current = source.Workflow.Settings.WindowScope;
        var scope = new ScriptWindowScope
        {
            Enabled = current.Enabled,
            MatchPattern = current.MatchPattern,
            ExcludePattern = current.ExcludePattern,
            ExecutionMode = current.ExecutionMode
        };

        return scope;
    }

    private static IReadOnlyList<RecordedInputAction> MergeTextInputActions(
        IReadOnlyList<RecordedInputAction> ordered)
    {
        var result = new List<RecordedInputAction>(ordered.Count);
        for (var index = 0; index < ordered.Count; index++)
        {
            var action = ordered[index];
            if (!TryGetInputCharacter(action, out var character))
            {
                result.Add(action);
                continue;
            }

            var text = new StringBuilder();
            text.Append(character);
            var firstOffset = action.OffsetMilliseconds;
            var lastEnd = action.OffsetMilliseconds + Math.Max(0, action.DurationMilliseconds);
            while (index + 1 < ordered.Count
                && TryGetInputCharacter(ordered[index + 1], out var nextCharacter)
                && ordered[index + 1].OffsetMilliseconds - lastEnd <= MaximumTextInputGapMilliseconds)
            {
                index++;
                var next = ordered[index];
                text.Append(nextCharacter);
                lastEnd = Math.Max(lastEnd, next.OffsetMilliseconds + Math.Max(0, next.DurationMilliseconds));
            }

            result.Add(new RecordedInputAction
            {
                Kind = RecordedInputActionKind.TextInput,
                OffsetMilliseconds = firstOffset,
                DurationMilliseconds = (int)Math.Clamp(lastEnd - firstOffset, 0, int.MaxValue),
                Text = text.ToString()
            });
        }

        return result;
    }

    private static IReadOnlyList<RecordedInputAction> OrderActions(
        IReadOnlyList<RecordedInputAction> actions,
        bool mergeKeyboardInput)
    {
        var ordered = actions.OrderBy(action => action.OffsetMilliseconds).ToArray();
        return mergeKeyboardInput ? MergeTextInputActions(ordered) : ordered;
    }

    private static bool TryGetInputCharacter(RecordedInputAction action, out char character)
    {
        character = default;
        if (action.Kind != RecordedInputActionKind.KeyPress) return false;
        var key = action.Key.Trim();
        if (key.Equals("Space", StringComparison.OrdinalIgnoreCase))
        {
            character = ' ';
            return true;
        }

        var parts = key.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 1 && parts[0].Length == 1 && char.IsLetterOrDigit(parts[0][0]))
        {
            character = parts[0][0];
            return true;
        }

        if (parts.Length == 2 && parts[0].Equals("Shift", StringComparison.OrdinalIgnoreCase)
            && parts[1].Length == 1 && char.IsLetterOrDigit(parts[1][0]))
        {
            character = char.ToUpperInvariant(parts[1][0]);
            return true;
        }

        return false;
    }

    private static void AssignFragmentIdsAndPositions(
        Script script,
        IReadOnlyList<WorkflowNode> fragment,
        WorkflowNode targetEnd)
    {
        var top = script.Workflow.Nodes
            .Where(node => node.Id != targetEnd.Id)
            .Select(node => script.Layout.Nodes.GetValueOrDefault(node.Id)?.Y ?? 48)
            .DefaultIfEmpty((script.Layout.Nodes.GetValueOrDefault(targetEnd.Id)?.Y ?? 48) - VerticalStep)
            .Max() + VerticalStep;

        for (var index = 0; index < fragment.Count; index++)
        {
            var node = fragment[index];
            node.Id = PersistentIds.NewNodeId();
            script.Layout.Nodes[node.Id] = Position(index, top);
        }
        script.Layout.Nodes[targetEnd.Id] = Position(fragment.Count, top);
    }

    private static NodeLayout Position(int index, double top) => new()
    {
        X = 48 + index % NodesPerRow * HorizontalStep,
        Y = top + index / NodesPerRow * VerticalStep
    };

    private static string NextUniqueId(HashSet<string> used, string preferred)
    {
        var candidate = preferred;
        var suffix = 2;
        while (!used.Add(candidate))
            candidate = $"{preferred}-{suffix++}";
        return candidate;
    }

    private static long PlaybackDuration(RecordedInputAction action) =>
        action.Kind switch
        {
            RecordedInputActionKind.MouseDrag or RecordedInputActionKind.KeyPress =>
                Math.Max(0, action.DurationMilliseconds),
            RecordedInputActionKind.TextInput => Math.Max(0, action.DurationMilliseconds),
            RecordedInputActionKind.MouseClick when action.ClickCount > 1 =>
                (long)(action.ClickCount - 1) * Math.Max(0, action.IntervalMilliseconds),
            _ => 0
        };

    private static string ButtonLabel(RecordedInputAction action) =>
        action.Button switch
        {
            Contracts.Enums.MouseButtonType.Right => "右键",
            Contracts.Enums.MouseButtonType.Middle => "中键",
            _ => "左键"
        };
}
