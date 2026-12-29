using System.Text.Json;

namespace CSweet.Agent.SDK;

/// <summary>Explicit write boundary in the portable planning constraints. Advisory text never grants writes.</summary>
public sealed record EvidenceWriteScope(IReadOnlyList<string> Targets, IReadOnlyList<Guid> FindingIds)
{
    private const string Prefix = "work.evidence-write-scope.v1 ";
    public string Constraint() => Prefix + JsonSerializer.Serialize(this);

    public static EvidenceWriteScope? Read(IReadOnlyList<string>? constraints)
    {
        var scoped = constraints?.SingleOrDefault(s => s.StartsWith(Prefix,StringComparison.Ordinal));
        if (scoped == null) return null;
        var value = JsonSerializer.Deserialize<EvidenceWriteScope>(scoped[Prefix.Length..]);
        if (value is not { Targets.Count: > 0, FindingIds.Count: > 0 } ||
            value.Targets.Any(path => !ValidTarget(path)) || value.FindingIds.Contains(Guid.Empty))
            throw new ArgumentException("The approved work needs specific edit targets and findings.");
        return value;
    }

    public static bool ValidTarget(string path) => !string.IsNullOrWhiteSpace(path) && path.Length <= 180 &&
        path == path.Trim() && path.IndexOfAny(['\\', ':', '*', '?', ',', '<', '>', '"', '|']) < 0 && !path.Any(char.IsControl) &&
        path.Split('/').All(part => part is not ("" or "." or "..") && !part.Equals(".git",StringComparison.OrdinalIgnoreCase));

    public void VerifyChanges(IEnumerable<string> changed)
    {
        if (changed.Any(path => !ValidTarget(path) || !Targets.Contains(path,StringComparer.Ordinal)))
            throw new InvalidOperationException("This change would write outside the reviewed file list. Keep the original evidence and ask the work owner to reconcile the edits.");
    }

    public bool ConflictsWith(string evidence) =>
        Targets.Any(path => evidence.Contains(path, StringComparison.OrdinalIgnoreCase));
}
