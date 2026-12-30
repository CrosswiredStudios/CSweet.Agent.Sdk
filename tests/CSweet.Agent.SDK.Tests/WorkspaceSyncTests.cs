using System.IO.Compression;
using System.Text;

namespace CSweet.Agent.SDK.Tests;

[Collection("Workspace sync configuration")]
public sealed class WorkspaceSyncTests : IDisposable
{
    private const string ArchiveVariable = "CSWEET_WORKSPACE_MAXIMUM_ARCHIVE_BYTES";
    private const string ExpandedVariable = "CSWEET_WORKSPACE_MAXIMUM_EXPANDED_BYTES";
    private const string FileCountVariable = "CSWEET_WORKSPACE_MAXIMUM_FILE_COUNT";
    private readonly Dictionary<string, string?> original = new();

    public WorkspaceSyncTests()
    {
        Configure(ArchiveVariable, 1024 * 1024);
        Configure(ExpandedVariable, 16 * 1024 * 1024);
        Configure(FileCountVariable, 4096);
    }

    [Fact]
    public async Task Materialization_falls_back_to_a_snapshot_when_git_cannot_reach_the_platform()
    {
        var workspace = new GitWorkspaceResult(Guid.NewGuid(), Guid.NewGuid(), "/workspace/remote-only", Guid.NewGuid(), "InternalGit", "PullRequest", new string('a', 40), "Ready", false)
            { BranchName = "csweet/task/0123456789abcdef0123456789abcdef/r1" };
        var platform = new UnreachableGitPlatform(Zip("app.js", "from snapshot"));
        var git = new PlatformGitWorkspaceClient(platform);
        var path = PlatformGitWorkspaceClient.LocalWorkspacePath(workspace.WorkspaceId);
        try
        {
            var local = await git.MaterializeAsync(workspace, 1);

            Assert.Equal("from snapshot", await File.ReadAllTextAsync(Path.Combine(local.Path, "app.js")));
            Assert.False(Directory.Exists(Path.Combine(local.Path, ".git")));
            // It stays a snapshot workspace: a save uploads an archive, and inspection names no commit.
            await git.UploadAsync(local, 1);
            Assert.Equal(new[] { "pull", "push" }, platform.Syncs.Select(sync => sync.Direction));
            Assert.NotNull(platform.Syncs[^1].Archive);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
    }

    // Names a Git remote that does not exist, as a runtime without a Git route to the platform would see it.
    private sealed class UnreachableGitPlatform(byte[] snapshot) : IPlatformToolInvoker, IAgentGitRemote
    {
        private static readonly System.Text.Json.JsonSerializerOptions Web = new(System.Text.Json.JsonSerializerDefaults.Web);
        public List<GitWorkspaceSyncRequest> Syncs { get; } = [];

        public AgentGitRemoteAccess? OpenGitRemote(Guid workspaceId, long assignmentRevision) =>
            new(Path.Combine(Path.GetTempPath(), "csweet-no-such-remote-" + workspaceId.ToString("N") + ".git"), new Dictionary<string, string>());

        public Task<System.Text.Json.JsonElement> InvokeAsync(string capability, System.Text.Json.JsonElement arguments, CancellationToken cancellationToken = default)
        {
            Assert.Equal(GitWorkspaceCapabilities.Sync, capability);
            var request = System.Text.Json.JsonSerializer.Deserialize<GitWorkspaceSyncRequest>(arguments, Web)!;
            Syncs.Add(request);
            return Task.FromResult(System.Text.Json.JsonSerializer.SerializeToElement(
                request.Direction == "pull" ? new GitWorkspaceSyncResult(snapshot) : new GitWorkspaceSyncResult(), Web));
        }

        public async IAsyncEnumerable<System.Text.Json.JsonElement> InvokeStreamingAsync(string capability, System.Text.Json.JsonElement arguments,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public Task<IReadOnlyList<AgentToolDescriptor>> ListToolsAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Workspace transfer must not list tools.");
    }

    [Fact, Trait("Category", "AgentHarness")]
    public async Task Workspace_restart_drops_stale_bytecode_from_retained_and_new_snapshots()
    {
        var workspace = new GitWorkspaceResult(Guid.NewGuid(), Guid.NewGuid(), "/workspace/remote-only",
            Guid.NewGuid(), "InternalGit", "PullRequest", new string('a', 40), "Ready", false);
        var source = Zip("src/__pycache__/player.cpython-313.pyc", "old bytecode");
        var runtime = new AgentTestRuntime().RegisterCapability<GitWorkspaceSyncRequest, GitWorkspaceSyncResult>(
            GitWorkspaceCapabilities.Sync, (request, _) =>
            {
                if (request.Direction == "push")
                {
                    source = request.Archive!;
                    return Task.FromResult(new GitWorkspaceSyncResult());
                }
                return Task.FromResult(new GitWorkspaceSyncResult(source));
            });
        var git = runtime.CreateContext().Platform.Git;
        var path = PlatformGitWorkspaceClient.LocalWorkspacePath(workspace.WorkspaceId);
        try
        {
            var local = await git.MaterializeAsync(workspace, 1);
            var cache = Path.Combine(path, "src", "__pycache__", "player.cpython-313.pyc");
            Assert.False(File.Exists(cache));
            Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
            await File.WriteAllTextAsync(cache, "generated again");
            await File.WriteAllTextAsync(Path.Combine(path, "src", "player.py"), "def create_player(): return 1");
            await git.UploadAsync(local, 1);
            using var zip = new ZipArchive(new MemoryStream(source));
            Assert.Equal("src/player.py", Assert.Single(zip.Entries).FullName);
            Assert.True(File.Exists(cache));
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
    }

    [Fact]
    public async Task Materialization_preserves_edits_and_uploaded_source_recovers_after_restart()
    {
        var workspace = new GitWorkspaceResult(Guid.NewGuid(), Guid.NewGuid(), "/workspace/remote-only", Guid.NewGuid(), "InternalGit", "PullRequest", new string('a', 40), "Ready", false);
        var source = Zip("app.js", "original");
        var runtime = new AgentTestRuntime().RegisterCapability<GitWorkspaceSyncRequest, GitWorkspaceSyncResult>(GitWorkspaceCapabilities.Sync, (request, _) =>
        {
            Assert.Equal(workspace.WorkspaceId, request.WorkspaceId); Assert.Equal(1, request.AssignmentRevision);
            if (request.Direction == "push") { source = request.Archive!; return Task.FromResult(new GitWorkspaceSyncResult()); }
            Assert.Null(request.Archive); return Task.FromResult(new GitWorkspaceSyncResult(source));
        });
        var git = runtime.CreateContext().Platform.Git;
        var path = PlatformGitWorkspaceClient.LocalWorkspacePath(workspace.WorkspaceId);
        try
        {
            var local = await git.MaterializeAsync(workspace, 1);
            Assert.Equal("original", await File.ReadAllTextAsync(Path.Combine(local.Path, "app.js")));
            await File.WriteAllTextAsync(Path.Combine(local.Path, "app.js"), "edited and tested");
            await git.MaterializeAsync(workspace, 1);
            Assert.Equal("edited and tested", await File.ReadAllTextAsync(Path.Combine(local.Path, "app.js")));
            await git.UploadAsync(local, 1);
            using (var zip = new ZipArchive(new MemoryStream(source))) Assert.Equal("app.js", Assert.Single(zip.Entries).FullName);
            Directory.Delete(path, recursive: true);
            var restored = await git.MaterializeAsync(workspace, 1);
            Assert.Equal("edited and tested", await File.ReadAllTextAsync(Path.Combine(restored.Path, "app.js")));
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("/absolute")]
    [InlineData(".git/config")]
    [InlineData("C:/escape")]
    public async Task Materialization_rejects_unsafe_archive_paths(string entry)
    {
        var workspace = new GitWorkspaceResult(Guid.NewGuid(), Guid.NewGuid(), "ignored", Guid.NewGuid(), "InternalGit", "PullRequest", "base", "Ready", false);
        var runtime = new AgentTestRuntime().RegisterCapability<GitWorkspaceSyncRequest, GitWorkspaceSyncResult>(GitWorkspaceCapabilities.Sync,
            (_, _) => Task.FromResult(new GitWorkspaceSyncResult(Zip(entry, "untrusted"))));
        await Assert.ThrowsAsync<InvalidDataException>(() => runtime.CreateContext().Platform.Git.MaterializeAsync(workspace, 1));
        Assert.False(Directory.Exists(PlatformGitWorkspaceClient.LocalWorkspacePath(workspace.WorkspaceId)));
    }

    [Fact]
    public async Task Upload_rejects_caller_selected_paths()
    {
        var workspace = new GitWorkspaceResult(Guid.NewGuid(), Guid.NewGuid(), Path.GetTempPath(), Guid.NewGuid(), "InternalGit", "PullRequest", "base", "Ready", false);
        await Assert.ThrowsAsync<ArgumentException>(() => new AgentTestRuntime().CreateContext().Platform.Git.UploadAsync(workspace, 1));
    }

    [Fact]
    public async Task Materialization_uses_platform_configured_archive_limit()
    {
        Environment.SetEnvironmentVariable(ArchiveVariable, "1");
        var workspace = new GitWorkspaceResult(Guid.NewGuid(), Guid.NewGuid(), "ignored", Guid.NewGuid(),
            "InternalGit", "PullRequest", "base", "Ready", false);
        var runtime = new AgentTestRuntime().RegisterCapability<GitWorkspaceSyncRequest, GitWorkspaceSyncResult>(
            GitWorkspaceCapabilities.Sync,
            (_, _) => Task.FromResult(new GitWorkspaceSyncResult(Zip("app.js", "content"))));

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            runtime.CreateContext().Platform.Git.MaterializeAsync(workspace, 1));

        Assert.Contains("configured 1-byte transfer limit", error.Message);
    }

    [Fact]
    public async Task Materialization_requires_platform_workspace_configuration()
    {
        Environment.SetEnvironmentVariable(ArchiveVariable, null);
        var workspace = new GitWorkspaceResult(Guid.NewGuid(), Guid.NewGuid(), "ignored", Guid.NewGuid(),
            "InternalGit", "PullRequest", "base", "Ready", false);
        var runtime = new AgentTestRuntime().RegisterCapability<GitWorkspaceSyncRequest, GitWorkspaceSyncResult>(
            GitWorkspaceCapabilities.Sync,
            (_, _) => Task.FromResult(new GitWorkspaceSyncResult(Zip("app.js", "content"))));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            runtime.CreateContext().Platform.Git.MaterializeAsync(workspace, 1));

        Assert.Contains(ArchiveVariable, error.Message);
    }

    [Fact]
    public async Task DependencyInstallsDoNotEnterPublishedSourceButLockfilesDo()
    {
        var workspace = new GitWorkspaceResult(Guid.NewGuid(), Guid.NewGuid(), "ignored", Guid.NewGuid(),
            "InternalGit", "PullRequest", "base", "Ready", false);
        byte[]? published = null;
        var runtime = new AgentTestRuntime().RegisterCapability<GitWorkspaceSyncRequest, GitWorkspaceSyncResult>(
            GitWorkspaceCapabilities.Sync, (request, _) =>
            {
                if (request.Direction == "push") { published = request.Archive; return Task.FromResult(new GitWorkspaceSyncResult()); }
                return Task.FromResult(new GitWorkspaceSyncResult(Zip("package.json", "{\"name\":\"fixture\"}")));
            });
        var path = PlatformGitWorkspaceClient.LocalWorkspacePath(workspace.WorkspaceId);
        try
        {
            var local = await runtime.CreateContext().Platform.Git.MaterializeAsync(workspace, 1);
            await File.WriteAllTextAsync(Path.Combine(path, "package-lock.json"), "{\"lockfileVersion\":3}");
            foreach (var directory in new[] { "node_modules", ".venv" })
            {
                Directory.CreateDirectory(Path.Combine(path, directory));
                await File.WriteAllBytesAsync(Path.Combine(path, directory, "download.bin"), new byte[2 * 1024 * 1024]);
            }
            await runtime.CreateContext().Platform.Git.UploadAsync(local, 1);
            using var archive = new ZipArchive(new MemoryStream(published!));
            Assert.Equal(new[] { "package-lock.json", "package.json" }, archive.Entries.Select(x => x.FullName).Order(StringComparer.Ordinal));
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    }

    public void Dispose()
    {
        foreach (var pair in original)
            Environment.SetEnvironmentVariable(pair.Key, pair.Value);
    }

    private void Configure(string name, int value)
    {
        original[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value.ToString());
    }

    private static byte[] Zip(string name, string text)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(zip.CreateEntry(name).Open(), Encoding.UTF8)) writer.Write(text);
        return stream.ToArray();
    }
}

[CollectionDefinition("Workspace sync configuration", DisableParallelization = true)]
public sealed class WorkspaceSyncConfigurationCollection;
