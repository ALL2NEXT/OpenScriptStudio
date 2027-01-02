using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Storage.Serialization;
using Microsoft.Extensions.Logging;

namespace GameFlowStudio.Storage.Projects;

/// <summary>独立的自动恢复快照存储；不覆盖用户正式保存的 .oss 文件。</summary>
public sealed class ProjectRecoveryService : IProjectRecoveryService
{
    private readonly IProjectStorageService storage;
    private readonly ILogger<ProjectRecoveryService> logger;

    public ProjectRecoveryService(IProjectStorageService storage, ILogger<ProjectRecoveryService> logger)
        : this(storage, logger, Path.Combine(StoragePaths.ApplicationDataDirectory, "recovery"))
    {
    }

    public ProjectRecoveryService(IProjectStorageService storage, ILogger<ProjectRecoveryService> logger, string recoveryDirectory)
    {
        this.storage = storage;
        this.logger = logger;
        RecoveryDirectory = recoveryDirectory;
    }

    public string RecoveryDirectory { get; }

    public async Task<RecoveryCandidate> SaveRecoveryAsync(ProjectSaveRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var originalPath = Path.GetFullPath(request.FilePath);
        var key = Key(originalPath);
        var recoveryPath = Path.Combine(RecoveryDirectory, $"{key}.oss");
        var recoverySession = $"recovery:{key}";
        Directory.CreateDirectory(RecoveryDirectory);
        ProjectSaveReceipt receipt;
        try
        {
            receipt = await storage.SaveProjectAsync(
                request with { SessionId = recoverySession, FilePath = recoveryPath },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await storage.ReleaseProjectAsync(recoveryPath, recoverySession).ConfigureAwait(false);
        }
        var metadata = new RecoveryMetadata(originalPath, request.Revision, receipt.UpdatedAt);
        await WriteMetadataAsync(recoveryPath + ".json", metadata, cancellationToken).ConfigureAwait(false);
        return new RecoveryCandidate(originalPath, recoveryPath, request.Revision, receipt.UpdatedAt);
    }

    public async Task<RecoveryCandidate?> FindRecoveryAsync(string originalPath, CancellationToken cancellationToken)
    {
        var canonical = Path.GetFullPath(originalPath);
        var recoveryPath = Path.Combine(RecoveryDirectory, $"{Key(canonical)}.oss");
        if (!File.Exists(recoveryPath)) return null;
        var metadata = await ReadMetadataAsync(recoveryPath + ".json", cancellationToken).ConfigureAwait(false);
        if (metadata is null || string.IsNullOrWhiteSpace(metadata.OriginalPath) || metadata.Revision < 1) return null;
        if (!string.Equals(metadata.OriginalPath, canonical, PathComparison))
            return null;
        if (File.Exists(canonical) && metadata.SavedAt.UtcDateTime <= File.GetLastWriteTimeUtc(canonical))
            return null;
        return new RecoveryCandidate(canonical, recoveryPath, metadata.Revision, metadata.SavedAt);
    }

    public Task DeleteRecoveryAsync(string originalPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var recoveryPath = Path.Combine(RecoveryDirectory, $"{Key(Path.GetFullPath(originalPath))}.oss");
        foreach (var path in new[] { recoveryPath, recoveryPath + ".bak", recoveryPath + ".json" })
        {
            try { File.Delete(path); }
            catch (IOException exception) { logger.LogDebug(exception, "删除恢复快照 {Path} 失败", path); }
            catch (UnauthorizedAccessException exception) { logger.LogDebug(exception, "删除恢复快照 {Path} 失败", path); }
        }
        return Task.CompletedTask;
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static string Key(string fullPath) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? fullPath.ToUpperInvariant() : fullPath))).ToLowerInvariant();

    private static async Task WriteMetadataAsync(string path, RecoveryMetadata metadata, CancellationToken cancellationToken)
    {
        var temp = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, JsonSerializer.SerializeToUtf8Bytes(metadata, ProjectJson.Options), cancellationToken).ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (IOException) { }
        }
    }

    private static async Task<RecoveryMetadata?> ReadMetadataAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return null;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            return await JsonSerializer.DeserializeAsync<RecoveryMetadata>(stream, ProjectJson.Options, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
    }

    private sealed record RecoveryMetadata(string OriginalPath, long Revision, DateTimeOffset SavedAt);
}
