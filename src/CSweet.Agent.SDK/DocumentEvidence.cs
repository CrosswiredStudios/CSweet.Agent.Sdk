using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

public sealed record DocumentSource(Guid ArtifactId, Guid RevisionId, string Sha256, string Type, string Title, string Content);

/// <summary>The same authorized, exact source material is available to authors and independent reviewers.</summary>
public static class DocumentEvidence
{
    // Highlight differences for judgment, never treat word overlap as proof.
    public static string[] NewTerms(string text, IEnumerable<string> references)
    {
        static IEnumerable<string> Terms(string value) =>
            System.Text.RegularExpressions.Regex.Matches(value, @"[\p{L}\p{M}]+|\p{Nd}+(?:[.,\u00a0\u202f]\p{Nd}+)*",
                System.Text.RegularExpressions.RegexOptions.NonBacktracking)
                .Select(match => match.Value).Where(term => term.Length <= 64 && (term.Length > 1 || char.IsDigit(term[0])));
        return Terms(text).Except(references.SelectMany(Terms), StringComparer.OrdinalIgnoreCase)
            .Take(80).ToArray();
    }

    private const string ReviewedKind = "reviewed-result.v1";

    /// <summary>Carry the manager's interpretation of this contribution, without granting authority or proof.</summary>
    public static WorkExecutionEvidence ReviewedResult(string statement, bool decisionReservedAtReview) =>
        ReviewedResult(statement, decisionReservedAtReview, false);

