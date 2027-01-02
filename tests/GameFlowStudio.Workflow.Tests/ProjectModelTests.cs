using GameFlowStudio.Contracts.Editor;
using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Storage.Projects;

namespace GameFlowStudio.Workflow.Tests;

public sealed class ProjectModelTests
{
    [Fact]
    public void NewScriptUsesTwoSecondDefaultDelay()
    {
        Assert.Equal(2000, new Script().Workflow.Settings.DefaultNodeDelayMs);
    }

    [Fact]
    public void NewScriptUsesForegroundInteractionMode()
    {
        Assert.Equal(ScriptInteractionMode.Foreground, new Script().Workflow.Settings.InteractionMode);
    }

    [Fact]
    public void NewScriptUsesSerialExecutionMode()
    {
        Assert.Equal(WindowExecutionMode.Serial, new Script().Workflow.Settings.WindowScope.ExecutionMode);
    }

    [Fact]
    public void ProjectFormatStartsAtVersionOne()
    {
        var project = new Project();
        Assert.Equal(ProjectFormat.Identifier, project.Format);
        Assert.Equal(1, project.FormatVersion);
        Assert.Equal(".oss", ProjectFormat.Extension);
    }

    [Fact]
    public void PristineProjectSessionIsNotMarkedAsUnsaved()
    {
        using var store = new ProjectAssetStore();
        var session = new ProjectSession(
            new Project { Scripts = [new Script()] },
            store,
            filePath: null,
            revision: 1,
            savedRevision: 1);

        Assert.False(session.HasUnsavedChanges);
        Assert.Equal(ProjectEditingState.Open, session.EditingState);
        session.Close();
    }

    [Fact]
    public void SessionOwnsSelectionAndRevisionState()
    {
        var first = new Script();
        var second = new Script();
        var store = new ProjectAssetStore();
        var session = new ProjectSession(new Project { Scripts = [first, second] }, store);

        Assert.Equal(first.Identity.Id, session.ActiveScriptId);
        session.SelectScript(second.Identity.Id);
        Assert.Same(second, session.ActiveScript);
        Assert.True(session.HasUnsavedChanges);
        session.Touch();
        Assert.Equal(2, session.Revision);
        session.MarkSaved(session.Revision, "project.oss");
        Assert.False(session.HasUnsavedChanges);
        session.Close();
    }

    [Fact]
    public void ExportCannotRevertHostSettingsOrVariables()
    {
        var script = new Script();
        var project = new Project { Scripts = [script] };
        var document = EditorDocumentMapper.Create(project, script, 1);
        script.Workflow.Settings.DefaultNodeDelayMs = 17;
        script.Workflow.Settings.WindowScope.MatchPattern = "updated";
        script.Workflow.Variables["x"] = new() { Value = ProjectJson.Element(43) };
        Assert.False(EditorDocumentMapper.Apply(document, script, project.Metadata.Id, script.Identity.Id));
        document.Workflow.Nodes.Add(new() { Id = "new-node", Type = "wait" });
        Assert.True(EditorDocumentMapper.Apply(document, script, project.Metadata.Id, script.Identity.Id));
        Assert.Equal(17, script.Workflow.Settings.DefaultNodeDelayMs);
        Assert.Equal("updated", script.Workflow.Settings.WindowScope.MatchPattern);
        Assert.Equal(43, script.Workflow.Variables["x"].Value.GetInt32());
        Assert.Single(script.Workflow.Nodes);
    }
}
