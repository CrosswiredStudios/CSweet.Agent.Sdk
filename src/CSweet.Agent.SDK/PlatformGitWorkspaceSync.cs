using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace CSweet.Agent.SDK;

public sealed record GitWorkspaceSyncRequest(Guid WorkspaceId, long AssignmentRevision, string Direction,
    string IdempotencyKey, byte[]? Archive = null)
{
    public string? CommandClass { get; init; }
    public string? InputFingerprint { get; init; }
    public WorkspaceResumeSummary? ResumeSummary { get; init; }
    /// <summary>For the <c>checkpoint</c> direction: the commit pushed to the work branch.</summary>
    public string? PushedCommitSha { get; init; }
}
public sealed record GitWorkspaceSyncResult(byte[]? Archive = null)
{
    public WorkspaceCheckpointReceipt? Checkpoint { get; init; }
    public IReadOnlyList<WorkloadResourceHint> ResourceProfiles { get; init; } = [];
    public WorkspaceResumeSummary? ResumeSummary { get; init; }
}

public sealed partial class PlatformGitWorkspaceClient
{
    public const string SyncCapability = "git.workspace.sync.v1";
    private const string MaximumArchiveBytesVariable = "CSWEET_WORKSPACE_MAXIMUM_ARCHIVE_BYTES";
    private const string MaximumExpandedBytesVariable = "CSWEET_WORKSPACE_MAXIMUM_EXPANDED_BYTES";
    private const string MaximumFileCountVariable = "CSWEET_WORKSPACE_MAXIMUM_FILE_COUNT";
    public static string LocalWorkspaceRoot => Path.Combine(Path.GetTempPath(), "csweet-workspaces");
    public static string LocalWorkspacePath(Guid workspaceId) => Path.Combine(LocalWorkspaceRoot, workspaceId.ToString("N"));

    /// <summary>Capture safe publishable source for a paired private execution checkpoint.</summary>
    public static Task<byte[]> CaptureSourceAsync(string workspacePath, CancellationToken token = default) =>
        CreateSnapshotAsync(workspacePath, token);

    /// <summary>Restore an authorized paired source archive into a new, empty directory only.</summary>
    public static Task RestoreSourceAsync(byte[] archive, string emptyDirectory, CancellationToken token = default)
    {
        if (Directory.Exists(emptyDirectory) && Directory.EnumerateFileSystemEntries(emptyDirectory).Any())
            throw new InvalidOperationException("Checkpoint restoration requires an empty directory.");
        return ExtractSnapshotAsync(archive, emptyDirectory, token);
    }

