using System.Text.Json;
using GameFlowStudio.Contracts.Projects;

namespace GameFlowStudio.Contracts.Editor;

public static class EditorProtocol
{
    public const int Version = 1;
    public const string LoadScriptDocument = "load_script_document";
    public const string RequestLoadScriptDocument = "request_load_script_document";
    public const string RequestExportScriptDocument = "request_export_script_document";
    public const string ExportScriptDocument = "export_script_document";
    public const string DocumentChanged = "document_changed";
    public const string ScriptDocumentLoaded = "script_document_loaded";
}

/// <summary>当前脚本文档在 WPF 与 React Flow 之间的通信边界。</summary>
public sealed class EditorScriptDocument
{
    public int ProtocolVersion { get; set; } = EditorProtocol.Version;
    public string ProjectId { get; set; } = string.Empty;
    public long Revision { get; set; }
    public string ScriptId { get; set; } = string.Empty;
    public string ScriptName { get; set; } = string.Empty;
    public Workflow Workflow { get; set; } = new();
    public ScriptLayout Layout { get; set; } = new();
}

public static class EditorDocumentMapper
{
    public static EditorScriptDocument Create(Project project, Script script, long revision) => new()
    {
        ProjectId = project.Metadata.Id,
        Revision = revision,
        ScriptId = script.Identity.Id,
        ScriptName = script.Identity.Name,
        Workflow = ProjectJson.Clone(script.Workflow),
        Layout = ProjectJson.Clone(script.Layout)
    };

    public static bool Apply(EditorScriptDocument document, Script target, string expectedProjectId, string expectedScriptId)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(target);
        if (document.ProtocolVersion != EditorProtocol.Version)
            throw new InvalidDataException($"不支持的编辑器协议版本：{document.ProtocolVersion}。");
        if (!string.Equals(document.ProjectId, expectedProjectId, StringComparison.Ordinal)
            || !string.Equals(document.ScriptId, expectedScriptId, StringComparison.Ordinal))
            throw new InvalidOperationException("编辑器返回了其他项目或脚本的数据。");

        // The host owns settings and variables, even while an editor export is pending.
        var workflow = document.Workflow ?? throw new InvalidDataException("Missing editor workflow.");
        var layout = document.Layout ?? throw new InvalidDataException("Missing editor layout.");
        var before = JsonSerializer.SerializeToUtf8Bytes(new { target.Workflow.Nodes, target.Workflow.Edges, target.Layout }, ProjectJson.Options);
        var after = JsonSerializer.SerializeToUtf8Bytes(new { workflow.Nodes, workflow.Edges, Layout = layout }, ProjectJson.Options);
        if (before.AsSpan().SequenceEqual(after)) return false;

        target.Workflow.Nodes = ProjectJson.Clone(workflow.Nodes);
        target.Workflow.Edges = ProjectJson.Clone(workflow.Edges);
        target.Layout = ProjectJson.Clone(layout);
        return true;
    }
}
