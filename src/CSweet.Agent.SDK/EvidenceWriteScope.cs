using System.Text.Json;

namespace CSweet.Agent.SDK;

public enum ResourceAccess { Read, Propose, Write, Verify }

/// <summary>Identity is scoped to the authorized organization. The provider, not a model, supplies the binding.</summary>
public sealed record WorkResourceClaim(string Kind, Guid ResourceId, string Slot, ResourceAccess Access,
    string? IntegrationTarget = null, Guid? PriorRevisionId = null)
{
    public bool Valid => ResourceId != Guid.Empty && Enum.IsDefined(Access) && Kind switch
    {
        "file" => EvidenceWriteScope.ValidTarget(Slot) && EvidenceWriteScope.ValidTarget(IntegrationTarget!) && PriorRevisionId == null,
        "document" => Guid.TryParseExact(Slot, "D", out var id) && id != Guid.Empty && PriorRevisionId.HasValue && PriorRevisionId != Guid.Empty && IntegrationTarget == null,
        "output" => EvidenceWriteScope.ValidTarget(Slot) && IntegrationTarget == null && PriorRevisionId == null,
        _ => false
    };

    public bool CompetesWith(WorkResourceClaim other) =>
        Access == ResourceAccess.Write && other.Access == ResourceAccess.Write && Kind == other.Kind &&
        ResourceId == other.ResourceId && IntegrationTarget == other.IntegrationTarget &&
        string.Equals(Slot, other.Slot, Kind == "file" ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}

/// <summary>Explicit write boundary in the portable planning constraints. Advisory text never grants writes.</summary>
public sealed record EvidenceWriteScope(IReadOnlyList<string> Targets, IReadOnlyList<Guid> FindingIds)
{
    public IReadOnlyList<WorkResourceClaim> Claims { get; init; } = [];
    // Omit extensions on legacy records to preserve accepted proposal and checkpoint digests.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReadOnly { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Guid>? SharedFindings { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ResolutionOwnerId { get; init; }
    public const string Prefix = "work.evidence-write-scope.v1 ";
    public string Constraint() => Prefix + JsonSerializer.Serialize(this);

    public static EvidenceWriteScope? Read(IReadOnlyList<string>? constraints)
    {
        var scoped = constraints?.SingleOrDefault(s => s.StartsWith(Prefix,StringComparison.Ordinal));
        if (scoped == null) return null;
        var value = JsonSerializer.Deserialize<EvidenceWriteScope>(scoped[Prefix.Length..]);
        if (value == null) throw new ArgumentException("The approved work needs resource claims.");
        value.Validate();
        return value;
    }

    internal void Validate()
    {
        if (Targets == null || FindingIds == null || Claims == null ||
            Claims.Any(c => c == null || !c.Valid) ||
            (ReadOnly ? Targets.Count != 0 || Claims.Any(c => c.Access == ResourceAccess.Write)
                      : Targets.Count + Claims.Count == 0) ||
            (SharedFindings == null) != (ResolutionOwnerId == null) ||
            SharedFindings is { } shared && (ResolutionOwnerId == Guid.Empty ||
                shared.Count == 0 || shared.Distinct().Count() != shared.Count ||
                shared.Except(FindingIds).Any()) ||
            Targets.Any(path => !ValidTarget(path)) || FindingIds.Contains(Guid.Empty) ||
            FindingIds.Distinct().Count() != FindingIds.Count ||
            Targets.Distinct(StringComparer.OrdinalIgnoreCase).Count() != Targets.Count)
            throw new ArgumentException("The approved work needs specific, unambiguous resource claims.");
    }

    public static bool ValidTarget(string path) => !string.IsNullOrWhiteSpace(path) && path.Length <= 180 &&
        path == path.Trim() && path.IsNormalized() && path.IndexOfAny(['\\', ':', '*', '?', ',', '<', '>', '"', '|', '~']) < 0 &&
        !path.Any(char.IsControl) && path.Split('/').All(part => part.Length > 0 && part == part.Trim() &&
        !part.EndsWith('.') && !part.Equals(".git",StringComparison.OrdinalIgnoreCase) &&
        !System.Text.RegularExpressions.Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant));

    public void VerifyChanges(IEnumerable<string> changed) => VerifyChanges(changed, null, null);

    public void VerifyChanges(IEnumerable<string> changed, Guid? repositoryId, string? integrationTarget)
    {
        var allowed = Targets.Concat(Claims.Where(c => c is { Kind: "file", Access: ResourceAccess.Write } &&
            c.ResourceId == repositoryId && c.IntegrationTarget == integrationTarget).Select(c => c.Slot)).ToHashSet(StringComparer.Ordinal);
        if (changed.Any(path => !ValidTarget(path) || !allowed.Contains(path)))
            throw new InvalidOperationException("This change would write outside the reviewed file list. Keep the original evidence and ask the work owner to reconcile the edits.");
    }

    // Historical unbound paths are conservative within their board. Explicit claims can span boards.
    public bool ConflictsWith(EvidenceWriteScope other, bool sameBoard = true) =>
        Claims.Any(left => other.Claims.Any(left.CompetesWith)) ||
        sameBoard && (Targets.Intersect(other.Paths(), StringComparer.OrdinalIgnoreCase).Any() ||
                      other.Targets.Intersect(Paths(), StringComparer.OrdinalIgnoreCase).Any());

    private IEnumerable<string> Paths() => Targets.Concat(Claims.Where(c => c is { Kind: "file", Access: ResourceAccess.Write }).Select(c => c.Slot));

    public bool ConflictsWith(string evidence) => evidence.StartsWith(Prefix, StringComparison.Ordinal) &&
        Read([evidence]) is { } scope && ConflictsWith(scope);
}
