using System.Text.Json;

namespace CSweet.Agent.SDK;

/// <summary>A stage-specific request for advice. A recommendation never grants execution authority.</summary>
public sealed record WorkRetryTarget(Guid StageId, Guid AttemptId, long AssignmentRevision, long PlanningRevision)
{
    public const string Proceed = "proceed";
    public const string Wait = "wait";
    public const string Conditional = "conditional";

    public bool IsValid() => StageId != Guid.Empty && AttemptId != Guid.Empty && AssignmentRevision > 0 && PlanningRevision > 0;

    // Keep discovery scoped to this stage and attempt. Changed evidence gets a distinct consultation.
    public string Prefix() => $"retry-advice:{StageId:N}:{AttemptId:N}:";

    public string Key(string basis) => Prefix() + AgentOperatingStateKey.Create("basis", new { target = this, basis }).Split(':')[^1];

    public static bool SupportsRetry(WorkContributionAnswer? answer) => answer is { Recommendation: Proceed, EvidenceNeeded.Length: 0 } &&
        !string.IsNullOrWhiteSpace(answer.Assessment);

    public static bool SupportsRetry(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object && SupportsRetry(WorkContributions.ReadFields(payload));
}