    /// <summary>Preserve the approved review boundary without exposing another assignment or granting acceptance.</summary>
    public static WorkExecutionEvidence ReviewedResult(string statement, bool decisionReservedAtReview, bool separateReview)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        return new(ReviewedKind, "Reviewed assignment scope, subject to the approved source",
            JsonSerializer.Serialize(new { statement, decisionReservedAtReview, separateReview }), "application/json");
    }

    internal static (JsonElement[] AssignedResults, WorkExecutionEvidence[] Evidence) ReviewInputs(
        WorkExecutionAssignment assignment)
    {
        var evidence = assignment.Evidence ?? [];
        return (evidence.Where(e => e.Kind == ReviewedKind)
                .Select(e => JsonSerializer.Deserialize<JsonElement>(e.Value)).ToArray(),
            evidence.Where(e => e.Kind != ReviewedKind).ToArray());
    }

    internal static string ReviewedScopeGuidance(WorkExecutionAssignment assignment) =>
        assignment.Evidence?.Any(e => e.Kind == ReviewedKind) == true ? """

        Each reviewed-result.v1 (reviewBoundary.results in review) describes one assigned result.
        Compare it to the approved source,
        including limits on what the reader can conclude. Preserve material qualifications even
        when the ticket checklist omits them. A decision reserved at review belongs to its owner.
        Explain a dependency when it limits this result. When separateReview is true, evaluate
        shared requirements only for this assignment's contribution. Other independent outputs
        must be reviewed on their own assignments. Their absence here is expected. Require
        all assigned results, including multiple parts assigned together. Do not infer that
        another contribution is complete or waive an explicit prerequisite.
        The interpretation is planning context only. Verify figures, assumptions and factual
        claims from the approved source. It grants no authority or evidence of a decision.
        """ : "";

    private const string RetainedKind = "retained-result.v1";
    private sealed record Preservation(string Criterion, bool AcceptedRevisionUnchanged);

    /// <summary>Report an independently verified criterion whose accepted revision is still current.</summary>
    public static WorkExecutionEvidence Preserved(string criterion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(criterion);
        return new(RetainedKind,"Earlier result preserved independently in its own accepted document",
            JsonSerializer.Serialize(new Preservation(criterion,true),JsonSerializerOptions.Web),"application/json");
    }

    internal static string[] PreservedCriteria(WorkExecutionAssignment assignment) =>
        (assignment.Evidence ?? []).Where(e=>e.Kind==RetainedKind)
            .Select(e=>JsonSerializer.Deserialize<Preservation>(e.Value,JsonSerializerOptions.Web))
            .Where(p=>p is { AcceptedRevisionUnchanged:true } && !string.IsNullOrWhiteSpace(p.Criterion))
            .Select(p=>p!.Criterion).ToArray();

    internal const string CorrectionGuidance = """
        Prior acceptance does not reveal the contents of earlier work. Preserve separate documents
        by leaving them alone. Unless a combined version is required, cover only the requested new
        result. Do not supply or require historical values absent from the source.
        Distinguish reports of earlier defects from required outcomes. When a criterion describes a
        previous shortcoming, check that the submission resolves it against the approved source.
        Preserve the approved wording for an underspecified topic. Naming a control or feature
        does not establish its individual actions or implementation. A specification can establish
        intended content without proving that a deployed product behaves that way.

        """;

    internal const string PreservationGuidance = """

        Anchor status claims to the exact evidence available for the requested period. Identify
        what is available by its source name and coverage. A historical record cannot establish
        whether a service is currently running. Keep these separate in the report and the review.
        The platform already preserves each retained-result.v1 in its own separately accepted document.
        That preservation requirement is satisfied outside this submission. Write and review only
        the new contribution. Omit sections on those earlier records unless the approved source
        explicitly requires a combined copy. The previous content is not available from an approval.
        Do not infer any omitted values or apply an earlier decision to the new result.
        """;

    // An approved task, its content boundaries and sources govern authorship and review.
    // Staffing recommendations and reconciliation keys do not describe the requested document.
    internal const string PlanScopeGuidance = """

        The plan assigns work. Its wording is not a factual source. planning.termsAddedByPlan
        identifies wording absent from the references. Check its meaning before relying on it.
        Keep the assigned targets, criteria and restrictions. For content, resolve ambiguity
        against the approved source. Do not promote a citation into an endorsement or a named
        topic into a demand for unstated details. When a necessary detail is unknown, state
        the limit of the available information. Omit unsupported assertions even if the plan
        suggested them. A new word alone proves neither an error nor a new requirement.
        """;

    internal static object JudgmentInput(WorkItemPlanningSpecification plan, string? description,
        IReadOnlyList<DocumentSource> sources, string[] preserved)
    {
        if (EvidenceWriteScope.Read(plan.Constraints) is not { } scope) return plan;
        var references = sources.Select(s => s.Content).Concat(preserved).Concat(scope.Targets);
        var termsAddedByPlan = sources.Count == 0 ? null :
            NewTerms(string.Join("\n", plan.AcceptanceCriteria.Concat(plan.Requirements).Append(description)),references);
        return new {
            plan.Requirements, plan.AcceptanceCriteria, termsAddedByPlan, plan.DeliveryKind, plan.Verifications,
            plan.DependencyItemIds, plan.ArtifactPackageDigest, plan.ArchitectureArtifactDigest,
            constraints = plan.Constraints!.Where(c => !c.StartsWith(RefinementPublication.GroupPrefix, StringComparison.Ordinal) &&
                !c.StartsWith(EvidenceWriteScope.Prefix, StringComparison.Ordinal)),
            resources = new { scope.ReadOnly, scope.Targets, scope.Claims }
        };
    }

    public static async Task<IReadOnlyList<DocumentSource>> ReadAsync(WorkItemPlanningSpecification planning,
        AgentRuntimeContext context, CancellationToken ct)
    {
        var result = new List<DocumentSource>();
        var members = planning.ArtifactPackageDigest?.Members ?? [];
        if (members.Count > 32) throw new InvalidOperationException("The source package exceeds the bounded document observation. Its owner must split the evidence package.");
        foreach (var member in members)
        {
            var document = await context.Platform.Artifacts.GetAsync(member.ArtifactId, ct);
            var revision = document.Revisions.SingleOrDefault(r => r.Id == member.AcceptedRevisionId);
            if (revision?.Status != "Accepted" || !Verify(revision.Content, member.Sha256) ||
                !string.Equals(revision.ContentSha256, member.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The exact accepted source revision is unavailable or changed.");
            result.Add(new(document.Id, revision.Id, revision.ContentSha256, document.DocumentType, document.Title, revision.Content));
        }
        return result;
    }

    public static bool Verify(string content, string sha) =>
        string.Equals(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content))), sha, StringComparison.OrdinalIgnoreCase);

    /// <summary>Retain the current verdict and distinct earlier objections for the same document.</summary>
    public static object CurrentFeedback(IReadOnlyList<WorkExecutionOutcomeV1> outcomes)
        => ReviewFeedback(outcomes,null);

    // A coverage reviewer may have praised the same unsupported detail
    // vetoed by independent attribution. Retain the full review for audit,
    // but present only actionable findings when repairing this document.
    internal static object ReviewFeedback(IReadOnlyList<WorkExecutionOutcomeV1> outcomes, Guid? retained)
    {
        var review = outcomes.LastOrDefault(o => o.OutcomeCode is "changes_requested" or "rejected" or "failed");
        if (review != null && Artifact(review.Output) is Guid target)
        {
            var prior = outcomes.TakeWhile(o => !ReferenceEquals(o, review))
                .Where(o => o.OutcomeCode is "changes_requested" or "rejected" && Artifact(o.Output) == target)
                .SelectMany(o => Findings(o.Output)).Except(Findings(review.Output), StringComparer.Ordinal).ToArray();
            if (target == retained && Findings(review.Output).Any() &&
                review.OutcomeCode is "changes_requested" or "rejected")
                return new { output = new { findings=Findings(review.Output).Distinct().ToArray() },
                    priorObjections=prior };
            if (prior.Length > 0)
                return new { review.Summary, review.Diagnostics, review.Output, priorObjections = prior };
        }
        return new { review?.Summary, review?.Diagnostics, review?.Output };

        static Guid? Artifact(JsonElement output) =>
            output.ValueKind == JsonValueKind.Object && output.TryGetProperty("artifactId", out var id) &&
            id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var value) && value != Guid.Empty ? value : null;

        static IEnumerable<string> Findings(JsonElement output) =>
            output.TryGetProperty("findings", out var findings) && findings.ValueKind == JsonValueKind.Array
                ? findings.EnumerateArray().Where(f => f.ValueKind == JsonValueKind.String).Select(f => f.GetString()!)
                : [];
    }
}
