using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Contracts.Projects;

namespace GameFlowStudio.Workflow.Engine;

/// <summary>集中定义脚本调度与跨脚本跳转的兼容规则。</summary>
internal static class ScriptExecutionCompatibility
{
    public static bool IsOperationFlowValid(
        ScriptInteractionMode interactionMode,
        WindowExecutionMode operationFlow) => interactionMode switch
        {
            ScriptInteractionMode.Foreground => operationFlow is
                WindowExecutionMode.Serial or WindowExecutionMode.PseudoParallel,
            ScriptInteractionMode.Background => operationFlow == WindowExecutionMode.Parallel,
            _ => false
        };

    public static bool TryValidateJump(
        ExecutionScript source,
        ExecutionScript target,
        out string error)
    {
        var sourceSettings = source.Settings;
        var targetSettings = target.Settings;
        if (sourceSettings.WindowScope is null || targetSettings.WindowScope is null)
        {
            error = "来源脚本或目标脚本的窗口作用域为空。";
            return false;
        }

        if (sourceSettings.InteractionMode != targetSettings.InteractionMode)
        {
            error = "来源脚本与目标脚本的前台/后台模式不同。";
            return false;
        }

        if (sourceSettings.WindowScope.ExecutionMode != targetSettings.WindowScope.ExecutionMode)
        {
            error = "来源脚本与目标脚本的操作流程不同。";
            return false;
        }

        if (sourceSettings.WindowScope.Enabled != targetSettings.WindowScope.Enabled)
        {
            error = "来源脚本与目标脚本的窗口作用域启用状态不同。";
            return false;
        }

        if (!sourceSettings.WindowScope.Enabled)
        {
            error = string.Empty;
            return true;
        }

        if (!string.Equals(
                NormalizeMatchPattern(sourceSettings.WindowScope.MatchPattern),
                NormalizeMatchPattern(targetSettings.WindowScope.MatchPattern),
                StringComparison.Ordinal))
        {
            error = "来源脚本与目标脚本的窗口匹配正则不同。";
            return false;
        }

        if (!string.Equals(
                NormalizeExcludePattern(sourceSettings.WindowScope.ExcludePattern),
                NormalizeExcludePattern(targetSettings.WindowScope.ExcludePattern),
                StringComparison.Ordinal))
        {
            error = "来源脚本与目标脚本的窗口排除正则不同。";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static string NormalizeMatchPattern(string? matchPattern) =>
        string.IsNullOrWhiteSpace(matchPattern) ? ".*" : matchPattern;

    public static string NormalizeExcludePattern(string? excludePattern) =>
        string.IsNullOrWhiteSpace(excludePattern) ? string.Empty : excludePattern;
}
