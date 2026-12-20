using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CSweet.Agent.SDK;

/// <summary>Optional input identity for a broker-retained workspace. Includes dependencies
/// and build outputs that a source-only checkpoint may omit. No files are uploaded.</summary>
public sealed class WorkspaceValidationInputs
{
    private readonly string _root;
    private readonly byte[] _identity;

    private WorkspaceValidationInputs(string root, byte[] identity) => (_root, _identity) = (root, identity);

    /// <summary>Supply a scope that changes with the task, planning revision or stage.</summary>
    public static WorkspaceValidationInputs? Bind(GitWorkspaceResult workspace, long assignmentRevision,
        string scope, string agentVersion, AgentRuntimeContext context)
    {
        if (context.Resources is not { ToolchainFingerprint: { } toolchain } resources ||
            string.IsNullOrWhiteSpace(toolchain) || string.IsNullOrWhiteSpace(scope) ||
            string.IsNullOrWhiteSpace(agentVersion) || assignmentRevision < 1) return null;
        return new(workspace.Path, JsonSerializer.SerializeToUtf8Bytes(new {
            context.BusinessId, context.InstallationId, workspace.WorkItemId, workspace.WorkspaceId,
            workspace.RepositoryId, workspace.BaseCommitSha, assignmentRevision, scope, agentVersion,
            toolchain, resources.MemoryMb
        }));
    }

    /// <summary>Returns null if current inputs cannot be identified within the inventory bounds.
    /// Never reuse a check when either fingerprint is unavailable.</summary>
    public string? Fingerprint()
    {
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(_identity);
            var pending = new Stack<string>();
            pending.Push(_root);
            var buffer = new byte[64 * 1024];
            int entries = 0;
            long bytes = 0;
            while (pending.TryPop(out var directory))
            {
                var paths = new List<string>();
                foreach (var path in Directory.EnumerateFileSystemEntries(directory))
                {
                    if (++entries > 20000) return null;
                    if (directory == Path.Combine(_root, ".csweet") && Path.GetFileName(path) != "pipeline.json") continue;
                    if (Path.GetFileName(path) == ".git") continue;
                    paths.Add(path);
                }
                foreach (var path in paths.Order(StringComparer.Ordinal))
                {
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReparsePoint) != 0) return null;
                    var folder = (attributes & FileAttributes.Directory) != 0;
                    var name = Path.GetRelativePath(_root, path).Replace(Path.DirectorySeparatorChar, '/');
                    if (folder && name == ".csweet") { pending.Push(path); continue; }
                    hash.AppendData(Encoding.UTF8.GetBytes(name));
                    hash.AppendData([0]);
                    if (folder) { hash.AppendData([1]); pending.Push(path); continue; }
                    hash.AppendData([2]);
                    using var input = File.OpenRead(path);
                    var length = input.Length;
                    if (length > 64L * 1024 * 1024 - bytes) return null;
                    bytes += length;
                    hash.AppendData(BitConverter.GetBytes(length));
                    while (length > 0)
                    {
                        int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
                        if (read == 0) return null;
                        hash.AppendData(buffer.AsSpan(0, read));
                        length -= read;
                    }
                    if (input.ReadByte() != -1) return null;
                }
            }
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
