using System.Security.Cryptography;
using CSweet.Agent.SDK.Compute;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

public static partial class DeliveryComputeTest
{
    // Each provider input is independently resumable. The segment capacity is a wire
    // constraint on one existing provider operation, never a limit on the source ZIP.
    internal sealed record SourceManifest(int Length, string[] Segments)
    {
        private const int Capacity = PlatformComputeClient.BuildArchivePartCapacity;

        internal static SourceManifest Create(ReadOnlySpan<byte> archive)
        {
            var length = archive.Length;
            var segments = new List<string>();
            while (!archive.IsEmpty)
            {
                var part = archive[..Math.Min(archive.Length, Capacity)];
                segments.Add(Convert.ToHexStringLower(SHA256.HashData(part)));
                archive = archive[part.Length..];
            }
            return new(length, segments.ToArray());
        }

        internal ComputeBuildArchiveReceipt At(string commit, int offset)
        {
            if (offset < 0 || offset >= Length || offset % Capacity != 0 || Segments.Length != 1 + (Length - 1) / Capacity)
                throw new InvalidDataException("The source transfer offset is invalid.");
            return new(commit, Segments[offset / Capacity], Math.Min(Length - offset, Capacity));
        }
    }

    // A fresh callback only needs the outstanding segment. Never concatenate a page from
    // a different candidate, even if it happens to contain the same bytes.
    private static async Task<ReadOnlyMemory<byte>> ReadSegmentAsync(AgentRuntimeContext context,
        ReadWorkDeliveryEvidenceRequest request, string candidate, State state, ComputeBuildArchiveReceipt terms,
        CancellationToken ct)
    {
        var bytes = new byte[terms.Length];
        for (var written = 0; written < bytes.Length;)
        {
            var offset = checked(state.TransferredBytes + written);
            var page = await context.Platform.Work.ReadDeliveryEvidenceAsync(request with { ArchiveOffset = offset }, ct);
            if (page.Candidate.Digest != candidate || page.CommitSha != terms.SourceCommitSha ||
                page.ArchiveSha256 != state.ArchiveHash || page.Archive is not { Length: > 0 } data)
                throw new InvalidDataException("The authorized source changed during transfer.");
            if (page.ArchiveOffset is null && page.ArchiveLength is null && data.Length == state.Manifest!.Length &&
                Convert.ToHexStringLower(SHA256.HashData(data)) == state.ArchiveHash)
                return data.AsMemory(state.TransferredBytes, terms.Length);
            if (page.ArchiveOffset != offset || page.ArchiveLength != state.Manifest!.Length ||
                data.Length > state.Manifest.Length - offset)
                throw new InvalidDataException("The authorized source page is out of sequence.");
            var take = Math.Min(data.Length, bytes.Length - written);
            data.AsSpan(0, take).CopyTo(bytes.AsSpan(written));
            written += take;
        }
        return bytes;
    }

    private static void RequireTransfer(ComputeOperation operation, Guid environment, long generation, Guid? expected)
    {
        if (operation.Id == Guid.Empty || expected.HasValue && expected != operation.Id ||
            operation.EnvironmentId != environment || operation.Generation != checked(generation + 1))
            throw new InvalidDataException("The source transfer does not match its operation, environment or generation.");
    }

    // Only content identifiers cross the command boundary. Read provider-owned files in order,
    // reject links and non-regular inputs and atomically replace any partial legacy upload.
    internal static string AssembleSource(string root, SourceManifest archive, string digest)
    {
        static bool ValidHash(string hash) => hash is { Length: 64 } && hash.All(c => c is >= 'a' and <= 'f' or >= '0' and <= '9');
        if (!root.StartsWith("/var/lib/csweet-compute/work/review-", StringComparison.Ordinal) ||
            root.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '/' or '-')) ||
            root["/var/lib/csweet-compute/work/".Length..].Contains('/') ||
            archive.Length <= 0 || archive.Segments.Length != 1 + (archive.Length - 1) / PlatformComputeClient.BuildArchivePartCapacity ||
            !ValidHash(digest) || !archive.Segments.All(ValidHash))
            throw new InvalidDataException("Expected a verified source archive and its owned workspace.");
        return ($"""
set -eu
/usr/bin/python3 - <<'PY'
import hashlib,os,stat,tempfile
work='/var/lib/csweet-compute/work'
target='{root}'
os.makedirs(target,mode=0o700,exist_ok=True)
if os.path.realpath(target)!=target: raise ValueError('invalid source directory')
digest=hashlib.sha256()
with tempfile.TemporaryDirectory(dir=target) as tmp:
 path=os.path.join(tmp,'source.zip')
 with open(path,'xb') as dest:
  for key in '{string.Join(" ",archive.Segments)}'.split():
   src=os.path.join(work,'browser-'+key,'build.zip')
   if os.path.realpath(src)!=src: raise ValueError('invalid input path')
   with os.fdopen(os.open(src,os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK),'rb') as f:
    if not stat.S_ISREG(os.fstat(f.fileno()).st_mode): raise ValueError('invalid input')
    part=hashlib.sha256()
    while data:=f.read(65536):
     part.update(data)
     digest.update(data)
     dest.write(data)
    if part.hexdigest()!=key: raise ValueError('input segment changed')
  if dest.tell()!={archive.Length} or digest.hexdigest()!='{digest}': raise ValueError('source archive mismatch')
 os.replace(path,os.path.join(target,'source.zip'))
PY
""").Replace("\r\n", "\n");
    }
}
