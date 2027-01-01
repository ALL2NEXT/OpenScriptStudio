using System.IO;

namespace GameFlowStudio.Desktop.Services;

/// <summary>运行器进程的命令行参数。</summary>
public sealed record RuntimeLaunchOptions(string ProjectPath, string? ScriptId, string? EditorProjectPath)
{
    public const string RuntimeSwitch = "--pure-run";
    public const string ScriptSwitch = "--script";
    public const string EditorProjectSwitch = "--editor-project";

    public static bool TryParse(IReadOnlyList<string> arguments, out RuntimeLaunchOptions? options)
    {
        options = null;
        var runtimeIndex = IndexOf(arguments, RuntimeSwitch);
        if (runtimeIndex < 0 || runtimeIndex + 1 >= arguments.Count || string.IsNullOrWhiteSpace(arguments[runtimeIndex + 1]))
            return false;

        var projectPath = Path.GetFullPath(arguments[runtimeIndex + 1]);
        string? scriptId = null;
        var scriptIndex = IndexOf(arguments, ScriptSwitch);
        if (scriptIndex >= 0 && scriptIndex + 1 < arguments.Count && !string.IsNullOrWhiteSpace(arguments[scriptIndex + 1]))
            scriptId = arguments[scriptIndex + 1];

        string? editorProjectPath = null;
        var editorIndex = IndexOf(arguments, EditorProjectSwitch);
        if (editorIndex >= 0 && editorIndex + 1 < arguments.Count && !string.IsNullOrWhiteSpace(arguments[editorIndex + 1]))
            editorProjectPath = Path.GetFullPath(arguments[editorIndex + 1]);

        options = new(projectPath, scriptId, editorProjectPath);
        return true;
    }

    private static int IndexOf(IReadOnlyList<string> arguments, string value)
    {
        for (var index = 0; index < arguments.Count; index++)
            if (string.Equals(arguments[index], value, StringComparison.OrdinalIgnoreCase))
                return index;
        return -1;
    }
}

/// <summary>从运行器切回编辑器时使用的命令行参数。</summary>
public sealed record EditorLaunchOptions(string ProjectPath, bool DeleteOnExit = false)
{
    public const string EditorSwitch = "--editor";
    public const string DeleteOnExitSwitch = "--delete-on-exit";

    public static bool TryParse(IReadOnlyList<string> arguments, out EditorLaunchOptions? options)
    {
        options = null;
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (!string.Equals(arguments[index], EditorSwitch, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrWhiteSpace(arguments[index + 1])) return false;
            var deleteOnExit = arguments.Any(argument => string.Equals(argument, DeleteOnExitSwitch, StringComparison.OrdinalIgnoreCase));
            options = new(Path.GetFullPath(arguments[index + 1]), deleteOnExit);
            return true;
        }

        if (arguments.Count == 1 && Path.GetExtension(arguments[0]).Equals(".oss", StringComparison.OrdinalIgnoreCase)
            && File.Exists(arguments[0]))
        {
            options = new(Path.GetFullPath(arguments[0]));
            return true;
        }

        return false;
    }
}

public interface IPureRunWindowLauncher
{
    Task LaunchAsync(string projectPath, string? editorProjectPath, string? startScriptId, CancellationToken cancellationToken);
}

/// <summary>把最新编辑内容交给独立运行器进程。</summary>
public sealed class PureRunWindowLauncher : IPureRunWindowLauncher
{
    public Task LaunchAsync(string projectPath, string? editorProjectPath, string? startScriptId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable))
            throw new InvalidOperationException("无法确定当前程序路径，不能启动运行器。");
        var startInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        startInfo.ArgumentList.Add(RuntimeLaunchOptions.RuntimeSwitch);
        startInfo.ArgumentList.Add(Path.GetFullPath(projectPath));
        if (!string.IsNullOrWhiteSpace(startScriptId))
        {
            startInfo.ArgumentList.Add(RuntimeLaunchOptions.ScriptSwitch);
            startInfo.ArgumentList.Add(startScriptId);
        }
        if (!string.IsNullOrWhiteSpace(editorProjectPath))
        {
            startInfo.ArgumentList.Add(RuntimeLaunchOptions.EditorProjectSwitch);
            startInfo.ArgumentList.Add(editorProjectPath);
        }
        if (System.Diagnostics.Process.Start(startInfo) is null)
            throw new InvalidOperationException("运行器启动失败。");
        return Task.CompletedTask;
    }
}
