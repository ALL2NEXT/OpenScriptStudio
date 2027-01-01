using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Storage.Assets;
using Microsoft.Extensions.Logging;

namespace GameFlowStudio.Storage.Projects;

/// <summary>读写标准 ZIP 容器、UTF-8 JSON 清单和原始二进制资源的 OSS 项目存储。</summary>
public sealed partial class ProjectStorageService(ILogger<ProjectStorageService> logger) : IProjectStorageService
{
    public const long MaximumArchiveBytes = 1024L * 1024 * 1024;
    public const long MaximumUncompressedBytes = 2L * 1024 * 1024 * 1024;
    public const int MaximumEntryCount = 20_000;
    public const int MaximumJsonBytes = 16 * 1024 * 1024;
    private const long MaximumCompressionRatio = 1000;

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> SaveGates = PathDictionary<SemaphoreSlim>();
    private static readonly ConcurrentDictionary<string, string> Owners = PathDictionary<string>();
    private static readonly JsonSerializerOptions StrictJsonOptions = new(ProjectJson.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false
    };

    public async Task<OpenedProject> OpenProjectAsync(string filePath, string sessionId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        var fullPath = CanonicalPath(filePath);
        EnsureExtension(fullPath);
        if (!Owners.TryAdd(fullPath, sessionId)
            && (!Owners.TryGetValue(fullPath, out var owner) || !string.Equals(owner, sessionId, StringComparison.Ordinal)))
            throw new ProjectFileInUseException(fullPath);
        try
        {
            return await ReadWithBackupAsync(fullPath, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            ReleaseOwnership(fullPath, sessionId);
            throw;
        }
    }

    public async Task<OpenedProject> LoadProjectAsync(string filePath, CancellationToken cancellationToken)
    {
        var fullPath = CanonicalPath(filePath);
        EnsureExtension(fullPath);
        return await ReadWithBackupAsync(fullPath, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ProjectSaveReceipt> SaveProjectAsync(ProjectSaveRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SessionId);
        var fullPath = CanonicalPath(request.FilePath);
        EnsureExtension(fullPath);
        var frozen = Freeze(request, out var blobSnapshot);
        var saveGate = SaveGates.GetOrAdd(fullPath, static _ => new SemaphoreSlim(1, 1));
        await saveGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? tempPath = null;
        try
        {
            EnsureWriteOwnership(fullPath, request.SessionId);
            var directory = Path.GetDirectoryName(fullPath) ?? throw new InvalidOperationException("无法确定项目目录。");
            Directory.CreateDirectory(directory);
            tempPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
            await WriteArchiveAsync(tempPath, frozen, blobSnapshot, cancellationToken).ConfigureAwait(false);
            await VerifyArchiveAsync(tempPath, frozen.Metadata.UpdatedAt, cancellationToken).ConfigureAwait(false);
            CommitTemporaryFile(tempPath, fullPath);
            tempPath = null;
            logger.LogInformation("项目已保存到 {Path}", fullPath);
            return new ProjectSaveReceipt(request.Revision, frozen.Metadata.UpdatedAt, fullPath);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
        finally
        {
            saveGate.Release();
        }
    }

    public Task ReleaseProjectAsync(string filePath, string sessionId)
    {
        if (!string.IsNullOrWhiteSpace(filePath) && !string.IsNullOrWhiteSpace(sessionId))
            ReleaseOwnership(CanonicalPath(filePath), sessionId);
        return Task.CompletedTask;
    }

    private async Task<OpenedProject> ReadWithBackupAsync(string fullPath, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadArchiveFileAsync(fullPath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException && File.Exists(fullPath + ".bak"))
        {
            logger.LogWarning(exception, "无法读取项目 {Path}，尝试从备份恢复", fullPath);
            var opened = await ReadArchiveFileAsync(fullPath + ".bak", cancellationToken).ConfigureAwait(false);
            return opened with { FilePath = fullPath, RecoveredFromBackup = true };
        }
    }

    private static async Task<OpenedProject> ReadArchiveFileAsync(string path, CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("找不到 OSS 项目文件。", path);
        if (info.Length <= 0 || info.Length > MaximumArchiveBytes)
            throw new InvalidDataException("OSS 项目文件大小无效或超出安全上限。");
        await using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            81920, FileOptions.Asynchronous | FileOptions.RandomAccess);
        var stored = await ReadArchiveAsync(stream, cancellationToken).ConfigureAwait(false);
        return new OpenedProject(stored.Project, stored.Assets, path, stored.UpdatedAt);
    }

    private static async Task<StoredProject> ReadArchiveAsync(Stream stream, CancellationToken cancellationToken)
    {
        ProjectAssetStore? assetStore = null;
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count is <= 0 or > MaximumEntryCount)
                throw new InvalidDataException("ZIP 条目数量超出允许范围。");
            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            long totalUncompressed = 0;
            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ValidateEntryName(entry.FullName);
                if (!entries.TryAdd(entry.FullName, entry))
                    throw new InvalidDataException($"ZIP 包含重复条目：{entry.FullName}。");
                if (entry.Length < 0 || entry.CompressedLength < 0)
                    throw new InvalidDataException("ZIP 条目长度无效。");
                totalUncompressed = checked(totalUncompressed + entry.Length);
                if (totalUncompressed > MaximumUncompressedBytes)
                    throw new InvalidDataException("ZIP 解压后总大小超出安全上限。");
                if (entry.Length > 16 * 1024 * 1024
                    && entry.CompressedLength > 0
                    && entry.Length / Math.Max(1, entry.CompressedLength) > MaximumCompressionRatio)
                    throw new InvalidDataException($"ZIP 条目压缩比异常：{entry.FullName}。");
            }

            var manifestEntry = RequireEntry(entries, ProjectFormat.ManifestEntry);
            using (var document = await ReadJsonDocumentAsync(manifestEntry, cancellationToken).ConfigureAwait(false))
                ValidateManifestShape(document.RootElement);
            var manifest = await ReadJsonAsync<OssManifest>(manifestEntry, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(manifest.Format, ProjectFormat.Identifier, StringComparison.Ordinal)
                || manifest.FormatVersion != ProjectFormat.Version)
                throw new InvalidDataException($"不支持的 OSS 格式或版本：{manifest.Format} / {manifest.FormatVersion}。");
            if (manifest.Scripts is null) throw new InvalidDataException("manifest 缺少 scripts 索引。");
            RequireObjectId(manifest.ProjectId, "项目 ID");
            if (string.IsNullOrWhiteSpace(manifest.ProjectName)) throw new InvalidDataException("manifest 缺少项目名称。");

            var allowed = new HashSet<string>(StringComparer.Ordinal)
            {
                ProjectFormat.ManifestEntry,
                ProjectFormat.AssetIndexEntry
            };
            var project = new Project
            {
                Format = manifest.Format!,
                FormatVersion = manifest.FormatVersion,
                Metadata = new ProjectMetadata
                {
                    Id = manifest.ProjectId!,
                    Name = manifest.ProjectName!,
                    CreatedAt = manifest.CreatedAt,
                    UpdatedAt = manifest.UpdatedAt
                }
            };
            var scriptIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var scriptInfo in manifest.Scripts)
            {
                if (scriptInfo is null || string.IsNullOrWhiteSpace(scriptInfo.Id) || !IsScriptFileId(scriptInfo.Id))
                    throw new InvalidDataException("manifest 包含无效脚本 ID。");
                if (!scriptIds.Add(scriptInfo.Id)) throw new InvalidDataException($"manifest 脚本 ID 重复：{scriptInfo.Id}。");
                if (string.IsNullOrWhiteSpace(scriptInfo.Name)) throw new InvalidDataException($"脚本 {scriptInfo.Id} 缺少名称。");
                var workflowPath = $"scripts/{scriptInfo.Id}/workflow.json";
                var layoutPath = $"scripts/{scriptInfo.Id}/layout.json";
                allowed.Add(workflowPath);
                allowed.Add(layoutPath);
                var workflowEntry = RequireEntry(entries, workflowPath);
                var layoutEntry = RequireEntry(entries, layoutPath);
                using (var document = await ReadJsonDocumentAsync(workflowEntry, cancellationToken).ConfigureAwait(false))
                    ValidateWorkflowShape(document.RootElement);
                using (var document = await ReadJsonDocumentAsync(layoutEntry, cancellationToken).ConfigureAwait(false))
                    ValidateLayoutShape(document.RootElement);
                var workflow = await ReadJsonAsync<OssWorkflowFile>(workflowEntry, cancellationToken).ConfigureAwait(false);
                var layout = await ReadJsonAsync<OssLayoutFile>(layoutEntry, cancellationToken).ConfigureAwait(false);
                var script = new Script
                {
                    Identity = new ScriptIdentity { Id = scriptInfo.Id, Name = scriptInfo.Name },
                    Workflow = new Workflow
                    {
                        Settings = workflow.Settings ?? throw new InvalidDataException($"脚本 {scriptInfo.Id} 缺少 executionSettings。"),
                        Variables = workflow.Variables ?? throw new InvalidDataException($"脚本 {scriptInfo.Id} 缺少 variables。"),
                        Nodes = workflow.Nodes ?? throw new InvalidDataException($"脚本 {scriptInfo.Id} 缺少 nodes。"),
                        Edges = workflow.Edges ?? throw new InvalidDataException($"脚本 {scriptInfo.Id} 缺少 edges。")
                    },
                    Layout = new ScriptLayout
                    {
                        Nodes = layout.Nodes ?? throw new InvalidDataException($"脚本 {scriptInfo.Id} 缺少 layout.nodes。"),
                        Groups = layout.Groups ?? throw new InvalidDataException($"脚本 {scriptInfo.Id} 缺少 layout.groups。"),
                        Viewport = layout.Viewport
                    }
                };
                foreach (var node in script.Workflow.Nodes)
                    script.Layout.Nodes.TryAdd(node.Id, new NodeLayout());
                project.Scripts.Add(script);
            }

