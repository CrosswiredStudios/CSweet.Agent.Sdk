using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Accepted revision and stable effect identities, retained before the first board mutation.</summary>
public sealed record RefinementPublication(Guid OwnerId, Guid BoardId, Guid SessionId, string ArtifactDigest,
    string Basis, IReadOnlyList<string> ItemKeys, IReadOnlyList<FindingDisposition> Links,
    IReadOnlyList<RetainedWorkLink> Backlog, CollaborationDocumentReference? Review)
{
    public string? ReviewedProposalDigest { get; init; }

    public static string Key(string acceptedProposalKey) =>
        AgentOperatingStateKey.Create("refinement-manifest:v1", new { acceptedProposalKey });

    public static string ItemKey(string acceptedProposalKey, int index) =>
        AgentOperatingStateKey.Create("refinement-proposal-item:v1", new { acceptedProposalKey, index });

    public const string GroupPrefix = "work.refinement-group.v1 ";
    public static string Group(IEnumerable<string> keys) => GroupPrefix +
        AgentOperatingStateKey.Create("members", keys.Order(StringComparer.Ordinal).ToArray());

    public static string? ReadGroup(WorkItemPlanningSpecification? planning) =>
        planning?.Constraints?.SingleOrDefault(c => c.StartsWith(GroupPrefix, StringComparison.Ordinal));

    public static bool Complete(WorkItem item, IReadOnlyList<WorkItem> board)
    {
        var scope = EvidenceWriteScope.Read(item.Planning?.Constraints);
        if (ReadGroup(item.Planning) is not { } expected) return scope?.SharedFindings == null;
        if (item.ProposalProvenance is not { } source) return false;
        var members = board.Where(t => t.ProposalProvenance?.CoordinationSessionId == source.CoordinationSessionId &&
            t.ProposalProvenance.ArtifactDigest == source.ArtifactDigest && ReadGroup(t.Planning) == expected).ToArray();
        var keys = members.Select(t => t.ProposalProvenance!.ProposalItemKey).ToArray();
        if (members.Select(t => t.Id).Distinct().Count() != members.Length ||
            keys.Distinct(StringComparer.Ordinal).Count() != keys.Length || Group(keys) != expected ||
            !members.Any(t => t.Id == item.Id && t.ProposalProvenance == source)) return false;
        return ContributionsIntact(scope, members.Select(t =>
            (EvidenceWriteScope.Read(t.Planning?.Constraints), t.Status == "Cancelled")));
    }

    /// <summary>Check a retained contribution against its reviewed group. Current authority is checked by the host.</summary>
    public static bool ContributionsIntact(EvidenceWriteScope? contribution,
        IEnumerable<(EvidenceWriteScope? Scope, bool Cancelled)> group)
    {
        if (contribution?.SharedFindings is not { } shared) return true;
        var byFinding = group.Where(m => m.Scope != null)
            .SelectMany(m => m.Scope!.FindingIds.Select(id => (id, m.Scope, m.Cancelled)))
            .ToLookup(m => m.id);
        foreach (var id in shared)
        {
            var linked = byFinding[id];
            if (linked.Count() < 2 || linked.Any(m => m.Cancelled ||
                m.Scope!.ResolutionOwnerId != contribution.ResolutionOwnerId ||
                m.Scope.SharedFindings?.Contains(id) != true)) return false;
        }
        return true;
    }

    internal static async Task<RefinementPublication> AcceptAsync(WorkRefinementRequest input, WorkRefinementDraft draft,
        string key, WorkItemProposalProvenance source, Guid owner, AgentRuntimeContext context, CancellationToken ct,
        string[] keys, string? reviewed)
    {
        if (source.CoordinationSessionId == Guid.Empty || string.IsNullOrWhiteSpace(source.ArtifactDigest))
            throw new ArgumentException("Supply the accepted session and proposal digest.");
        string Binding(string? reviewed) => reviewed == null
            ? AgentOperatingStateKey.Create("accepted-basis", new { input, draft, source, owner })
            : AgentOperatingStateKey.Create("accepted-basis", new { input, draft, source, owner, reviewed });
        var basis = Binding(reviewed);
        var backlog = draft.Register?.Retained.Select((item, index) => (item,index))
            .Where(t => t.item.RoleKey != null)
            .Select(t => new RetainedWorkLink(owner, t.index, "Reconcile the retained proposal against current evidence.",
                draft.Register.Findings.FirstOrDefault(f => f.Kind == "retained" && f.ProposedIndex == t.index)?.Reason
                ?? "Next planning review for this board")).ToArray() ?? [];
        Task<RefinementPublication> Retain(string receiptKey) =>
            DurableWorkHandoff.GetOrCreateAsync(receiptKey, "work.refinement-manifest.v1",
            () => Task.FromResult(new RefinementPublication(owner, input.BoardId, source.CoordinationSessionId,
                source.ArtifactDigest, basis, keys, draft.Register?.Findings ?? [], backlog, input.ReviewDocument)
                { ReviewedProposalDigest=reviewed }), context, ct);
        var accepted = await Retain(Key(key));
        // Only a platform-confirmed review can introduce a new mapping.
        // Reconstruct the first binding with that review's digest to rule
        // out changes to the draft, owner, source or assignment identities.
        if (reviewed != null && accepted.Basis != basis && accepted.ItemKeys.SequenceEqual(keys) &&
            accepted.Basis == Binding(accepted.ReviewedProposalDigest))
            accepted = await Retain(AgentOperatingStateKey.Create("refinement-reassessment:v1",new { key, basis }));
        if (accepted.Basis != basis || !accepted.ItemKeys.SequenceEqual(keys))
            throw new InvalidOperationException("The accepted plan changed. Preserve its published items and review the remaining difference.");
        return accepted;
    }
}
