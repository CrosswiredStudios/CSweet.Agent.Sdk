using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Accepted revision and stable effect identities, retained before the first board mutation.</summary>
public sealed record RefinementPublication(Guid OwnerId, Guid BoardId, Guid SessionId, string ArtifactDigest,
    string Basis, IReadOnlyList<string> ItemKeys, IReadOnlyList<FindingDisposition> Links,
    IReadOnlyList<RetainedWorkLink> Backlog, CollaborationDocumentReference? Review)
{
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
        if (ReadGroup(item.Planning) is not { } expected) return true;
        if (item.ProposalProvenance is not { } source) return false;
        var members = board.Where(t => t.ProposalProvenance?.CoordinationSessionId == source.CoordinationSessionId &&
            t.ProposalProvenance.ArtifactDigest == source.ArtifactDigest && ReadGroup(t.Planning) == expected).ToArray();
        return Group(members.Select(t => t.ProposalProvenance!.ProposalItemKey)) == expected;
    }

    internal static async Task<RefinementPublication> AcceptAsync(WorkRefinementRequest input, WorkRefinementDraft draft,
        string key, WorkItemProposalProvenance source, Guid owner, AgentRuntimeContext context, CancellationToken ct)
    {
        if (source.CoordinationSessionId == Guid.Empty || string.IsNullOrWhiteSpace(source.ArtifactDigest))
            throw new ArgumentException("Supply the accepted session and proposal digest.");
        var keys = Enumerable.Range(0, draft.Items.Count).Select(i => ItemKey(key, i)).ToArray();
        var basis = AgentOperatingStateKey.Create("accepted-basis", new { input, draft, source, owner });
        var backlog = draft.Register?.Retained.Select((item, index) => (item,index))
            .Where(t => t.item.RoleKey != null)
            .Select(t => new RetainedWorkLink(owner, t.index, "Reconcile the retained proposal against current evidence.",
                draft.Register.Findings.FirstOrDefault(f => f.Kind == "retained" && f.ProposedIndex == t.index)?.Reason
                ?? "Next planning review for this board")).ToArray() ?? [];
        var accepted = await DurableWorkHandoff.GetOrCreateAsync(Key(key), "work.refinement-manifest.v1",
            () => Task.FromResult(new RefinementPublication(owner, input.BoardId, source.CoordinationSessionId,
                source.ArtifactDigest, basis, keys, draft.Register?.Findings ?? [], backlog, input.ReviewDocument)), context, ct);
        if (accepted.Basis != basis || !accepted.ItemKeys.SequenceEqual(keys))
            throw new InvalidOperationException("The accepted plan changed. Preserve its published items and review the remaining difference.");
        return accepted;
    }
}
