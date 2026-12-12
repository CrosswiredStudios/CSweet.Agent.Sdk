using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

internal static partial class BranchDiffTechnicalReview
{
    private const int SynthesisBudget = 96000;
    private const int NoteBatchBudget = 24000;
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
                        "Return JSON {evidence:string} with at most 1500 characters total. No verdict or inferred test results."),
                     new(ChatRole.User, JsonSerializer.Serialize(new { Scope = scope, Notes = batch }, PromptJson))],
                    "file evidence summary", value =>
                    {
                        if (string.IsNullOrWhiteSpace(value.Evidence) || value.Evidence.Length > 1500)
                            throw new InvalidOperationException("Return one nonempty evidence string of at most 1500 characters.");
                    }, ct, maxOutputTokens: 2048);
                reduced.Add(new(digest.Evidence, offsets));
                batch.Clear();
                characters = 0;
            }
            foreach (var point in points)
            {
                var size = JsonSerializer.Serialize(point, PromptJson).Length + 1;
                if (size > SynthesisBudget) throw new InvalidOperationException("A file evidence note exceeds the review processing budget.");
                if (batch.Count > 0 && characters + size > NoteBatchBudget) await Flush();
                batch.Add(point);
                characters += size;
            }
            if (batch.Count > 0) await Flush();
            var sizeAfter = JsonSerializer.Serialize(reduced, PromptJson).Length;
            if (sizeAfter <= available) return reduced;
            // A single pass can have one large note per batch. Subsequent passes
            // must combine batches. Never discard a finding to fit the budget.
            if (reduced.Count == 1 || (reduced.Count >= points.Count && sizeAfter >= JsonSerializer.Serialize(points, PromptJson).Length))
                throw new InvalidOperationException("No room remains for condensed file evidence alongside the required findings and receipts.");
            points = reduced;
        } while (true);
    }
}
