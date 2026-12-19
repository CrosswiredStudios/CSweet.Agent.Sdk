namespace CSweet.Agent.SDK;

public static class HiringAutonomyCapabilities
{
    public const string Read = CapabilityNames.Platform.HiringPolicyRead;
    public const string CaptureDecision = CapabilityNames.Platform.HiringPolicyCaptureDecision;
    public const string SelectCandidate = CapabilityNames.Platform.HiringCandidateSelect;
    public const string Submit = CapabilityNames.Platform.HiringDelegationSubmit;
}
public enum HiringSelectionMode { RecommendCandidates, ChooseCandidates, Automatic }
public enum AutomaticHiringLevel { ApprovedPackages, WithinLimits, BroadDelegation, MinimalRisk, LowRisk, MediumRisk, HighRisk }

/// <summary>Headquarters assesses the actual access. Unclassified access always requires review.</summary>
public enum AgentAccessRisk { Unclassified, Minimal, Low, Medium, High }
public sealed record AgentAccessAssessment(AgentAccessRisk Risk, string Reason);

/// <summary>Owner-facing consent text shared with the platform that verifies the answered decision.</summary>
public sealed record HiringRiskChoice(string Id, string Label, string Description, AutomaticHiringLevel Level)
{
    public const string Prompt = "What level of security risk can I approve when hiring automatically?";
    public static IReadOnlyList<HiringRiskChoice> Options { get; } = Array.AsReadOnly<HiringRiskChoice>([
        new("minimal", "Minimal risk only", "I can install agents and grant basic access to assigned work and internal conversations.", AutomaticHiringLevel.MinimalRisk),
        new("low", "Up to low risk", "I can also install agents and grant access to create internal content and manage project work.", AutomaticHiringLevel.LowRisk),
        new("medium", "Up to medium risk", "I can also install agents and grant project repository access, isolated code execution and public internet access.", AutomaticHiringLevel.MediumRisk),
        new("high", "Up to high risk", "I can also install agents and grant sensitive access, including financial data or infrastructure administration. Separate mandatory approvals still apply.", AutomaticHiringLevel.HighRisk)
    ]);
    public static AgentAccessRisk? Ceiling(AutomaticHiringLevel level) => level switch
    {
        AutomaticHiringLevel.MinimalRisk => AgentAccessRisk.Minimal,
        AutomaticHiringLevel.LowRisk => AgentAccessRisk.Low,
        AutomaticHiringLevel.MediumRisk => AgentAccessRisk.Medium,
        AutomaticHiringLevel.HighRisk => AgentAccessRisk.High,
        _ => null
    };
}
public enum HiringPublisherPreference { PreferFirstParty, FirstPartyOnly, BestFit }

/// <summary>Owner-controlled hiring authority; conversation memory cannot grant authority.</summary>
public sealed record HiringPolicySettings(
    HiringSelectionMode Mode = HiringSelectionMode.RecommendCandidates,
    AutomaticHiringLevel AutomaticLevel = AutomaticHiringLevel.ApprovedPackages,
    HiringPublisherPreference Publishers = HiringPublisherPreference.PreferFirstParty,
    decimal? MaximumHireCost = null,
    decimal? MaximumTotalCost = null,
    string? Currency = null,
    IReadOnlyList<string>? AllowedCapabilities = null,
    IReadOnlyList<string>? AllowedNetworkAccess = null);
public sealed record HiringPolicyResponse(Guid InstallationId, long Revision, HiringPolicySettings Settings,
    bool SetupComplete, Guid? OwnerId = null, Guid? SourceDecisionId = null, string? Rationale = null, string SetupStage = "mode");
public sealed record CaptureHiringPolicyDecisionRequest(Guid DecisionId, long ExpectedRevision, Guid? AnswerTurnId = null);
public sealed record SelectHiringCandidateRequest(Guid RecommendationId)
{
    public HiringCandidateDecision? Decision { get; init; }
}

/// <summary>The host revalidates the evidence and binds the selected catalog reference under the hiring lock.</summary>
public sealed record HiringCandidateDecision(string Evidence, string CandidateReference, string Rationale,
    string? Question = null, string? AlternativeReference = null, string? AlternativeCondition = null);

public sealed record HiringCandidateBrief(string Evidence, string Title, string Objective, string? ProjectGoal,
    string? RolePurpose, IReadOnlyList<string> Constraints, IReadOnlyList<string> RequiredCapabilities,
    IReadOnlyList<string> PreferredSpecializations, HiringPublisherPreference Publishers,
    IReadOnlyList<AvailableAgent> Candidates, Guid? PlanAuthorId, string? Question, string? Answer,
    string? DispatchKey);

public sealed record HiringCandidateReviewWake(Guid RecommendationId)
{
    public const string EventType = "com.csweet.hiring-candidate.review-requested.v1";
}
public sealed record HiringCandidateSelectionResponse(Guid RecommendationId, HiringSelectionMode Mode,
    AvailableAgent? Candidate, string Rationale, string? Exception = null)
{
    public HiringCandidateBrief? Brief { get; init; }
}
public sealed record SubmitDelegatedHireRequest(Guid RecommendationId);
public sealed record DelegatedHireResponse(Guid RecommendationId, Guid? WorkflowId, string Status, string? Message);

public sealed record UpdateHiringPolicyRequest(HiringPolicySettings Settings, long ExpectedRevision, string Rationale);