    /// <summary>Download the authorized snapshot into this isolated runtime's writable temporary storage.
    /// Existing edits are preserved. A runtime restart can recover from Core's retained snapshot.</summary>
    public async Task<GitWorkspaceResult> MaterializeAsync(GitWorkspaceResult workspace, long assignmentRevision, CancellationToken ct = default)
    {
        if (workspace.WorkspaceId == Guid.Empty || assignmentRevision < 1) throw new ArgumentException("A current workspace is required.");
        // Git delivery when the platform names a work branch and this transport can carry Git. A workspace
        // already downloaded as a snapshot stays a snapshot workspace for its lifetime in this runtime.
        if (UsesGit(workspace, assignmentRevision, allowNew: true))
        {
            try { return await CloneAsync(workspace, assignmentRevision, ct); }
            catch (GitWorkspaceCommandException failure) when (!Directory.Exists(LocalWorkspacePath(workspace.WorkspaceId)))
            {
                // git is missing from the image, or the route to the platform does not carry Git yet. Nothing is
                // on disk, so this assignment can still be served by a snapshot. One line, so the cause is findable.
                var detail = failure.Detail.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                Console.Error.WriteLine($"csweet.git.fallback workspace={workspace.WorkspaceId:D} {failure.Message} {(detail.Length > 300 ? detail[..300] : detail)}");
            }
        }
        var result = await InvokeAsync<GitWorkspaceSyncRequest, GitWorkspaceSyncResult>(SyncCapability,
            new(workspace.WorkspaceId, assignmentRevision, "pull", $"workspace:{workspace.WorkspaceId:N}:pull:{assignmentRevision}"), ct);
        var path = LocalWorkspacePath(workspace.WorkspaceId);
        var receipt = Path.Combine(path, ".csweet", "runtime-workspace.txt");
        var identity = $"{workspace.WorkspaceId:D}:{assignmentRevision}";
        EnsureNoLinks(path);
        if (Directory.Exists(path))
        {
            EnsureNoLinks(receipt);
            if (!File.Exists(receipt) || await File.ReadAllTextAsync(receipt, ct) != identity)
                throw new InvalidOperationException("The local workspace identity does not match the retained assignment.");
            return workspace with { Path = path, ResourceProfiles = result.ResourceProfiles, ResumeSummary = result.ResumeSummary };
        }
        var archive = result.Archive ?? throw new InvalidDataException("The platform returned no source snapshot.");
        var limits = ReadWorkspaceLimits();
        if (archive.Length > limits.MaximumArchiveBytes)
            throw new InvalidDataException($"The source snapshot exceeds the configured {limits.MaximumArchiveBytes}-byte transfer limit.");
        Directory.CreateDirectory(LocalWorkspaceRoot);
        var staging = Path.Combine(LocalWorkspaceRoot, ".prepare-" + Guid.NewGuid().ToString("N"));
        try
        {
            await ExtractSnapshotAsync(archive, staging, ct);
            Directory.CreateDirectory(Path.Combine(staging, ".csweet"));
            await File.WriteAllTextAsync(Path.Combine(staging, ".csweet", "runtime-workspace.txt"), identity, ct);
            Directory.Move(staging, path);
        }
        finally { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); }
        return workspace with { Path = path, ResourceProfiles = result.ResourceProfiles, ResumeSummary = result.ResumeSummary };
    }

    /// <summary>Send edited source back to Core before inspection or publication. No Git credentials or host mounts.</summary>
    public async Task UploadAsync(GitWorkspaceResult workspace, long assignmentRevision, CancellationToken ct = default)
        => await UploadCheckpointAsync(workspace, assignmentRevision, ct);

    /// <summary>Upload safe source and receive a platform-bound receipt before requesting VM replacement.</summary>
    public async Task<WorkspaceCheckpointReceipt> UploadCheckpointAsync(GitWorkspaceResult workspace, long assignmentRevision, CancellationToken ct = default,
        string? commandClass = null, string? inputFingerprint = null, WorkspaceResumeSummary? resumeSummary = null)
    {
        var path = LocalWorkspacePath(workspace.WorkspaceId);
        if (workspace.WorkspaceId == Guid.Empty || assignmentRevision < 1 || Path.GetFullPath(workspace.Path) != path)
            throw new ArgumentException("Only the SDK-materialized workspace can be uploaded.");
        if (UsesGit(workspace, assignmentRevision, allowNew: false))
        {
            var author = (_tools as IAgentGitRemote)!.OpenGitRemote(workspace.WorkspaceId, assignmentRevision)!;
            return await PushCheckpointAsync(workspace, assignmentRevision,
                new("chore(wip): save work in progress", author.AuthorName, author.AuthorEmail), ct, commandClass, inputFingerprint, resumeSummary);
        }
        await _checkpointGate.WaitAsync(ct);
        try
        {
            EnsureNoLinks(path);
            var archive = await CreateSnapshotAsync(path, ct);
            var digest = Convert.ToHexStringLower(SHA256.HashData(archive));
            return await SyncCheckpointAsync(workspace,
                new(workspace.WorkspaceId, assignmentRevision, "push", $"workspace:{workspace.WorkspaceId:N}:{digest}", archive)
                { CommandClass = commandClass, InputFingerprint = inputFingerprint, ResumeSummary = resumeSummary }, digest, ct);
        }
        finally { _checkpointGate.Release(); }
    }

    internal static async Task ExtractSnapshotAsync(byte[] archive, string root, CancellationToken ct)
    {
        var limits = ReadWorkspaceLimits();
        if (archive.Length > limits.MaximumArchiveBytes) throw new InvalidDataException("Snapshot transfer is too large.");
        EnsureNoLinks(root); Directory.CreateDirectory(root);
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            var relative = entry.FullName;
            var parts = relative.TrimEnd('/').Split('/');
            if (parts.Any(p => p is "" or "." or ".." || p.Contains(':') || p.Contains('\\') || p.Any(char.IsControl) || p.TrimEnd(' ', '.') != p || p.Equals(".git", StringComparison.OrdinalIgnoreCase)) ||
                relative.Length > 512 || !names.Add(relative.TrimEnd('/')) || names.Count > limits.MaximumFileCount ||
                ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("The source snapshot contains an unsafe path or link.");
            total = checked(total + entry.Length);
            if (total > limits.MaximumExpandedBytes)
                throw new InvalidDataException($"The source snapshot exceeds the configured {limits.MaximumExpandedBytes}-byte content limit.");
            // Old checkpoints can contain timestamp-based bytecode for an earlier edit
            // of the same size. Validate every entry before dropping the generated cache.
            if (parts.SkipLast(1).Any(IsPythonCache)) continue;
            var target = Path.GetFullPath(Path.Combine(root, relative));
            if (!target.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidDataException("Invalid snapshot path.");
            if (relative.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await using var input = entry.Open();
            await input.CopyToAsync(output, ct);
            if (output.Length != entry.Length) throw new InvalidDataException("Snapshot size mismatch.");
        }
    }

    internal static async Task<byte[]> CreateSnapshotAsync(string root, CancellationToken ct)
    {
        var limits = ReadWorkspaceLimits();
        EnsureNoLinks(root);
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            long total = 0; var count = 0;
            foreach (var path in EnumerateSourceFiles(root).Order(StringComparer.Ordinal))
            {
                var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (relative != ".csweet/pipeline.json" && relative.Split('/').Any(p => p.Equals(".git", StringComparison.OrdinalIgnoreCase) || p.Equals(".csweet", StringComparison.OrdinalIgnoreCase) || p.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || p.Equals(".venv", StringComparison.OrdinalIgnoreCase))) continue;
                EnsureNoLinks(path); total = checked(total + new FileInfo(path).Length);
                if (++count > limits.MaximumFileCount || total > limits.MaximumExpandedBytes)
                    throw new InvalidDataException("Source exceeds the configured workspace content limit.");
                var entry = zip.CreateEntry(relative, CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
                await using var input = File.OpenRead(path); await using var stream = entry.Open();
                await input.CopyToAsync(stream, ct);
            }
        }
        if (output.Length > limits.MaximumArchiveBytes)
            throw new InvalidDataException($"The source snapshot exceeds the configured {limits.MaximumArchiveBytes}-byte transfer limit.");
        return output.ToArray();
    }

    private static bool IsPythonCache(string name) =>
        name.Equals("__pycache__", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> EnumerateSourceFiles(string root)
    {
        // The rest of .csweet is runtime-private, including on retained workspaces.
        var declaration = Path.Combine(root, ".csweet", "pipeline.json");
        EnsureNoLinks(declaration);
        if (File.Exists(declaration)) yield return declaration;
        var directories = new Stack<string>(); directories.Push(root);
        while (directories.TryPop(out var directory))
        foreach (var path in Directory.EnumerateFileSystemEntries(directory))
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
            if ((attributes & FileAttributes.Directory) != 0)
            {
                var name = Path.GetFileName(path);
                if (name is not (".git" or ".csweet" or "node_modules" or ".venv") && !IsPythonCache(name)) directories.Push(path);
            }
            else yield return path;
        }
    }

    private static WorkspaceSyncLimits ReadWorkspaceLimits()
    {
        var archive = ReadPositiveLimit(MaximumArchiveBytesVariable);
        var expanded = ReadPositiveLimit(MaximumExpandedBytesVariable);
        var files = ReadPositiveLimit(MaximumFileCountVariable);
        if (expanded < archive)
            throw new InvalidOperationException($"{MaximumExpandedBytesVariable} must be at least {MaximumArchiveBytesVariable}.");
        return new(archive, expanded, files);
    }

    private static int ReadPositiveLimit(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (!int.TryParse(value, out var parsed) || parsed < 1)
            throw new InvalidOperationException($"The platform did not configure the required {name} workspace limit.");
        return parsed;
    }

    private sealed record WorkspaceSyncLimits(int MaximumArchiveBytes, int MaximumExpandedBytes, int MaximumFileCount);

    private static void EnsureNoLinks(string path)
    {
        for (var current = Path.GetFullPath(path); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            try { if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("The workspace path redirects elsewhere."); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}
