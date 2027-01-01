using GameFlowStudio.Contracts.Services;

namespace GameFlowStudio.Contracts.Projects;

public enum ProjectEditingState
{
    Open,
    Editing,
    Saving,
    Closed
}

/// <summary>桌面端唯一的项目编辑会话：项目、文件路径、活动脚本、修订版本和资源生命周期。</summary>
public sealed class ProjectSession : IDisposable
{
    private int _closed;

    public ProjectSession(Project project, IProjectAssetStore assets, string? filePath = null, string? sessionId = null, long revision = 1, long savedRevision = 0)
    {
        Project = project ?? throw new ArgumentNullException(nameof(project));
        Assets = assets ?? throw new ArgumentNullException(nameof(assets));
        FilePath = filePath;
        SessionId = string.IsNullOrWhiteSpace(sessionId) ? Guid.NewGuid().ToString("N") : sessionId;
        Revision = Math.Max(1, revision);
        SavedRevision = Math.Max(0, savedRevision);
        ActiveScriptId = project.Scripts.FirstOrDefault()?.Identity.Id;
        EditingState = filePath is not null && Revision == SavedRevision ? ProjectEditingState.Open : ProjectEditingState.Editing;
    }

    public string SessionId { get; }
    public Project Project { get; }
    public IProjectAssetStore Assets { get; }
    public string? FilePath { get; private set; }
    public string? ActiveScriptId { get; private set; }
    public long Revision { get; private set; }
    public long SavedRevision { get; private set; }
    public ProjectEditingState EditingState { get; private set; }
    public bool IsOpen => Volatile.Read(ref _closed) == 0;
    public bool HasUnsavedChanges => Revision != SavedRevision;
    public Script? ActiveScript => Project.FindScript(ActiveScriptId);

    public long Touch()
    {
        EnsureOpen();
        Revision++;
        Project.Metadata.UpdatedAt = DateTimeOffset.UtcNow;
        if (EditingState != ProjectEditingState.Saving) EditingState = ProjectEditingState.Editing;
        return Revision;
    }

    public void SelectScript(string scriptId)
    {
        EnsureOpen();
        if (Project.FindScript(scriptId) is null)
            throw new InvalidOperationException($"脚本 {scriptId} 不存在。");
        ActiveScriptId = scriptId;
    }

    public void BeginSave()
    {
        EnsureOpen();
        EditingState = ProjectEditingState.Saving;
    }

    public void CancelSave()
    {
        EnsureOpen();
        EditingState = HasUnsavedChanges ? ProjectEditingState.Editing : ProjectEditingState.Open;
    }

    public void MarkSaved(long revision, string filePath)
    {
        EnsureOpen();
        if (revision < SavedRevision || revision > Revision)
            throw new InvalidOperationException("已保存修订版本超出当前会话范围。");
        SavedRevision = revision;
        FilePath = filePath;
        EditingState = HasUnsavedChanges ? ProjectEditingState.Editing : ProjectEditingState.Open;
    }

    public void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        EditingState = ProjectEditingState.Closed;
        Assets.Dispose();
    }

    public void Dispose() => Close();

    private void EnsureOpen()
    {
        if (!IsOpen) throw new ObjectDisposedException(nameof(ProjectSession));
    }
}