            var assetIndexEntry = RequireEntry(entries, ProjectFormat.AssetIndexEntry);
            using (var document = await ReadJsonDocumentAsync(assetIndexEntry, cancellationToken).ConfigureAwait(false))
                ValidateAssetIndexShape(document.RootElement);
            var assetIndex = await ReadJsonAsync<OssAssetIndex>(assetIndexEntry, cancellationToken).ConfigureAwait(false);
            if (assetIndex.Assets is null) throw new InvalidDataException("资源索引缺少 assets。");
            project.Assets = assetIndex.Assets;

            var blobPaths = new HashSet<string>(StringComparer.Ordinal);
            var pathByHash = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var asset in project.Assets)
            {
                RequireObjectId(asset.Id, "资源 ID");
                if (string.IsNullOrWhiteSpace(asset.Name) || string.IsNullOrWhiteSpace(asset.Type))
                    throw new InvalidDataException($"资源 {asset.Id} 缺少名称或类型。");
                if (!IsSha256(asset.ContentHash) || !IsAssetFormat(asset.Format) || asset.SizeBytes < 0)
                    throw new InvalidDataException($"资源 {asset.Id} 的索引字段无效。");
                var blobPath = $"assets/blobs/{asset.ContentHash}.{asset.Format}";
                if (pathByHash.TryGetValue(asset.ContentHash, out var existing) && existing != blobPath)
                    throw new InvalidDataException($"资源哈希 {asset.ContentHash} 对应了不一致的格式。");
                pathByHash[asset.ContentHash] = blobPath;
                blobPaths.Add(blobPath);
                allowed.Add(blobPath);
            }
            foreach (var entryName in entries.Keys)
                if (!allowed.Contains(entryName))
                    throw new InvalidDataException($"OSS 包含非法或未引用条目：{entryName}。");

            assetStore = new ProjectAssetStore();
            foreach (var blobPath in blobPaths.OrderBy(path => path, StringComparer.Ordinal))
            {
                var expected = project.Assets.Where(asset => pathByHash[asset.ContentHash] == blobPath).ToArray();
                var bytes = await ReadEntryBytesAsync(RequireEntry(entries, blobPath), AssetContentInspector.MaximumAssetBytes, cancellationToken).ConfigureAwait(false);
                var inspected = AssetContentInspector.Inspect(bytes);
                var first = expected[0];
                if (inspected.ContentHash != first.ContentHash
                    || inspected.Format != first.Format
                    || expected.Any(asset => asset.SizeBytes != inspected.SizeBytes
                        || asset.Width != inspected.Width || asset.Height != inspected.Height
                        || asset.Format != inspected.Format))
                    throw new InvalidDataException($"资源二进制与索引不一致：{blobPath}。");
                foreach (var asset in expected) assetStore.Restore(asset, bytes);
            }
            ProjectIntegrityValidator.Validate(project);
            var result = new StoredProject(project, assetStore, manifest.UpdatedAt);
            assetStore = null;
            return result;
        }
        finally
        {
            assetStore?.Dispose();
        }
    }

    private static Project Freeze(ProjectSaveRequest request, out ProjectAssetStoreSnapshot blobSnapshot)
    {
        var project = ProjectJson.Clone(request.Project);
        blobSnapshot = request.Assets.ExportSnapshot();
        var storeAssets = blobSnapshot.Assets.ToDictionary(asset => asset.Id, StringComparer.Ordinal);
        foreach (var asset in project.Assets)
            if (!storeAssets.ContainsKey(asset.Id))
                throw new InvalidDataException($"项目资源索引引用了资源池中不存在的资源 {asset.Id}。");
        var blobsByHash = new Dictionary<string, AssetBlob>(StringComparer.Ordinal);
        foreach (var blob in blobSnapshot.Blobs)
        {
            var info = AssetContentInspector.Inspect(blob.Content);
            if (info.ContentHash != blob.ContentHash || info.Format != blob.Format)
                throw new InvalidDataException("资源池中的二进制内容与哈希不一致。");
            blobsByHash.Add(blob.ContentHash, blob);
        }
        foreach (var asset in project.Assets)
            if (!blobsByHash.TryGetValue(asset.ContentHash, out var blob) || blob.Content.LongLength != asset.SizeBytes)
                throw new InvalidDataException($"资源 {asset.Id} 缺少可保存的二进制内容。");
        foreach (var script in project.Scripts)
        foreach (var node in script.Workflow.Nodes)
            script.Layout.Nodes.TryAdd(node.Id, new NodeLayout());
        project.Metadata.UpdatedAt = DateTimeOffset.UtcNow;
        ProjectIntegrityValidator.Validate(project);
        return project;
    }

    private static async Task WriteArchiveAsync(
        string path,
        Project project,
        ProjectAssetStoreSnapshot blobSnapshot,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            81920, FileOptions.Asynchronous | FileOptions.WriteThrough);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var timestamp = project.Metadata.UpdatedAt.UtcDateTime;
            var manifest = new OssManifest
            {
                Format = ProjectFormat.Identifier,
                FormatVersion = ProjectFormat.Version,
                ProjectId = project.Metadata.Id,
                ProjectName = project.Metadata.Name,
                CreatedAt = project.Metadata.CreatedAt,
                UpdatedAt = project.Metadata.UpdatedAt,
                Scripts = project.Scripts.Select(script => new OssScriptIndex
                {
                    Id = script.Identity.Id,
                    Name = script.Identity.Name
                }).ToList()
            };
            await WriteJsonEntryAsync(archive, ProjectFormat.ManifestEntry, manifest, timestamp, cancellationToken).ConfigureAwait(false);
            foreach (var script in project.Scripts)
            {
                var workflow = new OssWorkflowFile
                {
                    Settings = script.Workflow.Settings,
                    Variables = script.Workflow.Variables,
                    Nodes = script.Workflow.Nodes,
                    Edges = script.Workflow.Edges
                };
                var layout = new OssLayoutFile
                {
                    Nodes = script.Layout.Nodes,
                    Groups = script.Layout.Groups,
                    Viewport = script.Layout.Viewport
                };
                await WriteJsonEntryAsync(
                    archive, $"scripts/{script.Identity.Id}/workflow.json", workflow, timestamp, cancellationToken).ConfigureAwait(false);
                await WriteJsonEntryAsync(
                    archive, $"scripts/{script.Identity.Id}/layout.json", layout, timestamp, cancellationToken).ConfigureAwait(false);
            }
            await WriteJsonEntryAsync(
                archive, ProjectFormat.AssetIndexEntry, new OssAssetIndex { Assets = project.Assets }, timestamp, cancellationToken).ConfigureAwait(false);
            var blobsByHash = blobSnapshot.Blobs.ToDictionary(blob => blob.ContentHash, StringComparer.Ordinal);
            foreach (var hash in project.Assets.Select(asset => asset.ContentHash).Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal))
            {
                var blob = blobsByHash[hash];
                var entry = archive.CreateEntry($"assets/blobs/{hash}.{blob.Format}", CompressionLevel.NoCompression);
                entry.LastWriteTime = new DateTimeOffset(timestamp);
                await using var entryStream = entry.Open();
                await entryStream.WriteAsync(blob.Content, cancellationToken).ConfigureAwait(false);
            }
        }
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static async Task WriteJsonEntryAsync<T>(
        ZipArchive archive,
        string entryName,
        T value,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, StrictJsonOptions);
        if (bytes.Length > MaximumJsonBytes)
            throw new InvalidDataException($"JSON 条目 {entryName} 超出 {MaximumJsonBytes} 字节限制。");
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        entry.LastWriteTime = new DateTimeOffset(timestamp);
        await using var stream = entry.Open();
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    private static async Task VerifyArchiveAsync(string path, DateTimeOffset expectedUpdatedAt, CancellationToken cancellationToken)
    {
        var verified = await ReadArchiveFileAsync(path, cancellationToken).ConfigureAwait(false);
        try
        {
            if (verified.UpdatedAt != expectedUpdatedAt)
                throw new InvalidDataException("重新打开临时 OSS 后项目修订时间不一致。");
        }
        finally
        {
            verified.Assets.Dispose();
        }
    }

    private static async Task<JsonDocument> ReadJsonDocumentAsync(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        var bytes = await ReadEntryBytesAsync(entry, MaximumJsonBytes, cancellationToken).ConfigureAwait(false);
        return JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            MaxDepth = 64,
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow
        });
    }

    private static async Task<T> ReadJsonAsync<T>(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        var bytes = await ReadEntryBytesAsync(entry, MaximumJsonBytes, cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<T>(bytes, StrictJsonOptions)
                ?? throw new InvalidDataException($"条目 {entry.FullName} 内容为空。");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"条目 {entry.FullName} 的 JSON 无效：{exception.Message}", exception);
        }
    }

    private static async Task<byte[]> ReadEntryBytesAsync(ZipArchiveEntry entry, int maximumBytes, CancellationToken cancellationToken)
    {
        if (entry.Length > maximumBytes) throw new InvalidDataException($"ZIP 条目 {entry.FullName} 超出大小限制。");
        await using var input = entry.Open();
        using var output = new MemoryStream(entry.Length is > 0 and <= int.MaxValue ? (int)entry.Length : 0);
        var buffer = new byte[81920];
        var total = 0;
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            total = checked(total + read);
            if (total > maximumBytes) throw new InvalidDataException($"ZIP 条目 {entry.FullName} 实际内容超出大小限制。");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        return output.ToArray();
    }

    private static void ValidateManifestShape(JsonElement root)
    {
        RequireKind(root, JsonValueKind.Object, "manifest");
        RequireString(root, "format", "manifest");
        RequireInteger(root, "formatVersion", "manifest");
        RequireString(root, "projectId", "manifest");
        RequireString(root, "projectName", "manifest");
        RequireString(root, "createdAt", "manifest");
        RequireString(root, "updatedAt", "manifest");
        var scripts = RequireProperty(root, "scripts", JsonValueKind.Array, "manifest");
        foreach (var script in scripts.EnumerateArray())
        {
            RequireKind(script, JsonValueKind.Object, "manifest.scripts[]");
            RequireString(script, "id", "manifest.scripts[]");
            RequireString(script, "name", "manifest.scripts[]");
        }
    }

    private static void ValidateWorkflowShape(JsonElement root)
    {
        RequireKind(root, JsonValueKind.Object, "workflow");
        var settings = RequireProperty(root, "settings", JsonValueKind.Object, "workflow");
        RequireProperty(settings, "windowScope", JsonValueKind.Object, "workflow.settings");
        RequireString(settings, "interactionMode", "workflow.settings");
        RequireInteger(settings, "defaultNodeDelayMs", "workflow.settings");
        RequireProperty(root, "variables", JsonValueKind.Object, "workflow");
        var nodes = RequireProperty(root, "nodes", JsonValueKind.Array, "workflow");
        var edges = RequireProperty(root, "edges", JsonValueKind.Array, "workflow");
        foreach (var node in nodes.EnumerateArray())
        {
            RequireKind(node, JsonValueKind.Object, "workflow.nodes[]");
            RequireString(node, "id", "workflow.nodes[]");
            RequireString(node, "type", "workflow.nodes[]");
            if (node.TryGetProperty("position", out _)) throw new InvalidDataException("workflow.json 不得包含节点布局 position。");
            var data = RequireProperty(node, "data", JsonValueKind.Object, "workflow.nodes[]");
            RequireString(data, "displayName", "workflow.nodes[].data");
            RequireProperty(data, "enabled", JsonValueKind.True, "workflow.nodes[].data", JsonValueKind.False);
            RequireProperty(data, "parameters", JsonValueKind.Object, "workflow.nodes[].data");
        }
        foreach (var edge in edges.EnumerateArray())
        {
            RequireKind(edge, JsonValueKind.Object, "workflow.edges[]");
            foreach (var name in new[] { "id", "source", "sourceHandle", "target", "targetHandle" })
                RequireString(edge, name, "workflow.edges[]");
        }
    }

    private static void ValidateLayoutShape(JsonElement root)
    {
        RequireKind(root, JsonValueKind.Object, "layout");
        var nodes = RequireProperty(root, "nodes", JsonValueKind.Object, "layout");
        RequireProperty(root, "groups", JsonValueKind.Array, "layout");
        if (root.TryGetProperty("viewport", out var viewport) && viewport.ValueKind is not (JsonValueKind.Null or JsonValueKind.Object))
            throw new InvalidDataException("layout.viewport 必须是对象或 null。");
        foreach (var property in nodes.EnumerateObject())
        {
            RequireKind(property.Value, JsonValueKind.Object, $"layout.nodes.{property.Name}");
            RequireNumber(property.Value, "x", $"layout.nodes.{property.Name}");
            RequireNumber(property.Value, "y", $"layout.nodes.{property.Name}");
        }
    }

    private static void ValidateAssetIndexShape(JsonElement root)
    {
        RequireKind(root, JsonValueKind.Object, "assets/index");
        var assets = RequireProperty(root, "assets", JsonValueKind.Array, "assets/index");
        foreach (var asset in assets.EnumerateArray())
        {
            RequireKind(asset, JsonValueKind.Object, "assets/index.assets[]");
            foreach (var name in new[] { "id", "name", "type", "contentHash", "format" })
                RequireString(asset, name, "assets/index.assets[]");
            RequireInteger(asset, "sizeBytes", "assets/index.assets[]");
            foreach (var forbidden in new[] { "blobPath", "path" })
                if (asset.TryGetProperty(forbidden, out _))
                    throw new InvalidDataException($"assets/index.json 不得保存可推导的 {forbidden}。");
        }
    }

    private static void ValidateEntryName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 512
            || name.Contains('\\')
            || name.Contains('\0')
            || name.StartsWith('/')
            || name.EndsWith('/')
            || name.Contains("//", StringComparison.Ordinal)
            || name.Split('/').Any(segment => segment is "." or ".." || segment.Length == 0))
            throw new InvalidDataException($"ZIP 条目名称非法：{name}。");
        if (!EntryNamePattern().IsMatch(name))
            throw new InvalidDataException($"ZIP 包含未知路径：{name}。");
    }

    private static ZipArchiveEntry RequireEntry(IReadOnlyDictionary<string, ZipArchiveEntry> entries, string name) =>
        entries.TryGetValue(name, out var entry)
            ? entry
            : throw new InvalidDataException($"OSS 缺少必要条目：{name}。");

    private static void RequireKind(JsonElement value, JsonValueKind expected, string path)
    {
        if (value.ValueKind != expected) throw new InvalidDataException($"{path} 必须是 {expected}。");
    }

    private static JsonElement RequireProperty(JsonElement owner, string name, JsonValueKind expected, string path, params JsonValueKind[] alternatives)
    {
        if (!owner.TryGetProperty(name, out var value))
            throw new InvalidDataException($"{path} 缺少必要字段 {name}。");
        if (value.ValueKind != expected && !alternatives.Contains(value.ValueKind))
            throw new InvalidDataException($"{path}.{name} 类型无效。");
        return value;
    }

    private static void RequireString(JsonElement owner, string name, string path)
    {
        var value = RequireProperty(owner, name, JsonValueKind.String, path);
        if (string.IsNullOrWhiteSpace(value.GetString())) throw new InvalidDataException($"{path}.{name} 不能为空。");
    }

    private static void RequireInteger(JsonElement owner, string name, string path)
    {
        var value = RequireProperty(owner, name, JsonValueKind.Number, path);
        if (!value.TryGetInt64(out _)) throw new InvalidDataException($"{path}.{name} 必须是整数。");
    }

    private static void RequireNumber(JsonElement owner, string name, string path)
    {
        var value = RequireProperty(owner, name, JsonValueKind.Number, path);
        if (!value.TryGetDouble(out var number) || !double.IsFinite(number))
            throw new InvalidDataException($"{path}.{name} 必须是有限数值。");
    }

    private static void RequireObjectId(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || !ObjectIdPattern().IsMatch(value))
            throw new InvalidDataException($"{label}无效：{value}。");
    }

    private static bool IsScriptFileId(string value) => ScriptFileIdPattern().IsMatch(value);
    private static bool IsSha256(string value) => Sha256Pattern().IsMatch(value);
    private static bool IsAssetFormat(string value) => value is "png" or "jpeg" or "webp" or "bmp";

    private static void EnsureWriteOwnership(string fullPath, string sessionId)
    {
        if (!Owners.TryAdd(fullPath, sessionId)
            && (!Owners.TryGetValue(fullPath, out var owner) || !string.Equals(owner, sessionId, StringComparison.Ordinal)))
            throw new ProjectFileInUseException(fullPath);
    }

    private static void ReleaseOwnership(string fullPath, string sessionId)
    {
        if (Owners.TryGetValue(fullPath, out var owner) && owner == sessionId)
            Owners.TryRemove(new KeyValuePair<string, string>(fullPath, sessionId));
    }

    private static void CommitTemporaryFile(string tempPath, string fullPath)
    {
        if (!File.Exists(fullPath))
        {
            File.Move(tempPath, fullPath);
            return;
        }
        var backupPath = fullPath + ".bak";
        if (File.Exists(backupPath)) File.Delete(backupPath);
        try
        {
            File.Replace(tempPath, fullPath, backupPath, ignoreMetadataErrors: true);
        }
        catch (PlatformNotSupportedException)
        {
            File.Copy(fullPath, backupPath, overwrite: true);
            File.Move(tempPath, fullPath, overwrite: true);
        }
    }

    private static string CanonicalPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return Path.GetFullPath(filePath);
    }

    private static void EnsureExtension(string path)
    {
        if (!Path.GetExtension(path).Equals(ProjectFormat.Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"项目文件必须使用 {ProjectFormat.Extension} 扩展名。");
    }

    private static void TryDelete(string? path)
    {
        if (path is null) return;
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static ConcurrentDictionary<string, TValue> PathDictionary<TValue>() =>
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    [GeneratedRegex("^(manifest\\.json|assets/index\\.json|assets/blobs/[a-f0-9]{64}\\.(png|jpeg|webp|bmp)|scripts/[A-Za-z0-9][A-Za-z0-9._-]{0,63}/(workflow|layout)\\.json)$", RegexOptions.CultureInvariant)]
    private static partial Regex EntryNamePattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectIdPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ScriptFileIdPattern();

    [GeneratedRegex("^[a-f0-9]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();

    private sealed record StoredProject(Project Project, ProjectAssetStore Assets, DateTimeOffset UpdatedAt);

    private sealed class OssManifest
    {
        public string? Format { get; set; }
        public int FormatVersion { get; set; }
        public string? ProjectId { get; set; }
        public string? ProjectName { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public List<OssScriptIndex>? Scripts { get; set; }
    }

    private sealed class OssScriptIndex
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class OssWorkflowFile
    {
        public WorkflowExecutionSettings? Settings { get; set; }
        public Dictionary<string, ProjectVariable>? Variables { get; set; }
        public List<WorkflowNode>? Nodes { get; set; }
        public List<WorkflowEdge>? Edges { get; set; }
    }

    private sealed class OssLayoutFile
    {
        public Dictionary<string, NodeLayout>? Nodes { get; set; }
        public List<CanvasGroup>? Groups { get; set; }
        public CanvasViewport? Viewport { get; set; }
    }

    private sealed class OssAssetIndex
    {
        public List<ProjectAsset>? Assets { get; set; }
    }
}

public sealed class ProjectFileInUseException(string filePath)
    : IOException($"项目文件已被另一个编辑会话占用：{filePath}。");
