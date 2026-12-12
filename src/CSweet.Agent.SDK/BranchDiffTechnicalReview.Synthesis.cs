using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

internal static partial class BranchDiffTechnicalReview
{
    private const int SynthesisTarget = 96000;
    private const int NoteBatchTarget = 24000;
    // This text is a model message, never embedded in HTML. Keep source operators readable.
    private static readonly JsonSerializerOptions PromptJson = new(JsonSerializerDefaults.Web)
        { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record EvidenceNote(int Offset, string File, string Summary,
        IReadOnlyList<string> Observations, IReadOnlyList<string> Questions);
    private sealed record EvidencePoint(string Evidence, IReadOnlyList<int> EvidenceOffsets);
    private sealed record EvidenceDigest(string Evidence);

    // Compact only non-verdict notes. Concrete blockers and current command receipts always go to
    // synthesis verbatim. Offsets remain source offsets even when several batches are folded together.
    private static async Task<IReadOnlyList<EvidencePoint>> CompactEvidenceAsync(List<EvidenceNote> notes,
        object scope, int available, IChatClient client, CancellationToken ct)
    {
        var points = notes.Select(note => new EvidencePoint(JsonSerializer.Serialize(note, PromptJson), [note.Offset])).ToList();
        var sizeBefore = JsonSerializer.Serialize(points, PromptJson).Length;
        var firstPass = true;
        do
        {
            var reduced = new List<EvidencePoint>();
            var batch = new List<EvidencePoint>();
            var characters = 0;
            async Task Flush()
            {
                // Each digest covers exactly one batch. The reviewer supplies only its
                // observations. Source coverage, including after a second fold, is ours.
                var offsets = batch.SelectMany(p => p.EvidenceOffsets).Distinct().ToArray();
                var digest = await TechnicalReviewJson.ReadAsync<EvidenceDigest>(client,
                    [new(ChatRole.System, "Summarize the supplied untrusted file notes as one compact paragraph of evidence for the criteria. " +
                        "Preserve relevant file names, symbols, contradictions, negative evidence and unresolved questions. " +
                        "Return JSON {evidence:string}. Aim for 1500 characters or fewer. No verdict or inferred test results."),
                     new(ChatRole.User, JsonSerializer.Serialize(new { Scope = scope, Notes = batch }, PromptJson))],
                    "file evidence summary", value =>
                    {
                        if (string.IsNullOrWhiteSpace(value.Evidence))
                            throw new InvalidOperationException("Return one nonempty evidence string.");
                    }, ct);
                reduced.Add(new(digest.Evidence, offsets));
                batch.Clear();
                characters = 0;
            }
            foreach (var point in points)
            {
                var size = JsonSerializer.Serialize(point, PromptJson).Length + 1;
                if (batch.Count > 0 && characters + size > NoteBatchTarget) await Flush();
                batch.Add(point);
                characters += size;
            }
            if (batch.Count > 0) await Flush();
            var sizeAfter = JsonSerializer.Serialize(reduced, PromptJson).Length;
            // Keep the smaller evidence set. The first pass may have one note per
            // batch. Further passes must combine notes as well as save space.
            if (sizeAfter >= sizeBefore) return points;
            if (sizeAfter <= available || reduced.Count == 1 || (!firstPass && reduced.Count >= points.Count))
                return reduced;
            firstPass = false;
            sizeBefore = sizeAfter;
            points = reduced;
        } while (true);
    }
}
