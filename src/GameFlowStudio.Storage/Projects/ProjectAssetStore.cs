using System.Security.Cryptography;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Storage.Assets;

namespace GameFlowStudio.Storage.Projects;

/// <summary>项目会话内存中的逻辑资源池；二进制按内容哈希共享且只有一个副本。</summary>
public sealed class ProjectAssetStore : IProjectAssetStore
{
    private readonly object _sync = new();
    private readonly List<ProjectAsset> _assets = [];
    private readonly Dictionary<string, AssetBlob> _blobs = new(StringComparer.Ordinal);
    private bool _disposed;

    public IReadOnlyList<ProjectAsset> Assets
    {
        get
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                return _assets.Select(Clone).ToArray();
            }
        }
    }

    public async Task<ProjectAsset> ImportAsync(string filePath, string? name, string type, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var fullPath = Path.GetFullPath(filePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists) throw new FileNotFoundException("找不到要导入的资源文件。", fullPath);
        if (info.Length <= 0 || info.Length > AssetContentInspector.MaximumAssetBytes)
            throw new InvalidDataException("资源文件大小超出允许范围。");
        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var buffer = new MemoryStream(checked((int)info.Length));
        var chunk = new byte[81920];
        var total = 0;
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            total = checked(total + read);
            if (total > AssetContentInspector.MaximumAssetBytes)
                throw new InvalidDataException("资源文件大小超出允许范围。");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        return await CreateAsync(
            string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(fullPath) : name,
            type,
            buffer.ToArray(),
            cancellationToken).ConfigureAwait(false);
    }

    public Task<ProjectAsset> CreateAsync(string name, string type, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalizedName = NormalizeName(name);
        var normalizedType = NormalizeType(type);
        var info = AssetContentInspector.Inspect(content);
        lock (_sync)
        {
            ThrowIfDisposed();
            var asset = new ProjectAsset
            {
                Id = PersistentIds.NewAssetId(),
                Name = normalizedName,
                Type = normalizedType,
                ContentHash = info.ContentHash,
                Format = info.Format,
                SizeBytes = info.SizeBytes,
                Width = info.Width,
                Height = info.Height
            };
            _assets.Add(asset);
            if (!_blobs.ContainsKey(info.ContentHash))
                _blobs.Add(info.ContentHash, new AssetBlob(info.ContentHash, info.Format, content.ToArray()));
            return Task.FromResult(Clone(asset));
        }
    }

    public ProjectAsset Rename(string assetId, string name)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            var asset = FindLocked(assetId);
            asset.Name = NormalizeName(name);
            return Clone(asset);
        }
    }

    public Task<ProjectAsset> ReplaceAsync(string assetId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = AssetContentInspector.Inspect(content);
        lock (_sync)
        {
            ThrowIfDisposed();
            var asset = FindLocked(assetId);
            var previousHash = asset.ContentHash;
            asset.ContentHash = info.ContentHash;
            asset.Format = info.Format;
            asset.SizeBytes = info.SizeBytes;
            asset.Width = info.Width;
            asset.Height = info.Height;
            if (!_blobs.ContainsKey(info.ContentHash))
                _blobs.Add(info.ContentHash, new AssetBlob(info.ContentHash, info.Format, content.ToArray()));
            RemoveBlobIfUnusedLocked(previousHash);
            return Task.FromResult(Clone(asset));
        }
    }

    public ProjectAsset CopyAsset(ProjectAsset source, ReadOnlyMemory<byte> content)
    {
        ArgumentNullException.ThrowIfNull(source);
        var info = AssetContentInspector.Inspect(content);
        lock (_sync)
        {
            ThrowIfDisposed();
            var copy = new ProjectAsset
            {
                Id = PersistentIds.NewAssetId(),
                Name = NormalizeName(source.Name),
                Type = NormalizeType(source.Type),
                ContentHash = info.ContentHash,
                Format = info.Format,
                SizeBytes = info.SizeBytes,
                Width = info.Width,
                Height = info.Height
            };
            _assets.Add(copy);
            if (!_blobs.ContainsKey(info.ContentHash))
                _blobs.Add(info.ContentHash, new AssetBlob(info.ContentHash, info.Format, content.ToArray()));
            return Clone(copy);
        }
    }

    public IReadOnlyList<string> FindReferences(Project project, string assetId)
    {
        ArgumentNullException.ThrowIfNull(project);
        var references = new List<string>();
        foreach (var script in project.Scripts)
        {
            foreach (var node in script.Workflow.Nodes)
            {
                if (ProjectAssetReferences.Find(new Workflow { Nodes = [node] }).Contains(assetId))
                    references.Add($"{script.Identity.Id}/{node.Id}");
            }
        }
        return references;
    }

    public bool Delete(Project project, string assetId)
    {
        ArgumentNullException.ThrowIfNull(project);
        lock (_sync)
        {
            ThrowIfDisposed();
            var asset = _assets.FirstOrDefault(item => item.Id == assetId);
            if (asset is null) return false;
            if (ProjectAssetReferences.Find(project).Contains(assetId))
                throw new InvalidOperationException("资源仍被工作流引用，不能删除。");
            _assets.Remove(asset);
            RemoveBlobIfUnusedLocked(asset.ContentHash);
            return true;
        }
    }

    public int RemoveUnreferenced(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        lock (_sync)
        {
            ThrowIfDisposed();
            var references = ProjectAssetReferences.Find(project);
            var removed = _assets.RemoveAll(asset => !references.Contains(asset.Id));
            var activeHashes = _assets.Select(asset => asset.ContentHash).ToHashSet(StringComparer.Ordinal);
            foreach (var hash in _blobs.Keys.Where(hash => !activeHashes.Contains(hash)).ToArray())
                _blobs.Remove(hash);
            return removed;
        }
    }

    public ValueTask<ResolvedAsset?> ResolveAsync(string assetId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            ThrowIfDisposed();
            var asset = _assets.FirstOrDefault(item => item.Id == assetId);
            if (asset is null || !_blobs.TryGetValue(asset.ContentHash, out var blob))
                return ValueTask.FromResult<ResolvedAsset?>(null);
            return ValueTask.FromResult<ResolvedAsset?>(
                new ResolvedAsset(asset.Id, asset.Format, asset.ContentHash, blob.Content.AsMemory()));
        }
    }

    public ProjectAssetStoreSnapshot ExportSnapshot()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            return new ProjectAssetStoreSnapshot(
                _assets.Select(Clone).ToArray(),
                _blobs.Values.Select(blob => new AssetBlob(blob.ContentHash, blob.Format, blob.Content.ToArray())).ToArray());
        }
    }

    internal void Restore(ProjectAsset asset, ReadOnlyMemory<byte> content)
    {
        var info = AssetContentInspector.Inspect(content);
        if (!string.Equals(info.ContentHash, asset.ContentHash, StringComparison.Ordinal)
            || !string.Equals(info.Format, asset.Format, StringComparison.Ordinal)
            || info.SizeBytes != asset.SizeBytes)
            throw new InvalidDataException($"资源 {asset.Id} 的索引与二进制内容不一致。");
        lock (_sync)
        {
            ThrowIfDisposed();
            if (_assets.Any(item => item.Id == asset.Id))
                throw new InvalidDataException($"资源 ID 重复：{asset.Id}。");
            _assets.Add(Clone(asset));
            if (!_blobs.ContainsKey(asset.ContentHash))
                _blobs.Add(asset.ContentHash, new AssetBlob(asset.ContentHash, asset.Format, content.ToArray()));
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            _assets.Clear();
            _blobs.Clear();
        }
        GC.SuppressFinalize(this);
    }

    private ProjectAsset FindLocked(string assetId) =>
        _assets.FirstOrDefault(asset => string.Equals(asset.Id, assetId, StringComparison.Ordinal))
        ?? throw new KeyNotFoundException($"资源 {assetId} 不存在。");

    private void RemoveBlobIfUnusedLocked(string hash)
    {
        if (!_assets.Any(asset => string.Equals(asset.ContentHash, hash, StringComparison.Ordinal)))
            _blobs.Remove(hash);
    }

    private static string NormalizeName(string name)
    {
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length == 0) throw new ArgumentException("资源名称不能为空。", nameof(name));
        if (normalized.Length > 256) throw new ArgumentException("资源名称不能超过 256 个字符。", nameof(name));
        return normalized;
    }

    private static string NormalizeType(string type)
    {
        var normalized = string.IsNullOrWhiteSpace(type) ? "imageTemplate" : type.Trim();
        if (normalized.Length > 64) throw new ArgumentException("资源类型不能超过 64 个字符。", nameof(type));
        return normalized;
    }

    private static ProjectAsset Clone(ProjectAsset asset) => new()
    {
        Id = asset.Id,
        Name = asset.Name,
        Type = asset.Type,
        ContentHash = asset.ContentHash,
        Format = asset.Format,
        SizeBytes = asset.SizeBytes,
        Width = asset.Width,
        Height = asset.Height
    };

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
