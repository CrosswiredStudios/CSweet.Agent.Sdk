using System.IO.Compression;
using System.Security.Cryptography;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Materializes only broker-authorized immutable snapshots in an isolated local review directory.</summary>
public sealed class DeliveryCandidateWorkspace : IAsyncDisposable
{
    private string? _siteRoot;
    private readonly Dictionary<string, string> _sourceHashes = new(StringComparer.Ordinal);
    public string Path { get; }
    /// <summary>Original broker-verified site archive. Browser runners must test these bytes, including on resume.</summary>
    public ReadOnlyMemory<byte> DeploymentPackage { get; private init; }
    private DeliveryCandidateWorkspace(string path) => Path = path;
    public static async Task<DeliveryCandidateWorkspace> OpenDeploymentAsync(WorkExecutionAssignment assignment,
        AgentRuntimeContext context, CancellationToken ct)
    {
        var data = await context.Platform.Pipelines.DownloadAsync(assignment, ct);
        var workspace = new DeliveryCandidateWorkspace(Directory.CreateTempSubdirectory("csweet-qa-").FullName) { DeploymentPackage = data };
        try
        {
            var root = System.IO.Path.Combine(workspace.Path, "repositories",
                assignment.QualityDeployment!.Deployment.RepositoryId.ToString("N"), "site");
            workspace._siteRoot = root;
            using var zip = new ZipArchive(new MemoryStream(data, false), ZipArchiveMode.Read);
            if (zip.Entries.Count is 0 or > 4096 || zip.Entries.Sum(e => e.Length) > 67108864)
                throw new InvalidDataException("QA site exceeds the browser budget.");
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.Contains('\\') || entry.FullName.Contains(':') ||
                    entry.FullName.Split('/').Any(s => s is "" or "." or ".."))
                    throw new InvalidDataException("Unsafe QA site path.");
                var file = System.IO.Path.Combine(root, entry.FullName);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
                await using (var input = entry.Open())
                await using (var output = File.Open(file, FileMode.CreateNew, FileAccess.Write))
                    await input.CopyToAsync(output, ct);
                workspace._sourceHashes.Add(file, Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(file, ct))));
            }
            if (!File.Exists(System.IO.Path.Combine(root, "index.html"))) throw new InvalidDataException("Missing QA site entry point.");
            return workspace;
        }
        catch { await workspace.DisposeAsync(); throw; }
    }

    public static async Task<DeliveryCandidateWorkspace> MaterializeAsync(WorkExecutionAssignment assignment,
        AgentRuntimeContext context, CancellationToken ct)
    {
        if (assignment.QualityDeployment is not null) return await OpenDeploymentAsync(assignment, context, ct);
        if (assignment.DeliveryPlanId is not { } plan || assignment.Candidate is not { } candidate)
            throw new InvalidOperationException("An exact delivery candidate is required.");
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "csweet-delivery-reviews", assignment.AttemptId.ToString("N"), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); var workspace = new DeliveryCandidateWorkspace(root);
        try
        {
            foreach (var repository in candidate.Repositories)
            {
                var evidence = await context.Platform.Work.ReadDeliveryEvidenceAsync(new(plan, assignment.ExecutionId, repository.RepositoryId), ct);
                if (evidence.Candidate.Digest != candidate.Digest || evidence.CommitSha != repository.CandidateCommitSha || evidence.Archive is not { Length: > 0 and <= 104857600 } archive ||
                    Convert.ToHexStringLower(SHA256.HashData(archive)) != evidence.ArchiveSha256)
                    throw new InvalidOperationException("The broker snapshot does not match the exact candidate archive and commit.");
                var repositoryRoot = System.IO.Path.Combine(root, "repositories", repository.RepositoryId.ToString("N"));
                Directory.CreateDirectory(repositoryRoot);
                using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
                if (zip.Entries.Count > 50000 || zip.Entries.Sum(x => x.Length) > 536870912)
                    throw new InvalidDataException("The candidate snapshot exceeds the bounded review limit.");
                var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
                foreach (var entry in zip.Entries)
                {
                    ct.ThrowIfCancellationRequested(); var name = entry.FullName.Replace('\\', '/');
                    if (name.StartsWith('/') || name.Split('/').Any(x => x is "." or ".." or ".git") || name.Contains(':') ||
                        ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) throw new InvalidDataException("The candidate archive contains an unsafe path or symbolic link.");
                    var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(repositoryRoot, name));
                    if (!file.StartsWith(repositoryRoot + System.IO.Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                        throw new InvalidDataException("The candidate archive escapes its assigned directory.");
                    if (name.EndsWith('/')) { Directory.CreateDirectory(file); continue; }
                    if (!seen.Add(file)) throw new InvalidDataException("The candidate archive contains duplicate paths.");
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
                    await using (var source = entry.Open()) await using (var output = File.Create(file)) await source.CopyToAsync(output, ct);
                    await using var extracted = File.OpenRead(file);
                    workspace._sourceHashes.Add(file, Convert.ToHexStringLower(await SHA256.HashDataAsync(extracted, ct)));
                }
            }
            var documentEvidence = await context.Platform.Work.ReadDeliveryEvidenceAsync(new(plan, assignment.ExecutionId), ct);
            if (documentEvidence.Candidate.Digest != candidate.Digest) throw new InvalidOperationException("The document candidate changed.");
            foreach (var document in documentEvidence.Documents)
            {
                if (!candidate.Documents.Any(x => x.ArtifactId == document.ArtifactId && x.RevisionId == document.RevisionId && x.Sha256 == document.Sha256) ||
                    Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(document.Content))) != document.Sha256)
                    throw new InvalidOperationException("The delivered candidate document identity changed.");
                var file = System.IO.Path.Combine(root, "documents", document.RevisionId.ToString("N") + ".md");
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!); await File.WriteAllTextAsync(file, document.Content, ct);
                workspace._sourceHashes.Add(file, document.Sha256);
            }
            return workspace;
        }
        catch { await workspace.DisposeAsync(); throw; }
    }
    public async Task VerifySourceUnchangedAsync(CancellationToken ct)
    {
        if (_siteRoot is { } site)
        {
            var pending = new Stack<string>();
            pending.Push(site);
            while (pending.TryPop(out var path))
            {
                var attributes = File.GetAttributes(path);
                if (attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException("Links are forbidden in the QA site.");
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    foreach (var entry in Directory.EnumerateFileSystemEntries(path)) pending.Push(entry);
                }
                else if (!_sourceHashes.ContainsKey(path)) throw new InvalidOperationException("QA added files to the tested site.");
            }
        }
        foreach (var source in _sourceHashes)
        {
            if (!File.Exists(source.Key))
                throw new InvalidOperationException("The reviewer modified candidate source; no validation result may be accepted.");
            await using var stream = File.OpenRead(source.Key);
            if (Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct)) != source.Value)
                throw new InvalidOperationException("The reviewer modified candidate source; no validation result may be accepted.");
        }
    }

    // Keep the manifest in memory. Open a file only when its turn in the inspection arrives.
    internal IReadOnlyList<AggregateSourceReview.Input> ReviewInputs() =>
        _sourceHashes.Select(entry => new AggregateSourceReview.Input(
            System.IO.Path.GetRelativePath(Path, entry.Key).Replace('\\', '/'), entry.Value,
            new FileInfo(entry.Key).Length, ct => OpenText(entry.Key, ct)))
            .OrderBy(input => input.Path, StringComparer.Ordinal).ToArray();

    private static TextReader? OpenText(string path, CancellationToken ct)
    {
        // Preserve the original binary rule, including a NUL near the end of a large file.
        using var scan = File.OpenRead(path);
        Span<byte> buffer = stackalloc byte[8192];
        int read;
        while ((read = scan.Read(buffer)) != 0)
        {
            ct.ThrowIfCancellationRequested();
            if (buffer[..read].Contains((byte)0)) return null;
        }
        return new StreamReader(path, new System.Text.UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
    }

    public async Task<IReadOnlyList<DeliveryReviewSourceFile>> ReadSourceForReviewAsync(CancellationToken ct)
    {
        var files = new List<DeliveryReviewSourceFile>();
        foreach (var entry in ReviewInputs())
        {
            ct.ThrowIfCancellationRequested();
            using var reader = entry.Open(ct);
            files.Add(new(entry.Path, entry.Sha256, entry.Bytes, reader is null ? null : await reader.ReadToEndAsync(ct)));
        }
        return files;
    }
    public ValueTask DisposeAsync()
    {
        // Path is generated by this class, never taken from an agent or repository.
        if (Directory.Exists(Path)) Directory.Delete(Path, true);
        return ValueTask.CompletedTask;
    }
}
public sealed record DeliveryReviewSourceFile(string Path, string Sha256, long Bytes, string? Content);
