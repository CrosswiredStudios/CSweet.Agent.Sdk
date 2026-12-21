using System.Security.Cryptography;
using System.Text;

namespace CSweet.Agent.SDK;

// References are derived from the authorized files. The marker alone never permits omission.
// Offsets and lengths use the same UTF-16 units as the inspection part keys.
internal sealed record SharedObservation(int Offset, int Length, string SourcePath, int SourceOffset, string Sha256)
{
    public static IReadOnlyList<AggregateSourceReview.Input> Consolidate(
        IReadOnlyList<AggregateSourceReview.Input> inputs, CancellationToken ct)
    {
        var originals = new Dictionary<(string, int), (string Path, int Offset)>();
        var result = inputs.ToArray();
        var buffer = new char[8192];
        var encoded = new byte[Encoding.UTF8.GetMaxByteCount(buffer.Length)];
        for (var i = 0; i < result.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var file = result[i];
            if (!file.Path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) continue;
            using var reader = file.Open(ct);
            if (reader is null || Measure(reader, buffer, encoded, ct) is not { } block) continue;
            var key = (block.Sha256, block.Length);
            if (originals.TryAdd(key, (file.Path, block.Offset))) continue;
            var first = originals[key];
            result[i] = file with { Shared = new(block.Offset, block.Length, first.Path, first.Offset, block.Sha256) };
        }
        return result;
    }

    // Keep enough lookahead for either marker, even inside a long single-line capture.
    // Ambiguous markup and text with decoding errors go through ordinary full review.
    private static (int Offset, int Length, string Sha256)? Measure(TextReader reader, char[] buffer,
        byte[] encoded, CancellationToken ct)
    {
        const string begin = BrowserScenarios.RecordBegin, end = BrowserScenarios.RecordEnd;
        var lookahead = Math.Max(begin.Length, end.Length) - 1;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int start = -1, finish = -1, offset = 0, carry = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var count = carry + reader.ReadBlock(buffer, carry, buffer.Length - carry);
            var text = buffer.AsSpan(0, count);
            var last = count < buffer.Length;
            var take = last ? count : count - lookahead;
            if (!last && char.IsHighSurrogate(text[take - 1])) take--;
            if (text.Contains('\ufffd')) return null;
            for (var index = 0; index < take; index++)
            {
                if (text[index] != '<') continue;
                if (text[index..].StartsWith(begin, StringComparison.Ordinal))
                {
                    if (start >= 0) return null;
                    start = offset + index;
                }
                else if (text[index..].StartsWith(end, StringComparison.Ordinal))
                {
                    if (start < 0 || finish >= 0) return null;
                    finish = offset + index + end.Length;
                }
            }
            if (start >= 0)
            {
                var from = Math.Max(0, start - offset);
                var to = finish < 0 ? take : Math.Min(take, finish - offset);
                if (to > from)
                    hash.AppendData(encoded, 0, Encoding.UTF8.GetBytes(text[from..to], encoded));
            }
            if (last) break;
            carry = count - take;
            text[take..].CopyTo(buffer);
            offset += take;
        }
        return finish < 0 ? null : (start, finish - start, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
}
