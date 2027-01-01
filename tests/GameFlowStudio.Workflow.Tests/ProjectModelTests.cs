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
}
