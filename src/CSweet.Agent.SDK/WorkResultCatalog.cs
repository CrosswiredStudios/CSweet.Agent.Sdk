using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Only references into the evidence shown to this reviewer can be selected.</summary>
public sealed record WorkResultSelection(string Statement, int[] SourceIndexes, int[] AssignmentIndexes,
    bool? SeparateReview, int[]? ExistingIndexes = null, int[]? ProofIndexes = null, int? DecisionIndex = null);

public sealed class WorkResultCatalog
{
    private readonly WorkOutcomePage inventory;
    private readonly WorkRequiredOutcome[] sources;
    private readonly WorkItem[] existing;
    private readonly WorkOutcomeProof[] proofs;
    private readonly DecisionRecord[] pending;
    public string ReferenceDigest => AgentOperatingStateKey.Create("result-references:v1",new {
        existing = existing.Select(w => new { w.Id,w.PlanningRevision }),
        proofs, decisions = pending.Select(d => new { d.Id,d.Revision }) });

    public WorkResultCatalog(WorkOutcomePage inventory, IEnumerable<WorkItem> currentWork,
        IEnumerable<DecisionRecord>? decisions = null)
    {
        if (!inventory.IsComplete)
            throw new InvalidOperationException("A complete, current inventory is required for proposal review.");
        this.inventory = inventory;
        sources = WorkProposalAdmission.Sources(inventory).OrderBy(o => o.Origin,StringComparer.Ordinal)
            .ThenBy(o => o.Statement,StringComparer.Ordinal).ThenBy(o => o.Key,StringComparer.Ordinal).ToArray();
        existing = currentWork.Where(i => i.ExecutionMode == WorkItemExecutionModes.Executable &&
            i.Status is not ("Cancelled" or "Canceled")).OrderBy(i => i.Id).ToArray();
        proofs = sources.SelectMany(VerifiedProofs).Distinct().ToArray();
        // A coverage policy can already be decided. Only the authorized
        // pending-decision directory supplies selectable waiting references.
        pending = (decisions ?? []).Where(d => d.WorkstreamId == inventory.WorkstreamId &&
            d.Status == DecisionStatuses.Pending && d.SupersededByDecisionId == null)
            .OrderBy(d => d.Id).ToArray();
    }

    // Give the contributor the same approved wording without reviewer-only
    // observations, decision records or proof references.
    public IReadOnlyList<string> ApprovedRequirements => sources.Select(s => s.Statement).ToArray();
    public IReadOnlyList<int> VerifiedRequirementIndexes => sources.Select((source,index) => (source,index))
        .Where(row => VerifiedProofs(row.source).Any()).Select(row => row.index).ToArray();

    /// <summary>Approved context for reviewing responsibility links, where no result or proof can be accepted.</summary>
    public object LinkEvidence => new {
        sources = sources.Select((s,index) => new { index, s.Statement, s.Origin, s.Status, s.Reasons })
    };

    public object Evidence => new {
        sources = sources.Select((s,index) => new { index, s.Statement, s.Origin, s.Status, s.Reasons,
            acceptedProofs = proofs.Select((proof,i) => (proof,i)).Where(p => VerifiedProofs(s).Contains(p.proof))
                .Select(p => new { index = p.i,
                    existingIndexes = existing.Select((item,i)=>(item,i))
                        .Where(pair=>pair.item.Status=="Completed" && s.Coverage?.WorkItemIds?.Contains(pair.item.Id)==true)
                        .Select(pair=>pair.i).ToArray(),
                    criteria = s.Evidence.Where(e => e.AttemptId == p.proof.AttemptId &&
                        e.StageId==p.proof.StageId && e.CandidateDigest==p.proof.CandidateDigest)
                    .Select(e => e.Criterion) }) }),
        pendingDecisions = pending.Select((d,index) => new { index,summary=d.Summary,d.AuthorityRuleKey }),
        existingWork = existing.Select((i,index) => new { index, i.Identifier, i.Title, i.Status, i.Description })
    };

    public WorkProposedResult[] Bind(WorkResultSelection[]? selections, WorkRefinementDraft draft, string acceptedProposalKey)
    {
        if (selections is not {Length: > 0 and <= 1000} || selections.Any(s => s == null ||
            s.SeparateReview == null || s.SourceIndexes == null || s.AssignmentIndexes == null))
            throw new ArgumentException("Explicitly identify the sources, disposition and review boundary for each required result.");
        var keys = draft.Items.Select((_,i) => RefinementPublication.ItemKey(acceptedProposalKey,i)).ToArray();
        var executable = keys.Where((_,i) => draft.Items[i].RoleKey != null).ToHashSet(StringComparer.Ordinal);
        var interpretations = selections.Select(s => new PlanningObligationJudgment(s.Statement,
            Select(sources,s.SourceIndexes).Select(o => o.Key).ToArray())).ToArray();
        var identities = PlanningObligationCatalog.Bind([],interpretations,AgentOperatingStateKey.Create(
            "result-source:v1",new { inventory.WorkstreamId,inventory.Basis.Digest }));
        var results = selections.Select((s,i) => {
            var selected = Select(existing,s.ExistingIndexes ?? []).Select(w => w.Id).ToArray();
            var linked = Select(sources,s.SourceIndexes)
                .Where(source => source.Coverage?.WorkItemIds?.Intersect(selected).Any() == true)
                .SelectMany(VerifiedProofs);
            return new WorkProposedResult(identities[i].Key,identities[i].Statement,
                identities[i].Sources.ToArray(),Select(keys,s.AssignmentIndexes),s.SeparateReview!.Value) {
                ExistingWorkItemIds = selected,
                ReusedProofs = Select(proofs,s.ProofIndexes ?? []).Concat(linked).Distinct().ToArray(),
                AwaitingDecision = s.DecisionIndex is int d ? Select(pending,[d])
                    .Select(record => new WorkOutcomeDecision(record.Id,record.Revision)).Single() : null
            };
        }).ToArray();
        // An additive plan cannot erase verified evidence by omitting completed work.
        // Carry forward the source's own identity and exact proof. Never infer a
        // discharge for a different source, a bare completed item or a pending decision.
        var cited = results.SelectMany(r => r.OutcomeKeys).ToHashSet(StringComparer.Ordinal);
        var retained = sources.Where(source => !cited.Contains(source.Key) && VerifiedProofs(source).Any())
            .Select(source => new WorkProposedResult(source.Key,source.Statement,[source.Key],[],false)
            { ReusedProofs=VerifiedProofs(source).ToArray() });
        results = [.. results, .. retained];
        WorkProposalAdmission.ValidateResults(results,inventory,executable);
        return results;

        static T[] Select<T>(T[] choices,int[] indexes)
        {
            if (indexes.Length > choices.Length || indexes.Distinct().Count() != indexes.Length ||
                indexes.Any(i => i < 0 || i >= choices.Length))
                throw new ArgumentException("Use distinct references from the supplied review evidence.");
            return indexes.Select(i => choices[i]).ToArray();
        }
    }

    // A selected work item already linked to current verified coverage carries
    // the actual observed proof. A completed ticket alone cannot create evidence.
    internal static IEnumerable<WorkOutcomeProof> VerifiedProofs(WorkRequiredOutcome source) =>
        source.Status == "Verified" ? (source.Coverage?.Proofs ?? []).Where(p =>
            source.Evidence.Any(e => e.StageId == p.StageId && e.AttemptId == p.AttemptId &&
                e.CandidateDigest == p.CandidateDigest)) : [];
}
