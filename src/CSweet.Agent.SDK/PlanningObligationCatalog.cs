namespace CSweet.Agent.SDK;

public sealed record PlanningObligationIdentity(string Key, string Statement, IReadOnlyList<string> Sources)
{
    public bool IsCurrent { get; init; } = true;
}
public sealed record PlanningObligationJudgment(string Statement, IReadOnlyList<string> Sources, int? ExistingIndex = null);

/// <summary>Models judge equivalence; code preserves identity and validates selections. No text-similarity approval.</summary>
public static class PlanningObligationCatalog
{
    public static IReadOnlyList<PlanningObligationIdentity> Bind(IReadOnlyList<PlanningObligationIdentity> existing,
        IReadOnlyList<PlanningObligationJudgment> judgments, string identityNamespace, bool changedApprovedBasis = false)
    {
        var selected = judgments.Where(j => j.ExistingIndex.HasValue).Select(j => j.ExistingIndex!.Value).ToArray();
        if (selected.Any(i => i < 0 || i >= existing.Count) || selected.Distinct().Count() != selected.Length)
            throw new ArgumentException("Select each retained obligation at most once using its supplied reference.");
        if (!changedApprovedBasis && !Enumerable.Range(0, existing.Count).Where(i => existing[i].IsCurrent).All(selected.Contains))
            throw new ArgumentException("An unchanged accepted basis must account for every retained obligation; rewording cannot replace or discard one.");
        if (judgments.Any(j => string.IsNullOrWhiteSpace(j.Statement) || j.Sources is not { Count: > 0 } ||
            j.Sources.Any(string.IsNullOrWhiteSpace)))
            throw new ArgumentException("An obligation requires grounded meaning and approved sources.");
        var reserved = existing.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        if (reserved.Count != existing.Count || reserved.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Retained obligations require distinct keys.");

        // Preserve v1 keys on reload. Allocate new ordinals in source order even when two planners
        // enumerate the same basis differently. Return decisions in the caller's original order.
        var result = new PlanningObligationIdentity[judgments.Count];
        var next = existing.Count;
        foreach (var (judgment, position) in judgments.Select((j, i) => (j, i))
            .OrderBy(x => System.Text.Json.JsonSerializer.Serialize(x.j.Sources.Order(StringComparer.Ordinal)), StringComparer.Ordinal)
            .ThenBy(x => x.j.Statement, StringComparer.Ordinal))
        {
            if (judgment.ExistingIndex is int index)
                result[position] = existing[index] with { Sources = judgment.Sources, IsCurrent = true };
            else
            {
                string key;
                do { key = AgentOperatingStateKey.Create("obligation:v1", new { identityNamespace, ordinal = next++ }); }
                while (!reserved.Add(key));
                result[position] = new(key, judgment.Statement, judgment.Sources);
            }
        }
        return result;
    }
}
