using System.Text.RegularExpressions;

namespace CSweet.Agent.SDK;

/// <summary>Offer a short approved brief as selectable text. Only the agent decides
/// which passages go together and whether they suffice as acceptance criteria.</summary>
internal static class AssignmentPassages
{
    public static string[]? ForBrief(string source, IEnumerable<WorkRefinementRole> roles,
        IReadOnlyList<string>? requirements, IEnumerable<string>? retained)
    {
        if (requirements == null || source.Length > 4096 || string.IsNullOrWhiteSpace(source) ||
            !roles.Any(role => role.DeliveryKind == "Artifact")) return null;

        // A supporting page cannot replace a larger brief. Offer the current requirement
        // only when every other entry is accounted for exactly once by retained evidence.
        // Keep this requirement intact, including qualifications about earlier work.
        // The planner can still decompose it when separate assignments are necessary.
        if (retained != null)
        {
            var remaining = requirements.ToHashSet(StringComparer.Ordinal);
            if (remaining.Count < 2 || remaining.Count != requirements.Count) return null;
            foreach (var earlier in retained)
                if (string.IsNullOrWhiteSpace(earlier) || !remaining.Remove(earlier)) return null;
            return remaining.Count == 1 && remaining.Contains(source) ? [source] : null;
        }
        if (requirements is not [var only] || only != source) return null;
        var parts = Regex.Split(source, @"(?<=[.!?。！？])\s+|[\r\n]+", RegexOptions.CultureInvariant)
            .Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
        return parts.Length is > 1 and <= 32 ? parts : null;
    }

    // A passage may locate several outputs. Each assignment can establish only
    // its own contribution. The manager still checks the complete mapping.
    public static string[] ForTargets(string[] selected, string[]? targets, IEnumerable<string> otherTargets)
    {
        if (targets is not { Length: > 0 }) return selected;
        var others = otherTargets.Where(t=>!string.IsNullOrWhiteSpace(t)).ToArray();
        return selected.Select(part => others.Any(path=>part.Contains(path,StringComparison.OrdinalIgnoreCase))
            ? $"Apply the following requirement only to {string.Join(", ",targets)} in this assignment. " + part
            : part).ToArray();
    }

    public static string[] Resolve(string[]? parts, int[] selection)
    {
        if (parts == null || selection.Length == 0 || selection.Length > parts.Length ||
            selection.Distinct().Count() != selection.Length || selection.Any(i => i < 0 || i >= parts.Length))
            throw new AgentModelJsonException("Choose distinct supplied sourceParts indexes or write a description and acceptanceCriteria.");
        return selection.Order().Select(i => parts[i]).ToArray();
    }
}
