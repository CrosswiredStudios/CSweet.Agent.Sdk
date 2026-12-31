using System.Security.Cryptography;
using System.Text;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Bind a pending criterion to the responsible work without making a future decision a prerequisite
/// for documenting the question. The issue continues to own authority, source and required evidence.</summary>
public static class WorkObligation
{
    /// <summary>Each exact failed check with a separate current planning obligation must be accounted for
    /// before resuming independent review. An ambiguous or incomplete set must never be applied piecemeal.</summary>
    public static bool IsCompleteCorrection(IReadOnlyList<ReviewCriterionOwner> proposed, IReadOnlyList<ReviewCriterionOwner> linked) =>
        proposed.Count > 0 && proposed.Count == linked.Count &&
        linked.DistinctBy(o => o.CriterionIndex).Count() == linked.Count &&
        linked.DistinctBy(o => o.IssueId).Count() == linked.Count &&
        linked.ToHashSet().SetEquals(proposed);

    public static bool IsPlanningFollowUp(string? key) => key?.StartsWith("planning-check:", StringComparison.Ordinal) == true;

    public static WorkIssueLink Link(Guid item, string criterion)
    {
        if (item == Guid.Empty) throw new ArgumentException("A work item is required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(criterion);
        return new("WorkItem", item, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(criterion))));
    }

    public static bool Matches(IEnumerable<WorkIssueLink> links, Guid item, string criterion, string detail)
    {
        var candidates = links.Where(l => l.Kind == "WorkItem" && l.Id == item).ToArray();
        // Earlier producers persisted an unqualified link and the criterion on its own line.
        if (!candidates.Any(l => l.Digest != null))
            return candidates.Length > 0 && detail.Replace("\r\n","\n").StartsWith(
                $"Evidence to collect: {criterion.Replace("\r\n","\n")}\n\n", StringComparison.Ordinal);
        return candidates.Contains(Link(item,criterion)) && detail.Contains(criterion, StringComparison.Ordinal);
    }
}
