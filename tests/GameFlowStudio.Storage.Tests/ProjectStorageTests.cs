using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Contracts.Nodes;
using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Storage.Projects;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameFlowStudio.Storage.Tests;

public sealed class ProjectStorageTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "OpenScriptStudio.Storage.Tests", Guid.NewGuid().ToString("N"));
    private readonly ProjectStorageService _storage = new(NullLogger<ProjectStorageService>.Instance);

    public ProjectStorageTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public async Task SnapshotKeepsJumpTargetsAndImageAfterEditingAndClosingSource()
    {
        using var store = new ProjectAssetStore();
        var original = Png(4, 3);
        var image = await store.CreateAsync("shared", "imageTemplate", original, CancellationToken.None);
        var project = CreateProject(store.Assets);
        var start = project.Scripts[1];
        start.Workflow.Nodes[1].Type = NodeTypes.Jump;
        start.Workflow.Nodes[1].Data.Parameters["scriptId"] = ProjectJson.Element("script-one");
        start.Workflow.Nodes[1].Data.Parameters["actionId"] = ProjectJson.Element("condition");
        var snapshot = await ExecutionSnapshotBuilder.CreateAsync(project, store, "script-two", 7);
        await store.ReplaceAsync(image.Id, Png(8, 9), CancellationToken.None);
        project.Scripts[0].Workflow.Nodes.Clear();
        project.Scripts.Clear();
        store.Delete(project, image.Id);
        store.Dispose();

        Assert.Equal(7, snapshot.Revision);
        Assert.Equal(2, snapshot.Scripts.Count);
        Assert.Equal("script-two", snapshot.RequireStartScript().Id);
        Assert.Equal("condition", snapshot.FindScript("script-one")!.Nodes[1].Id);
        Assert.Equal(original, Assert.Single(snapshot.Assets).Content);
    }

    [Fact]
    public async Task CreateSaveCloseReopenRoundTripsProjectScriptsLayoutAndAssets()
    {
        var store = new ProjectAssetStore();
        var content = Png(4, 3);
        var first = await store.CreateAsync("first", "imageTemplate", content, CancellationToken.None);
        var second = await store.CreateAsync("second", "screenshotTemplate", content, CancellationToken.None);
        var project = CreateProject(store.Assets);
        var path = Path.Combine(_directory, "roundtrip.oss");

        var receipt = await _storage.SaveProjectAsync(new("session", path, 3, project, store), CancellationToken.None);
        Assert.Equal(3, receipt.Revision);
        store.Dispose();

        using (var archive = ZipFile.OpenRead(path))
        {
            Assert.Equal(7, archive.Entries.Count);
            Assert.Contains(archive.Entries, entry => entry.FullName == "manifest.json");
            Assert.Contains(archive.Entries, entry => entry.FullName == "assets/index.json");
            Assert.Single(archive.Entries, entry => entry.FullName.StartsWith("assets/blobs/", StringComparison.Ordinal));
            Assert.Equal(2, project.Assets.Count(asset => asset.ContentHash == first.ContentHash));
            Assert.NotEqual(first.Id, second.Id);
            Assert.DoesNotContain(archive.Entries, entry => entry.FullName.Contains("position", StringComparison.Ordinal));
            var manifest = ReadEntryJson(archive, "manifest.json");
            Assert.False(manifest.TryGetProperty("nodes", out _));
            var workflow = ReadEntryJson(archive, "scripts/script-one/workflow.json");
            Assert.False(workflow.GetProperty("nodes")[0].TryGetProperty("position", out _));
            var layout = ReadEntryJson(archive, "scripts/script-one/layout.json");
            Assert.False(layout.TryGetProperty("edges", out _));
        }

        var opened = await _storage.LoadProjectAsync(path, CancellationToken.None);
        try
        {
            Assert.Equal("project-roundtrip", opened.Project.Metadata.Id);
            Assert.Equal("Roundtrip", opened.Project.Metadata.Name);
            Assert.Equal(["script-one", "script-two"], opened.Project.Scripts.Select(script => script.Identity.Id));
            var script = opened.Project.Scripts[0];
            Assert.Equal("Main", script.Identity.Name);
            Assert.Equal(321, script.Workflow.Settings.DefaultNodeDelayMs);
            Assert.Equal(VariableType.Number, script.Workflow.Variables["counter"].Type);
            Assert.Equal(17, script.Workflow.Variables["counter"].Value.GetInt32());
            Assert.Equal(["start", "condition", "end"], script.Workflow.Nodes.Select(node => node.Id));
            Assert.Equal("true", script.Workflow.Edges[1].SourceHandle);
            var conditionLayout = script.Layout.Nodes["condition"];
            Assert.Equal(12.5, conditionLayout.X);
            Assert.Equal(34.5, conditionLayout.Y);
            Assert.Equal(180, conditionLayout.Width);
            Assert.Equal(70, conditionLayout.Height);
            var group = Assert.Single(script.Layout.Groups);
            Assert.Equal("group-a", group.Id);
            Assert.Equal(["condition", "end"], group.NodeIds);
            Assert.Equal(0.8, script.Layout.Viewport!.Zoom);
            Assert.Equal(2, opened.Project.Assets.Count);
            var resolved = await opened.Assets.ResolveAsync(second.Id, CancellationToken.None);
            Assert.NotNull(resolved);
            Assert.Equal(content, resolved.Content.ToArray());
        }
        finally
        {
            opened.Assets.Dispose();
        }
    }

    [Fact]
    public async Task ImportedAssetRemainsAvailableAfterSourceDeletionAndProjectMove()
    {
        var sourcePath = Path.Combine(_directory, "template.png");
        await File.WriteAllBytesAsync(sourcePath, Png(2, 2));
        var store = new ProjectAssetStore();
        var asset = await store.ImportAsync(sourcePath, "imported", "imageTemplate", CancellationToken.None);
        var project = CreateProject(store.Assets);
        var path = Path.Combine(_directory, "portable.oss");
        await _storage.SaveProjectAsync(new("portable", path, 1, project, store), CancellationToken.None);
        store.Dispose();
        File.Delete(sourcePath);

        var movedDirectory = Path.Combine(_directory, "moved");
        Directory.CreateDirectory(movedDirectory);
        var movedPath = Path.Combine(movedDirectory, "portable.oss");
        File.Move(path, movedPath);
        var opened = await _storage.LoadProjectAsync(movedPath, CancellationToken.None);
        try
        {
            var resolved = await opened.Assets.ResolveAsync(asset.Id, CancellationToken.None);
            Assert.NotNull(resolved);
            Assert.Equal(Png(2, 2), resolved.Content.ToArray());
        }
        finally
        {
            opened.Assets.Dispose();
        }
    }

    [Fact]
    public async Task SharedPhysicalContentSurvivesLogicalAssetDeletionUntilLastReference()
    {
        var store = new ProjectAssetStore();
        var content = Png(1, 1);
        var first = await store.CreateAsync("a", "imageTemplate", content, CancellationToken.None);
        var second = await store.CreateAsync("b", "imageTemplate", content, CancellationToken.None);
        var project = new Project { Assets = store.Assets.ToList() };

        Assert.True(store.Delete(project, first.Id));
        project.Assets = store.Assets.ToList();
        Assert.NotNull(await store.ResolveAsync(second.Id, CancellationToken.None));
        Assert.Null(await store.ResolveAsync(first.Id, CancellationToken.None));
        Assert.Single(store.ExportSnapshot().Blobs);
        Assert.True(store.Delete(project, second.Id));
        Assert.Empty(store.ExportSnapshot().Blobs);
    }

    [Fact]
    public async Task ReplaceKeepsLogicalIdAndDoesNotMutateIndependentLogicalAsset()
    {
        var store = new ProjectAssetStore();
        var first = await store.CreateAsync("a", "imageTemplate", Png(1, 1), CancellationToken.None);
        var second = await store.CreateAsync("b", "imageTemplate", Png(2, 2), CancellationToken.None);
        var originalSecondHash = second.ContentHash;
        var replacement = Png(3, 4);

        var replaced = await store.ReplaceAsync(first.Id, replacement, CancellationToken.None);

        Assert.Equal(first.Id, replaced.Id);
        Assert.NotEqual(first.ContentHash, replaced.ContentHash);
        Assert.Equal(replacement, (await store.ResolveAsync(first.Id, CancellationToken.None))!.Content.ToArray());
        var other = await store.ResolveAsync(second.Id, CancellationToken.None);
        Assert.NotNull(other);
        Assert.Equal(originalSecondHash, other.ContentHash);
        Assert.Equal(Png(2, 2), other.Content.ToArray());
    }

    [Fact]
    public async Task ReplaceSharedContentDoesNotChangeOtherLogicalResource()
    {
        var store = new ProjectAssetStore();
        var shared = Png(1, 1);
        var first = await store.CreateAsync("a", "imageTemplate", shared, CancellationToken.None);
        var second = await store.CreateAsync("b", "imageTemplate", shared, CancellationToken.None);

        await store.ReplaceAsync(first.Id, Png(5, 5), CancellationToken.None);

        var other = await store.ResolveAsync(second.Id, CancellationToken.None);
        Assert.Equal(shared, other!.Content.ToArray());
        Assert.Equal(2, store.ExportSnapshot().Blobs.Count);
    }

    [Fact]
    public async Task CrossProjectCopyCreatesNewLogicalAssetIdAndDeduplicatesContent()
    {
        var content = Png(2, 3);
        using var source = new ProjectAssetStore();
        using var target = new ProjectAssetStore();
        var original = await source.CreateAsync("source", "imageTemplate", content, CancellationToken.None);

        var copied = target.CopyAsset(original, content);

        Assert.NotEqual(original.Id, copied.Id);
        Assert.Equal(original.ContentHash, copied.ContentHash);
        Assert.Equal(content, (await target.ResolveAsync(copied.Id, CancellationToken.None))!.Content.ToArray());
        Assert.Single(target.ExportSnapshot().Blobs);
    }

    [Fact]
    public async Task ReferencedAssetCannotBeDeletedAndCleanupOnlyRemovesUnreferencedAssets()
    {
        var store = new ProjectAssetStore();
        var referenced = await store.CreateAsync("used", "imageTemplate", Png(1, 1), CancellationToken.None);
        var unused = await store.CreateAsync("unused", "imageTemplate", Png(2, 1), CancellationToken.None);
        var project = CreateProject(store.Assets);
        project.Scripts[0].Workflow.Nodes[1].Data.Parameters["imageAssetId"] = ProjectJson.Element(referenced.Id);

        Assert.Throws<InvalidOperationException>(() => store.Delete(project, referenced.Id));
        Assert.Equal(1, store.RemoveUnreferenced(project));
        Assert.DoesNotContain(store.Assets, asset => asset.Id == unused.Id);
        Assert.Contains(store.Assets, asset => asset.Id == referenced.Id);
    }

    [Fact]
    public async Task IncompleteDraftWithExecutionErrorsCanStillBeSavedAndReopened()
    {
        var store = new ProjectAssetStore();
        var project = new Project
        {
            Metadata = new() { Id = "project-draft", Name = "Draft" },
            Scripts =
            [
                new Script
                {
                    Identity = new() { Id = "script-draft", Name = "Draft" },
                    Workflow = new()
                    {
                        Nodes =
                        [
                            new WorkflowNode
                            {
                                Id = "start",
                                Type = NodeTypes.Start,
                                Data = new() { DisplayName = "Start", Enabled = true }
                            },
                            new WorkflowNode
                            {
                                Id = "program",
                                Type = NodeTypes.RunProgram,
                                Data = new()
                                {
                                    DisplayName = "Program",
                                    Enabled = true,
                                    Parameters = { ["path"] = ProjectJson.Element("") }
                                }
                            }
                        ]
                    },
                    Layout = new() { Nodes = { ["start"] = new(), ["program"] = new() { X = 200 } } }
                }
            ]
        };
        var path = Path.Combine(_directory, "draft.oss");

        await _storage.SaveProjectAsync(new("draft", path, 1, project, store), CancellationToken.None);
        var opened = await _storage.LoadProjectAsync(path, CancellationToken.None);
        try
        {
            Assert.Equal("project-draft", opened.Project.Metadata.Id);
            Assert.DoesNotContain(opened.Project.Scripts[0].Workflow.Nodes, node => node.Type == NodeTypes.End);
        }
        finally
        {
            opened.Assets.Dispose();
        }
    }

    [Fact]
    public async Task FailedFirstSaveReleasesPathForAnotherSession()
    {
        using var store = new ProjectAssetStore();
        var project = CreateProject(store.Assets);
        var path = Path.Combine(_directory, "blocked.oss");
        Directory.CreateDirectory(path);
        await Assert.ThrowsAnyAsync<IOException>(() =>
            _storage.SaveProjectAsync(new("first", path, 1, project, store), CancellationToken.None));
        Directory.Delete(path);
        await _storage.SaveProjectAsync(new("second", path, 1, project, store), CancellationToken.None);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task MalformedManifestFallsBackToBackupWithoutReleasingOriginalOwnership()
    {
        using var store = new ProjectAssetStore();
        var project = CreateProject(store.Assets);
        var path = Path.Combine(_directory, "bad-json.oss");
        await _storage.SaveProjectAsync(new("first", path, 1, project, store), CancellationToken.None);
        var bytes = await File.ReadAllBytesAsync(path);
        WriteZip(path, [("manifest.json", "{"u8.ToArray())]);
        await Assert.ThrowsAsync<InvalidDataException>(() => _storage.OpenProjectAsync(path, "first", CancellationToken.None));
        await Assert.ThrowsAsync<ProjectFileInUseException>(() => _storage.OpenProjectAsync(path, "second", CancellationToken.None));
        await File.WriteAllBytesAsync(path + ".bak", bytes);
        var opened = await _storage.OpenProjectAsync(path, "first", CancellationToken.None);
        using var assets = opened.Assets;
        Assert.True(opened.RecoveredFromBackup);
    }

    [Fact]
    public async Task FailedSaveDoesNotDamageExistingProjectOrLeaveTemporaryFile()
    {
        var store = new ProjectAssetStore();
        var project = CreateProject(store.Assets);
        var path = Path.Combine(_directory, "atomic.oss");
        await _storage.SaveProjectAsync(new("atomic", path, 1, project, store), CancellationToken.None);
        var originalHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        var invalid = ProjectJson.Clone(project);
        invalid.Scripts[0].Workflow.Nodes[1].Id = invalid.Scripts[0].Workflow.Nodes[0].Id;

        await Assert.ThrowsAsync<ProjectIntegrityException>(() =>
            _storage.SaveProjectAsync(new("atomic", path, 2, invalid, store), CancellationToken.None));

        Assert.Equal(originalHash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task ConcurrentSavesToSamePathAreControlledAndProduceValidArchive()
    {
        var store = new ProjectAssetStore();
        var path = Path.Combine(_directory, "concurrent.oss");
        var tasks = Enumerable.Range(0, 8).Select(index =>
        {
            var project = CreateProject(store.Assets);
            project.Metadata.Name = $"Concurrent {index}";
            return _storage.SaveProjectAsync(new("concurrent", path, index + 1, project, store), CancellationToken.None);
        });

        await Task.WhenAll(tasks);

        var opened = await _storage.LoadProjectAsync(path, CancellationToken.None);
        try
        {
            Assert.StartsWith("Concurrent ", opened.Project.Metadata.Name);
            Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
        }
        finally
        {
            opened.Assets.Dispose();
        }
    }

    [Fact]
    public async Task DifferentSessionCannotOverwriteProjectOpenedByAnotherSession()
    {
        var path = Path.Combine(_directory, "owned.oss");
        var firstStore = new ProjectAssetStore();
        var first = CreateProject(firstStore.Assets);
        await _storage.SaveProjectAsync(new("first", path, 1, first, firstStore), CancellationToken.None);
        await _storage.ReleaseProjectAsync(path, "first");
        var opened = await _storage.OpenProjectAsync(path, "owner-a", CancellationToken.None);
        try
        {
            await Assert.ThrowsAsync<ProjectFileInUseException>(() =>
                _storage.SaveProjectAsync(new("owner-b", path, 2, first, firstStore), CancellationToken.None));
        }
        finally
        {
            opened.Assets.Dispose();
            await _storage.ReleaseProjectAsync(path, "owner-a");
            firstStore.Dispose();
        }
    }

    [Fact]
    public async Task CorruptPrimaryFileRecoversFromPreviousBackup()
    {
        var store = new ProjectAssetStore();
        var project = CreateProject(store.Assets);
        var path = Path.Combine(_directory, "backup.oss");
        await _storage.SaveProjectAsync(new("backup", path, 1, project, store), CancellationToken.None);
        var updated = ProjectJson.Clone(project);
        updated.Metadata.Name = "Newer";
        await _storage.SaveProjectAsync(new("backup", path, 2, updated, store), CancellationToken.None);
        await File.WriteAllTextAsync(path, "corrupted");

        var opened = await _storage.LoadProjectAsync(path, CancellationToken.None);
        try
        {
            Assert.True(opened.RecoveredFromBackup);
            Assert.Equal("Roundtrip", opened.Project.Metadata.Name);
        }
        finally
        {
            opened.Assets.Dispose();
            store.Dispose();
        }
    }

    [Fact]
    public async Task OpenRejectsPathTraversalDuplicateAndUnknownArchiveEntries()
    {
        var traversal = Path.Combine(_directory, "traversal.oss");
        WriteZip(traversal, [("manifest.json", Encoding.UTF8.GetBytes("{}")), ("../outside.json", Encoding.UTF8.GetBytes("{}"))]);
        await Assert.ThrowsAsync<InvalidDataException>(() => _storage.LoadProjectAsync(traversal, CancellationToken.None));

        var duplicate = Path.Combine(_directory, "duplicate.oss");
        WriteZip(duplicate, [("manifest.json", Encoding.UTF8.GetBytes("{}")), ("manifest.json", Encoding.UTF8.GetBytes("{}"))]);
        await Assert.ThrowsAsync<InvalidDataException>(() => _storage.LoadProjectAsync(duplicate, CancellationToken.None));

        var unknown = Path.Combine(_directory, "unknown.oss");
        WriteZip(unknown, [("manifest.json", Encoding.UTF8.GetBytes("{}")), ("notes.txt", Encoding.UTF8.GetBytes("x"))]);
        await Assert.ThrowsAsync<InvalidDataException>(() => _storage.LoadProjectAsync(unknown, CancellationToken.None));
    }

    [Fact]
    public async Task OpenRejectsTamperedAssetHashAndLegacyExtension()
    {
        var store = new ProjectAssetStore();
        var asset = await store.CreateAsync("a", "imageTemplate", Png(1, 1), CancellationToken.None);
        var project = CreateProject(store.Assets);
        var path = Path.Combine(_directory, "tampered.oss");
        await _storage.SaveProjectAsync(new("tampered", path, 1, project, store), CancellationToken.None);
        store.Dispose();

        var entries = ReadZip(path);
        var blobName = $"assets/blobs/{asset.ContentHash}.{asset.Format}";
        entries[blobName] = Png(9, 9);
        WriteZip(path, entries.Select(pair => (pair.Key, pair.Value)).ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() => _storage.LoadProjectAsync(path, CancellationToken.None));

        var unsupported = Path.Combine(_directory, "unsupported.archive");
        await File.WriteAllTextAsync(unsupported, "{}");
        await Assert.ThrowsAsync<InvalidDataException>(() => _storage.LoadProjectAsync(unsupported, CancellationToken.None));
    }

    [Fact]
    public async Task OpenRejectsOversizedJsonEntry()
    {
        var path = Path.Combine(_directory, "oversized.oss");
        var oversized = new byte[ProjectStorageService.MaximumJsonBytes + 1];
        WriteZip(path, [("manifest.json", oversized)]);
        await Assert.ThrowsAsync<InvalidDataException>(() => _storage.LoadProjectAsync(path, CancellationToken.None));
    }

    [Fact]
    public async Task RecoverySnapshotNeverOverwritesFormalProjectAndOnlyOffersNewerContent()
    {
        var path = Path.Combine(_directory, "recover.oss");
        var firstStore = new ProjectAssetStore();
        var formal = CreateProject(firstStore.Assets);
        await _storage.SaveProjectAsync(new("formal", path, 1, formal, firstStore), CancellationToken.None);
        var recovery = new ProjectRecoveryService(_storage, NullLogger<ProjectRecoveryService>.Instance, Path.Combine(_directory, "recovery"));
        var changed = ProjectJson.Clone(formal);
        changed.Metadata.Name = "Unsaved Recovery";
        await Task.Delay(20);

        var candidate = await recovery.SaveRecoveryAsync(new("formal", path, 2, changed, firstStore), CancellationToken.None);
        var found = await recovery.FindRecoveryAsync(path, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(candidate.RecoveryPath, found.RecoveryPath);
        Assert.Equal("Roundtrip", (await _storage.LoadProjectAsync(path, CancellationToken.None)).Project.Metadata.Name);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(1));
        Assert.Null(await recovery.FindRecoveryAsync(path, CancellationToken.None));
        await recovery.DeleteRecoveryAsync(path, CancellationToken.None);
        firstStore.Dispose();
    }

    [Fact]
    public void SessionDirtyStateIsDerivedFromRevisionDuringAndAfterSave()
    {
        var store = new ProjectAssetStore();
        var session = new ProjectSession(CreateProject(store.Assets), store, revision: 1, savedRevision: 0);
        Assert.True(session.HasUnsavedChanges);
        session.BeginSave();
        var frozenRevision = session.Revision;
        session.Touch();
        session.MarkSaved(frozenRevision, Path.Combine(_directory, "save.oss"));

        Assert.True(session.HasUnsavedChanges);
        Assert.Equal(frozenRevision + 1, session.Revision);
        Assert.Equal(frozenRevision, session.SavedRevision);
        session.MarkSaved(session.Revision, Path.Combine(_directory, "save.oss"));
        Assert.False(session.HasUnsavedChanges);
        session.Close();
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static Project CreateProject(IReadOnlyList<ProjectAsset> assets)
    {
        var start = new WorkflowNode { Id = "start", Type = NodeTypes.Start, Data = new() { DisplayName = "Start", Enabled = true } };
        var condition = new WorkflowNode
        {
            Id = "condition",
            Type = NodeTypes.ImageCondition,
            Data = new()
            {
                DisplayName = "Condition",
                Enabled = true,
                Parameters =
                {
                    ["coordinateMode"] = ProjectJson.Element("absolute"),
                    ["imageAssetId"] = ProjectJson.Element(assets.FirstOrDefault()?.Id ?? "asset-none"),
                    ["x"] = ProjectJson.Element(10),
                    ["y"] = ProjectJson.Element(20)
                }
            }
        };
        var end = new WorkflowNode { Id = "end", Type = NodeTypes.End, Data = new() { DisplayName = "End", Enabled = true } };
        var main = new Script
        {
            Identity = new() { Id = "script-one", Name = "Main" },
            Workflow = new()
            {
                Settings = new()
                {
                    InteractionMode = ScriptInteractionMode.Foreground,
                    DefaultNodeDelayMs = 321,
                    WindowScope = new() { Enabled = true, MatchPattern = "^Game", ExcludePattern = "test", ExecutionMode = WindowExecutionMode.Serial }
                },
                Variables =
                {
                    ["counter"] = new ProjectVariable { Type = VariableType.Number, Value = ProjectJson.Element(17) }
                },
                Nodes = [start, condition, end],
                Edges =
                [
                    new() { Id = "e1", Source = "start", Target = "condition" },
                    new() { Id = "e2", Source = "condition", SourceHandle = "true", Target = "end" },
                    new() { Id = "e3", Source = "condition", SourceHandle = "false", Target = "end" }
                ]
            },
            Layout = new()
            {
                Nodes =
                {
                    ["start"] = new() { X = 0, Y = 0, Width = 120, Height = 60 },
                    ["condition"] = new() { X = 12.5, Y = 34.5, Width = 180, Height = 70 },
                    ["end"] = new() { X = 260, Y = 0 }
                },
                Groups =
                [
                    new()
                    {
                        Id = "group-a",
                        Name = "Group",
                        NodeIds = ["condition", "end"],
                        Position = new() { X = 10, Y = 20 },
                        Size = new() { Width = 400, Height = 200 },
                        Collapsed = true
                    }
                ],
                Viewport = new() { X = -12, Y = 8, Zoom = 0.8 }
            }
        };
        var second = new Script
        {
            Identity = new() { Id = "script-two", Name = "Second" },
            Workflow = new()
            {
                Nodes =
                [
                    new WorkflowNode { Id = "s2-start", Type = NodeTypes.Start, Data = new() { DisplayName = "Start", Enabled = true } },
                    new WorkflowNode { Id = "s2-end", Type = NodeTypes.End, Data = new() { DisplayName = "End", Enabled = true } }
                ],
                Edges = [new() { Id = "s2-e1", Source = "s2-start", Target = "s2-end" }]
            },
            Layout = new() { Nodes = { ["s2-start"] = new(), ["s2-end"] = new() { X = 200 } } }
        };
        return new Project
        {
            Metadata = new()
            {
                Id = "project-roundtrip",
                Name = "Roundtrip",
                CreatedAt = new DateTimeOffset(2027, 1, 1, 1, 2, 3, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2027, 1, 1, 1, 2, 4, TimeSpan.Zero)
            },
            Scripts = [main, second],
            Assets = assets.Select(asset => new ProjectAsset
            {
                Id = asset.Id,
                Name = asset.Name,
                Type = asset.Type,
                ContentHash = asset.ContentHash,
                Format = asset.Format,
                SizeBytes = asset.SizeBytes,
                Width = asset.Width,
                Height = asset.Height
            }).ToList()
        };
    }

    private static byte[] Png(int width, int height)
    {
        using var stream = new MemoryStream();
        stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string type, byte[] data)
        {
            var header = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(header, (uint)data.Length);
            stream.Write(header);
            stream.Write(Encoding.ASCII.GetBytes(type));
            stream.Write(data);
            stream.Write(new byte[4]);
        }
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8;
        ihdr[9] = 6;
        Chunk("IHDR", ihdr);
        Chunk("IDAT", []);
        Chunk("IEND", []);
        var bytes = stream.ToArray();
        return bytes;
    }

    private static JsonElement ReadEntryJson(ZipArchive archive, string name)
    {
        using var stream = archive.GetEntry(name)!.Open();
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }

    private static Dictionary<string, byte[]> ReadZip(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        return archive.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var stream = entry.Open();
            using var output = new MemoryStream();
            stream.CopyTo(output);
            return output.ToArray();
        }, StringComparer.Ordinal);
    }

    private static void WriteZip(string path, IReadOnlyList<(string Name, byte[] Content)> entries)
    {
        if (File.Exists(path)) File.Delete(path);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false);
        foreach (var (name, content) in entries)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
            using var output = entry.Open();
            output.Write(content);
        }
    }
}
