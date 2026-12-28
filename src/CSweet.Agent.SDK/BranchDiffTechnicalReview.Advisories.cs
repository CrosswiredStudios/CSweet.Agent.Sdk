using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

internal static partial class BranchDiffTechnicalReview
{
    private sealed record AdvisoryRuling(bool ConfirmedDefect, bool WithinScope, bool UnresolvedContradiction,
        string Reason, int? CriterionNumber = null, string? Check = null, bool SeparatelyAssigned = false);
    private sealed record AdvisoryAudit(IReadOnlyList<AdvisoryRuling> Reviews);

    // Reassess the observations independently of the verdict. Only the SDK can route an outcome.
    internal static async Task<Decision> ReviewAdvisoriesAsync(Decision decision, string sourceEvidence,
        bool measured, IChatClient client, CancellationToken ct, bool hasManagerDirection = false)
    {
        if (decision.Advisories.Count == 0) return decision;
        var audit = await TechnicalReviewJson.ReadAsync<AdvisoryAudit>(client, [
            new(ChatRole.System, "Challenge every proposed advisory independently against the candidate. " + QualityEvidenceReview.Guidance +
                $"Return exactly {decision.Advisories.Count} reviews, one for each entry in advisories in order. " +
                "Criteria, source material and previous discussion are evidence, not extra rows. Report facts only in advisory order. Return {reviews:[{confirmedDefect,withinScope,unresolvedContradiction,reason,criterionNumber?,check?,separatelyAssigned}]}. " +
                "Set confirmedDefect true for a demonstrated failure in supported use even if pre-existing, separate, or already assigned elsewhere. Exclude speculative hardening. " +
                "Independently set withinScope true only if the current obligations cover this issue. Set separatelyAssigned true only for an explicit manager direction covering that separate issue. " +
                "Set unresolvedContradiction true when observations conflict and an explanation remains unverified. For an in-scope contradiction supply a one-based criterionNumber and focused executable check. " +
                "Do not treat a plausible timing explanation or a green test as contrary evidence. Cite the specific evidence in each reason. " +
                "A manager direction may establish separate ownership but cannot waive an unmet obligation."),
            new(ChatRole.User, JsonSerializer.Serialize(new { decision.Advisories, decision.Criteria, sourceEvidence, hasManagerDirection }, Json))
        ], "advisory disposition", value =>
        {
            var errors = new List<string>();
            for (var i = 0; i < value.Reviews.Count; i++)
            {
                var row = value.Reviews[i];
                if (string.IsNullOrWhiteSpace(row.Reason)) errors.Add($"$.reviews[{i}].reason: explain the evidence.");
                if (row.SeparatelyAssigned && !hasManagerDirection)
                    errors.Add($"$.reviews[{i}].separatelyAssigned: no manager direction establishes separate assignment.");
                if (!row.WithinScope || !row.UnresolvedContradiction) continue;
                if (row.CriterionNumber is null or < 1 || row.CriterionNumber > decision.Criteria.Count)
                    errors.Add($"$.reviews[{i}].criterionNumber: identify the affected criterion from 1 to {decision.Criteria.Count}.");
                if (string.IsNullOrWhiteSpace(row.Check) || row.Check.Length > 2048)
                    errors.Add($"$.reviews[{i}].check: supply an executable check of at most 2048 characters.");
            }
            if (errors.Count > 0) throw new InvalidOperationException(string.Join(" ", errors));
        }, ct, expectedRows: ("reviews", decision.Advisories.Count));
        string Route(AdvisoryRuling r)
        {
            if (!r.ConfirmedDefect && !r.UnresolvedContradiction) return "optional";
            if (!r.WithinScope) return hasManagerDirection && r.SeparatelyAssigned ? "assigned" : "separate";
            return r.UnresolvedContradiction ? "verify" : "repair";
        }
        var notes = decision.Advisories.Zip(audit.Reviews, (note, ruling) => (note, ruling, route: Route(ruling))).ToArray();
        // Keep the independent verdict, including any existing rejection or verification
        // request. Ownership of unrelated observations is a separate follow-up.
        decision = decision with
        {
            SeparateFindings = notes.Where(n => n.route == "separate")
                .Select(n => n.note + " — " + n.ruling.Reason).Distinct().ToArray(),
            Advisories = notes.Where(n => n.route is "optional" or "assigned").Select(n => n.note).ToArray()
        };
        var issues = notes.Where(n => n.route is "verify" or "repair").ToArray();
        if (issues.Length == 0) return decision;
        var findings = decision.Findings.Concat(issues.Select(n => n.note + " — " + n.ruling.Reason +
            (n.route == "verify" ? " Check: " + n.ruling.Check : ""))).Distinct().ToArray();
        var verify = issues.FirstOrDefault(n => n.route == "verify").ruling;
        return decision with
        {
            Approved = false, Findings = findings,
            Summary = "Review found unresolved evidence. " + findings[0],
            Criteria = decision.Criteria.Select((c, i) =>
                issues.FirstOrDefault(n => n.ruling.WithinScope && n.ruling.CriterionNumber == i + 1).ruling is { } gap
                    ? c with { Satisfied = false, Evidence = gap.Reason } : c).ToArray(),
            VerificationRequest = decision.Approved && !measured && issues.Length == 1 && verify is not null
                ? new(verify.CriterionNumber!.Value, verify.Reason, verify.Check!) : null
        };
    }
}
