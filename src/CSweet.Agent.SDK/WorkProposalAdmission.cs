using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Shared structural checks for a reviewed proposal. The host must independently
/// resolve the board, actor, inventory, open decisions and current work in its transaction.</summary>
public static class WorkProposalAdmission
{
    public static string Digest(WorkProposalReview proposal) =>
        AgentOperatingStateKey.Create("proposal-review:v1",proposal);

    public static string ContentDigest(string title, string? description, string kind, string typeKey,
        string? parentKey, IReadOnlyList<string> prerequisiteKeys, WorkItemPlanningSpecification planning) =>
        AgentOperatingStateKey.Create("proposed-content:v1", new
        {
            title, description, kind, typeKey, parentKey, prerequisiteKeys,
            planning = planning with { DependencyItemIds = [] }
        });

    public static void Validate(WorkProposalReview proposal, WorkOutcomePage inventory, WorkOutcomeBasis expected)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentNullException.ThrowIfNull(inventory);
        if (!inventory.IsComplete || inventory.Basis != expected)
            throw new InvalidOperationException("Read the complete current approved basis before reviewing coverage.");
        if (proposal.BoardId == Guid.Empty || proposal.CoordinationSessionId == Guid.Empty ||
            string.IsNullOrWhiteSpace(proposal.ArtifactDigest) || proposal.ArtifactDigest.Length > 160 ||
            proposal.Items is not {Length: > 0 and <= 500} || proposal.Results is not {Length: > 0 and <= 1000})
            throw new ArgumentException("Supply the reviewed board, session, proposal, items and source-linked results.");

        var keys = new HashSet<string>(StringComparer.Ordinal);
        var executable = new HashSet<string>(StringComparer.Ordinal);
        var contents = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in proposal.Items)
        {
            if (item == null || !AgentOperatingStateKey.IsValid(item.Key) || !keys.Add(item.Key) ||
                !AgentOperatingStateKey.IsValid(item.ContentDigest))
                throw new ArgumentException("Each proposed item requires a distinct key and content digest.");
            if (!item.Executable) continue;
            if (!contents.Add(item.ContentDigest))
                throw new ArgumentException("The proposal repeats the same executable assignment.");
            executable.Add(item.Key);
        }

        ValidateResults(proposal.Results, inventory, executable);
    }

    internal static IEnumerable<WorkRequiredOutcome> Sources(WorkOutcomePage inventory) =>
        inventory.Outcomes.Where(o => o.RemovedAt == null && o.FindingId == null && o.Origin != "finding");

    internal static void ValidateResults(WorkProposedResult[] results, WorkOutcomePage inventory, HashSet<string> executable)
    {
        // Findings are observations. They cannot replace a reference to the approved scope.
        var active = Sources(inventory)
            .ToDictionary(o => o.Key, StringComparer.Ordinal);
        var verified = active.ToDictionary(pair => pair.Key,
            pair => WorkResultCatalog.VerifiedProofs(pair.Value).ToHashSet(),StringComparer.Ordinal);
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        var obligations = new HashSet<string>(StringComparer.Ordinal);
        var meanings = new HashSet<string>(StringComparer.Ordinal);
        var uses = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var result in results)
        {
            if (result == null || !AgentOperatingStateKey.IsValid(result.Key) || !obligations.Add(result.Key) ||
                string.IsNullOrWhiteSpace(result.Statement) || result.Statement.Length > 2000 ||
                result.OutcomeKeys is not {Length: > 0 and <= 1000} ||
                result.OutcomeKeys.Distinct(StringComparer.Ordinal).Count() != result.OutcomeKeys.Length ||
                result.OutcomeKeys.Any(k => string.IsNullOrWhiteSpace(k) || !active.ContainsKey(k)))
                throw new ArgumentException("Identify each result once and link it to current approved sources.");
            // A second provisional key, parent or target cannot make an identical
            // interpretation of the same source a second reviewable result.
            if (!meanings.Add(AgentOperatingStateKey.Create("result-meaning:v1", new {
                statement = result.Statement.Trim(), sources = result.OutcomeKeys.Order(StringComparer.Ordinal)
            })))
                throw new ArgumentException($"A repeated result needs a distinct approved purpose or one shared mapping: {result.Statement}");
            referenced.UnionWith(result.OutcomeKeys);
            if (result.ProposalItemKeys is not {Length: <= 500} ||
                result.ProposalItemKeys.Distinct(StringComparer.Ordinal).Count() != result.ProposalItemKeys.Length ||
                result.ProposalItemKeys.Any(k => !executable.Contains(k)) ||
                result.ExistingWorkItemIds is {Length: > 50} || result.ReusedProofs is {Length: > 20})
                throw new ArgumentException("Map the result to distinct executable assignments or current evidence.");
            if (result.ProposalItemKeys.Length == 0 && result.ExistingWorkItemIds is not {Length: > 0} &&
                result.ReusedProofs is not {Length: > 0} && result.AwaitingDecision == null)
                throw new ArgumentException($"No disposition for {result.Statement}");
            if (result.AwaitingDecision != null && (result.AwaitingDecision.DecisionId == Guid.Empty ||
                result.AwaitingDecision.Revision < 1 || result.ProposalItemKeys.Length != 0 ||
                result.ExistingWorkItemIds is {Length: > 0} || result.ReusedProofs is {Length: > 0}))
                throw new ArgumentException("A pending decision cannot simultaneously authorize work or establish proof.");
            foreach (var key in result.ProposalItemKeys)
                Reserve("new/" + key, result);
            foreach (var id in result.ExistingWorkItemIds ?? [])
            {
                if (id == Guid.Empty) throw new ArgumentException("Supply a current work reference.");
                Reserve("existing/" + id, result);
            }
            // A set of observations can cover several sources. When reuse
            // is the sole disposition, check coverage in both directions.
            if (result.ReusedProofs is { Length: > 0 } reused && result.ProposalItemKeys.Length == 0 &&
                result.ExistingWorkItemIds is not { Length: > 0 } &&
                result.OutcomeKeys.Any(key => !verified[key].Overlaps(reused)))
                throw new ArgumentException("Every source covered solely by reuse needs its own current observation.");
            foreach (var proof in result.ReusedProofs ?? [])
            {
                if (proof == null || !result.OutcomeKeys.Any(key => verified[key].Contains(proof)))
                    throw new ArgumentException("Reuse requires current independent evidence for the cited outcome.");
                Reserve("proof/" + proof.AttemptId, result);
            }
        }
        if (!referenced.SetEquals(active.Keys))
            throw new ArgumentException("Review every current obligation, including those missing from the draft.");
        if (executable.Count == 0 || executable.Any(k => !uses.ContainsKey("new/" + k)))
            throw new ArgumentException("Every executable assignment must support a reviewed result.");

        void Reserve(string key, WorkProposedResult result)
        {
            if (uses.TryGetValue(key, out var previous) && (previous || result.SeparateReview))
                throw new ArgumentException($"Separate review requires a distinct assignment for {result.Statement}");
            uses[key] = result.SeparateReview;
        }
    }
}
