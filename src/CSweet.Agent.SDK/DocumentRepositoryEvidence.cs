using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

internal sealed class DocumentRepositoryEvidence(WorkExecutionAssignment assignment, AgentRuntimeContext context)
{
    private const int PageSize = 12000;
    private int reads;

    public AITool Tool => AIFunctionFactory.Create(ReadAsync, "read_assigned_source",
        "Read a UTF-8 file from a pinned repository input. Supply its listed repository index, exact relative path, and character offset (zero for the first page). Cite the returned commit and path. This tool does not execute code.");

    private async Task<object> ReadAsync(int repositoryIndex, string path, int offset, CancellationToken token)
    {
        var candidate = assignment.Candidate!;
        if (repositoryIndex < 0 || repositoryIndex >= candidate.Repositories.Count || offset < 0 ||
            string.IsNullOrWhiteSpace(path) || path.Length > 512 || path.Contains('\\') || path.Contains(':') ||
            path.Split('/').Any(segment => segment is "" or "." or ".." || segment.Equals(".git", StringComparison.OrdinalIgnoreCase)))
            return new { error = "Select an assigned repository and an exact relative file path." };
        if (Interlocked.Increment(ref reads) > 10)
            return new { error = "The source observation limit for this attempt has been reached." };

        var repository = candidate.Repositories[repositoryIndex];
        try
        {
            var result = await context.Platform.Work.ReadDeliveryEvidenceAsync(
                new(assignment.DeliveryPlanId!.Value, assignment.ExecutionId, repository.RepositoryId), token);
            if (result.Candidate.Digest != candidate.Digest || result.CommitSha != repository.CandidateCommitSha ||
                result.Archive is not { Length: > 0 and <= 104857600 } archive ||
                Convert.ToHexStringLower(SHA256.HashData(archive)) != result.ArchiveSha256)
                return new { error = "The repository snapshot did not match the assigned commit and digest." };

            using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            var entries = zip.Entries.Where(entry => entry.FullName == path).Take(2).ToArray();
            if (entries.Length != 1 || entries[0].Length > 131072 ||
                ((entries[0].ExternalAttributes >> 16) & 0xF000) == 0xA000)
                return new { error = "The assigned snapshot has no unique readable text file at that path." };
            await using var stream = entries[0].Open();
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
            var buffer = new char[131073];
            var length = await reader.ReadBlockAsync(buffer.AsMemory(), token);
            if (length == buffer.Length || buffer.AsSpan(0, length).Contains('\0') || offset > length)
                return new { error = "The file is outside the text or paging limits." };
            var count = Math.Min(PageSize, length - offset);
            if (count > 0 && offset + count < length && char.IsHighSurrogate(buffer[offset + count - 1])) count--;
            return new { repository.RepositoryId, commit = result.CommitSha, path, offset,
                nextOffset = offset + count < length ? offset + count : (int?)null,
                content = new string(buffer, offset, count) };
        }
        catch (PlatformCapabilityException error)
        {
            return new { error = "The assigned repository snapshot could not be read.", code = error.Code.ToString() };
        }
        catch (Exception error) when (error is InvalidDataException or DecoderFallbackException)
        {
            return new { error = "The archived file could not be read as UTF-8 text." };
        }
    }
}
