using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

// Only edges inside the original document candidate can be carried to its successor.
// An input absent from that candidate is not authority to fetch another project document.
internal sealed class DocumentRepairGraph
{
    internal static async Task<Dictionary<Guid, string>> ReadDraftsAsync(Guid plan, WorkDeliveryExecutionResponse execution,
        AgentRuntimeContext context, CancellationToken ct)
    {
        var candidate = execution.Candidate!;
        var evidence = await context.Platform.Work.ReadDeliveryEvidenceAsync(new(plan, execution.Id), ct);
        if (evidence.Candidate.Digest != candidate.Digest)
            throw new InvalidOperationException("The rejected release changed before corrective planning.");
        var result = new Dictionary<Guid, string>();
        var budget = 96000 / Math.Max(candidate.Documents.Count, 1);
        foreach (var source in candidate.Documents)
        {
            if (evidence.Documents.Where(d => d.ArtifactId == source.ArtifactId && d.RevisionId == source.RevisionId &&
                d.Sha256 == source.Sha256).ToArray() is not [var draft] ||
                Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(draft.Content))) != source.Sha256)
                throw new InvalidOperationException("Restore the exact rejected document before corrective planning.");
            result.Add(source.ItemId, draft.Content.Length <= budget ? draft.Content :
                draft.Content[..(budget * 3 / 4)] + "\n[Excerpt omitted]\n" + draft.Content[^(budget / 4)..]);
        }
        return result;
    }

    private readonly Dictionary<Guid, Guid[]> inputs;
    public IReadOnlyList<Guid> Order { get; }

    internal DocumentRepairGraph(IEnumerable<Guid> documents, IEnumerable<WorkItem> sources,
        IEnumerable<Guid> selected)
    {
        var members = documents.ToHashSet();
        var available = sources.Where(s => members.Contains(s.Id) && s.Delivery?.DeliveryKind == "Artifact")
            .ToDictionary(s => s.Id);
        inputs = available.ToDictionary(p => p.Key,
            p => p.Value.Delivery!.DependencyItemIds.Where(members.Contains).Distinct().ToArray());
        var changed = selected.ToHashSet();
        if (changed.Any(id => !available.ContainsKey(id)))
            throw new InvalidOperationException("The rejected document is no longer an eligible source.");

        // A consumer must be refreshed even when the finding was assigned to its producer.
        while (true)
        {
            var count = changed.Count;
            foreach (var (id, parents) in inputs)
                if (parents.Any(changed.Contains)) changed.Add(id);
            if (count == changed.Count) break;
        }
        var order = new List<Guid>();
        var done = new HashSet<Guid>();
        var visiting = new HashSet<Guid>();
        void Visit(Guid id)
        {
            if (done.Contains(id)) return;
            if (!visiting.Add(id)) throw new InvalidOperationException("Cyclic document inputs need a planning decision.");
            foreach (var input in inputs[id].Where(changed.Contains)) Visit(input);
            visiting.Remove(id);
            done.Add(id);
            order.Add(id);
        }
        foreach (var id in changed.Order()) Visit(id);
        Order = order;
    }

    public Guid[] Dependencies(Guid source, IReadOnlyDictionary<Guid, Guid> replacements) =>
        [source, .. inputs[source].Select(id => Order.Contains(id)
            ? replacements.TryGetValue(id, out var replacement) && replacement != Guid.Empty && replacement != id
                ? replacement : throw new InvalidOperationException("Create the dependent document after its corrective input.")
            : id)];

    public string Direction(Guid source, IReadOnlyList<Guid> dependencies, string agreement)
    {
        var map = inputs[source].Select((id, index) => $"{id:D} -> {dependencies[index + 1]:D}");
        var lineage = dependencies.Count == 1 ? "" :
            "\nFor each original input use its current reviewed document below. Preserve every unaffected section. " +
            "Use corrected revisions wherever an older document disagrees. Rebuild any integrated text and traceability from these inputs.\n" +
            string.Join("\n", map);
        return $"The original document from {source:D} is rejected history. Correct only the assigned scope. " +
            "Follow the shared resolution where consistent with accepted constraints. " +
            "Report an unresolved conflict instead of inventing authority.\n" + agreement + lineage;
    }
}
