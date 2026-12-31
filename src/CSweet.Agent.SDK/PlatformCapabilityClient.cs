using System.Text.Json;
using CSweet.Agent.SDK.WorkManagement;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

/// <summary>Typed, grant-governed access to authoritative C-Sweet platform services.</summary>
public sealed class PlatformCapabilityClient
{
    public ProjectPipelineClient Pipelines => new(this);
    public PlatformWorkIssueClient Issues => new(this);
    public Task<WorkRecoveryFacts> ReadWorkRecoveryAsync(ReadWorkRecoveryRequest request, CancellationToken ct = default) =>
        InvokeAsync<ReadWorkRecoveryRequest, WorkRecoveryFacts>(WorkRecoveryCapabilities.Read, request, ct);

    /// <summary>Read scoped stage evidence for a project item or a delivery execution. This never dispatches work.</summary>
    public async Task<WorkRecoveryFacts> ReadStageRecoveryAsync(Guid itemOrDeliveryId, Guid stageExecutionId, CancellationToken ct = default)
    {
        if (itemOrDeliveryId == Guid.Empty || stageExecutionId == Guid.Empty)
            throw new ArgumentException("Select both the work and the stage.");
        var facts = await ReadWorkRecoveryAsync(new(itemOrDeliveryId) { StageExecutionId = stageExecutionId }, ct);
        if (facts.ItemId != itemOrDeliveryId || facts.Operation?.StageExecutionId != stageExecutionId)
            throw new InvalidOperationException("The recovery response is for a different assignment or lacks stage evidence.");
        return facts;
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IPlatformToolInvoker _tools;

    internal PlatformCapabilityClient(IPlatformToolInvoker tools)
    {
        if (tools is not WorkScopedToolInvoker) tools = new FlowScopedToolInvoker(tools);
        _tools = tools;
        Lifecycle = new PlatformAgentLifecycleClient(tools);
        Memory = new PlatformMemoryClient(tools);
        Work = new PlatformWorkClient(tools);
        PersonalTodo = new PlatformPersonalTodoClient(tools);
        Projects = new PlatformProjectClient(tools);
        Calendar = new PlatformCalendarClient(this);
        Compute = new PlatformComputeClient(this);
        Artifacts = new PlatformArtifactClient(tools);
        Git = new PlatformGitWorkspaceClient(tools);
        SourceControl = new PlatformSourceControlClient(tools);
        Infrastructure = new PlatformInfrastructureClient(tools);
        Communication = new PlatformCommunicationClient(this);
        Connectors = new PlatformConnectorClient(this);
        ProjectHealth = new PlatformProjectHealthClient(this);
        Delegation = new PlatformDelegationClient(this);
        WorkTracking = new PlatformWorkTrackingClient(this);
        Research = new PlatformResearchClient(this);
        ExecutionCheckpoints = new PlatformExecutionCheckpointClient(this);
        ChiefLeadership = new PlatformChiefLeadershipClient(this);
        Resources = new PlatformResourceClient(this);
    }

    internal IPlatformToolInvoker Tools => _tools;

    public PlatformAgentLifecycleClient Lifecycle { get; }
    public PlatformChiefLeadershipClient ChiefLeadership { get; }
    public PlatformResourceClient Resources { get; }
    public PlatformMemoryClient Memory { get; }
    public PlatformWorkClient Work { get; }
    public PlatformPersonalTodoClient PersonalTodo { get; }
    public PlatformProjectClient Projects { get; }
    public PlatformCalendarClient Calendar { get; }
    public PlatformComputeClient Compute { get; }
    public PlatformArtifactClient Artifacts { get; }
    public PlatformGitWorkspaceClient Git { get; }
    public PlatformSourceControlClient SourceControl { get; }
    public PlatformInfrastructureClient Infrastructure { get; }
    public PlatformCommunicationClient Communication { get; }
    public PlatformConnectorClient Connectors { get; }
    public PlatformProjectHealthClient ProjectHealth { get; }
    public PlatformDelegationClient Delegation { get; }
    public PlatformWorkTrackingClient WorkTracking { get; }
    public PlatformResearchClient Research { get; }
    public PlatformExecutionCheckpointClient ExecutionCheckpoints { get; }

    public Task<BusinessProfileResponse> ReadBusinessProfileAsync(CancellationToken token = default) =>
        InvokeAsync<object, BusinessProfileResponse>(PlatformCapabilities.BusinessProfileRead, new { }, token);

    public Task<MutationResponse> UpdateExplicitBusinessProfileAsync(ExplicitBusinessProfileUpdateRequest request, CancellationToken token = default) =>
        InvokeAsync<ExplicitBusinessProfileUpdateRequest, MutationResponse>(PlatformCapabilities.BusinessProfileUpdateExplicit, request, token);

    public Task<MutationResponse> ProposeBusinessProfileUpdateAsync(ProposedProfileUpdateRequest request, CancellationToken token = default) =>
        InvokeAsync<ProposedProfileUpdateRequest, MutationResponse>(PlatformCapabilities.BusinessProfileProposeUpdate, request, token);

    public Task<OrganizationSnapshotResponse> ReadOrganizationSnapshotAsync(CancellationToken token = default) =>
        InvokeAsync<object, OrganizationSnapshotResponse>(PlatformCapabilities.OrganizationSnapshotRead, new { }, token);

    public Task<BusinessPatternSearchResponse> SearchBusinessPatternsAsync(BusinessPatternSearchRequest request, CancellationToken token = default) =>
        InvokeAsync<BusinessPatternSearchRequest, BusinessPatternSearchResponse>(PlatformCapabilities.BusinessPatternSearch, request, token);

    public Task<WorkforceSearchResponse> SearchWorkforceAsync(WorkforceSearchRequest request, CancellationToken token = default) =>
        InvokeAsync<WorkforceSearchRequest, WorkforceSearchResponse>(PlatformCapabilities.WorkforceSearch, request, token);

    public Task<MutationResponse> ProposeWorkstreamAsync(WorkstreamPlanProposalRequest request, CancellationToken token = default) =>
        InvokeAsync<WorkstreamPlanProposalRequest, MutationResponse>(PlatformCapabilities.WorkstreamPlanPropose, request, token);

    public Task<WorkstreamDetail> ReadWorkstreamAsync(ReadWorkstreamRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadWorkstreamRequest, WorkstreamDetail>(PlatformCapabilities.WorkstreamRead, request, token);

    public Task<MutationResponse> ProposeWorkstreamAsync(WorkstreamPlanProposalV2Request request, CancellationToken token = default) =>
        InvokeAsync<WorkstreamPlanProposalV2Request, MutationResponse>(PlatformCapabilities.WorkstreamPlanProposeV2, request, token);

    public Task<MutationResponse> ProposeWorkstreamChangeAsync(WorkstreamChangeProposalRequest request, CancellationToken token = default) =>
        InvokeAsync<WorkstreamChangeProposalRequest, MutationResponse>(PlatformCapabilities.WorkstreamChangePropose, request, token);

    /// <summary>Read one bounded page, including unresolved requirements. A partial page cannot establish completion.</summary>
    public Task<WorkOutcomePage> ReadWorkOutcomesAsync(ReadWorkOutcomesRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadWorkOutcomesRequest, WorkOutcomePage>(PlatformCapabilities.WorkstreamOutcomesRead, request, token);

    public Task<WorkOutcomeReceipt> ReconcileWorkOutcomesAsync(ReconcileWorkOutcomesRequest request, CancellationToken token = default) =>
        InvokeAsync<ReconcileWorkOutcomesRequest, WorkOutcomeReceipt>(PlatformCapabilities.WorkstreamOutcomesReconcile, request, token);

    /// <summary>Assemble a bounded inventory, rejecting repeated pages and mixed revisions.</summary>
    public async Task<WorkOutcomePage> ReadAllWorkOutcomesAsync(Guid workstreamId, int maximum = 1000,
        CancellationToken token = default)
    {
        if (maximum is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(maximum));
        var rows = new List<WorkRequiredOutcome>();
        var reasons = new HashSet<string>(StringComparer.Ordinal);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        WorkOutcomePage? first = null;
        string? cursor = null;
        do
        {
            var page = await ReadWorkOutcomesAsync(new(workstreamId, Cursor: cursor, PageSize: Math.Min(50, maximum - rows.Count)), token);
            first ??= page;
            if (page.WorkstreamId != workstreamId || page.SourceProposalId != first.SourceProposalId ||
                page.Basis != first.Basis || page.Total != first.Total ||
                page.Historical || page.Outcomes.Count > maximum - rows.Count ||
                (page.NextCursor is not null && page.Outcomes.Count == 0) || page.Outcomes.Any(row => !keys.Add(row.Key)))
                throw new InvalidOperationException("The outcome inventory changed or returned an invalid page. Read from the beginning.");
            rows.AddRange(page.Outcomes);
            reasons.UnionWith(page.IncompleteReasons);
            cursor = page.NextCursor;
        }
        while (cursor is not null && rows.Count < maximum);
        if (rows.Count != first.Total || cursor is not null) reasons.Add("inventory-incomplete");
        return first with { Outcomes = rows, IncompleteReasons = reasons.ToArray(), NextCursor = cursor };
    }

    public Task<MutationResponse> CompleteWorkstreamDeliveryAsync(CompleteWorkstreamDeliveryRequest request,CancellationToken token=default)=>
        InvokeAsync<CompleteWorkstreamDeliveryRequest,MutationResponse>(WorkstreamCapabilityNames.CompleteDeliveryV1,request,token);

    public Task<MutationResponse> AdvanceWorkstreamLifecycleAsync(AdvanceWorkstreamLifecycleRequest request, CancellationToken token = default) =>
        InvokeAsync<AdvanceWorkstreamLifecycleRequest, MutationResponse>(PlatformCapabilities.WorkstreamAdvanceLifecycle, request, token);

    public Task<IReadOnlyList<WorkstreamGateSummary>> ReadWorkstreamGatesAsync(ReadWorkstreamGatesRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadWorkstreamGatesRequest, IReadOnlyList<WorkstreamGateSummary>>(PlatformCapabilities.WorkstreamGateRead, request, token);

    public Task<WorkstreamGateSummary> SubmitWorkstreamGateAsync(SubmitWorkstreamGateRequest request, CancellationToken token = default) =>
        InvokeAsync<SubmitWorkstreamGateRequest, WorkstreamGateSummary>(PlatformCapabilities.WorkstreamGateSubmit, request, token);

    public Task<WorkstreamGateSummary> DecideWorkstreamGateAsync(DecideWorkstreamGateRequest request, CancellationToken token = default) =>
        InvokeAsync<DecideWorkstreamGateRequest, WorkstreamGateSummary>(PlatformCapabilities.WorkstreamGateDecide, request, token);

    public Task<PortfolioResponse> ReadPortfolioAsync(ReadPortfolioRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadPortfolioRequest, PortfolioResponse>(PlatformCapabilities.PortfolioRead, request, token);

    public Task<DecisionRecord> RequestDecisionAsync(DecisionRequest request, CancellationToken token = default) =>
        InvokeAsync<DecisionRequest, DecisionRecord>(PlatformCapabilities.DecisionRequest, request, token);

    public Task<IReadOnlyList<DecisionRecord>> ReadDecisionsAsync(ReadDecisionRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadDecisionRequest, IReadOnlyList<DecisionRecord>>(PlatformCapabilities.DecisionRead, request, token);

    public Task<DecisionRecord> DecideDecisionAsync(DecideDecisionRequest request, CancellationToken token = default) =>
        InvokeAsync<DecideDecisionRequest, DecisionRecord>(PlatformCapabilities.DecisionDecide, request, token);

    public Task<IReadOnlyList<EligibleToolchainAdapter>> ReadEligibleToolchainsAsync(ReadToolchainCatalogV2Request request, CancellationToken token = default) =>
        InvokeAsync<ReadToolchainCatalogV2Request, IReadOnlyList<EligibleToolchainAdapter>>(PlatformCapabilities.ToolchainCatalogRead, request, token);

    public Task<DeliveryBuildV2> RequestBuildAsync(RequestBuildV2Request request, CancellationToken token = default) =>
        InvokeAsync<RequestBuildV2Request, DeliveryBuildV2>(PlatformCapabilities.BuildRequest, request, token);

    public Task<IReadOnlyList<DeliveryBuildV2>> ReadBuildsAsync(ReadBuildV2Request request, CancellationToken token = default) =>
        InvokeAsync<ReadBuildV2Request, IReadOnlyList<DeliveryBuildV2>>(PlatformCapabilities.BuildRead, request, token);

    public Task<DeliveryBuildV2> ClaimBuildAsync(ClaimBuildRequest request, CancellationToken token = default) =>
        InvokeAsync<ClaimBuildRequest, DeliveryBuildV2>(PlatformCapabilities.BuildClaim, request, token);

    public Task<DeliveryBuildV2> HeartbeatBuildAsync(HeartbeatBuildRequest request, CancellationToken token = default) =>
        InvokeAsync<HeartbeatBuildRequest, DeliveryBuildV2>(PlatformCapabilities.BuildHeartbeat, request, token);

    public Task<DeliveryBuildV2> ReportBuildAsync(ReportBuildV2Request request, CancellationToken token = default) =>
        InvokeAsync<ReportBuildV2Request, DeliveryBuildV2>(PlatformCapabilities.BuildReport, request, token);

    public Task<DeliveryBuildV2> CancelBuildAsync(CancelBuildRequest request, CancellationToken token = default) =>
        InvokeAsync<CancelBuildRequest, DeliveryBuildV2>(PlatformCapabilities.BuildCancel, request, token);

    public Task<IReadOnlyList<DeliveryValidation>> ReadValidationsAsync(ReadValidationRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadValidationRequest, IReadOnlyList<DeliveryValidation>>(PlatformCapabilities.ValidationRead, request, token);

    public Task<DeliveryPreviewV2> CreatePreviewAsync(CreatePreviewV2Request request, CancellationToken token = default) =>
        InvokeAsync<CreatePreviewV2Request, DeliveryPreviewV2>(PlatformCapabilities.PreviewCreate, request, token);

    public Task<IReadOnlyList<DeliveryPreviewV2>> ReadPreviewsAsync(ReadPreviewV2Request request, CancellationToken token = default) =>
        InvokeAsync<ReadPreviewV2Request, IReadOnlyList<DeliveryPreviewV2>>(PlatformCapabilities.PreviewRead, request, token);

    public Task<IReadOnlyList<MediaProviderSummary>> ReadMediaProvidersAsync(ReadMediaProviderCatalogRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadMediaProviderCatalogRequest, IReadOnlyList<MediaProviderSummary>>(PlatformCapabilities.MediaProviderCatalogRead, request, token);

    public Task<JsonElement> RequestMediaJobAsync(RequestMediaJobRequest request, CancellationToken token = default) =>
        InvokeAsync<RequestMediaJobRequest, JsonElement>(PlatformCapabilities.MediaJobRequest, request, token);

    public Task<JsonElement> ReadMediaJobsAsync(ReadMediaJobRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadMediaJobRequest, JsonElement>(PlatformCapabilities.MediaJobRead, request, token);

    public Task<JsonElement> CancelMediaJobAsync(CancelMediaJobRequest request, CancellationToken token = default) =>
        InvokeAsync<CancelMediaJobRequest, JsonElement>(PlatformCapabilities.MediaJobCancel, request, token);

    public Task<MediaAssetReference> ReferenceMediaAssetAsync(ReferenceMediaAssetRequest request, CancellationToken token = default) =>
        InvokeAsync<ReferenceMediaAssetRequest, MediaAssetReference>(PlatformCapabilities.MediaAssetReference, request, token);

    public Task<EvaluationSession> PlanEvaluationSessionAsync(PlanEvaluationSessionRequest request, CancellationToken token = default) =>
        InvokeAsync<PlanEvaluationSessionRequest, EvaluationSession>(PlatformCapabilities.EvaluationPlan, request, token);

    public Task<IReadOnlyList<EvaluationSession>> ReadEvaluationSessionsAsync(ReadEvaluationSessionRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadEvaluationSessionRequest, IReadOnlyList<EvaluationSession>>(PlatformCapabilities.EvaluationRead, request, token);

    public Task<EvaluationSession> ReportEvaluationSessionAsync(ReportEvaluationSessionRequest request, CancellationToken token = default) =>
        InvokeAsync<ReportEvaluationSessionRequest, EvaluationSession>(PlatformCapabilities.EvaluationReport, request, token);

    public Task<IReadOnlyList<ReleaseReadiness>> ReadReleaseReadinessAsync(ReadReleaseReadinessRequest request, CancellationToken token = default) =>
        InvokeAsync<ReadReleaseReadinessRequest, IReadOnlyList<ReleaseReadiness>>(PlatformCapabilities.ReleaseReadinessRead, request, token);

    public Task<ReleaseReadiness> SubmitReleaseReadinessAsync(SubmitReleaseReadinessRequest request, CancellationToken token = default) =>
        InvokeAsync<SubmitReleaseReadinessRequest, ReleaseReadiness>(PlatformCapabilities.ReleaseReadinessSubmit, request, token);

    public Task<MutationResponse> ProposePublicationAsync(PublicationProposalRequest request, CancellationToken token = default) =>
        InvokeAsync<PublicationProposalRequest, MutationResponse>(PlatformCapabilities.PublicationPropose, request, token);

    public Task<MutationResponse> ProposeWorkforcePlanAsync(WorkforcePlanProposalRequest request, CancellationToken token = default) =>
        InvokeAsync<WorkforcePlanProposalRequest, MutationResponse>(PlatformCapabilities.WorkforcePlanPropose, request, token);

    public Task<FinancialOperatingProfileResponse> ReadFinanceProfileAsync(CancellationToken token = default) =>
        InvokeAsync<object, FinancialOperatingProfileResponse>(PlatformCapabilities.FinanceProfileRead, new { }, token);

    public Task<MutationResponse> ProposeFinanceProfileUpdateAsync(FinancialProfileProposalRequest request, CancellationToken token = default) =>
        InvokeAsync<FinancialProfileProposalRequest, MutationResponse>(PlatformCapabilities.FinanceProfileProposeUpdate, request, token);

    public Task<BudgetEvaluationResponse> EvaluateBudgetAsync(BudgetEvaluationRequest request, CancellationToken token = default) =>
        InvokeAsync<BudgetEvaluationRequest, BudgetEvaluationResponse>(PlatformCapabilities.BudgetEvaluate, request, token);

    public Task<ApprovalProposalResponse> ProposeApprovalAsync(ApprovalProposalRequest request, CancellationToken token = default) =>
        InvokeAsync<ApprovalProposalRequest, ApprovalProposalResponse>(PlatformCapabilities.ApprovalPropose, request, token);

    public Task<ManagementCycleResponse> ReadManagementCycleAsync(CancellationToken token = default) =>
        InvokeAsync<object, ManagementCycleResponse>(PlatformCapabilities.ManagementCycleRead, new { }, token);

    public Task<UserQuestionResponse> AskUserAsync(AskUserRequest request, CancellationToken token = default) =>
        InvokeAsync<AskUserRequest, UserQuestionResponse>(PlatformCapabilities.UserInputRequest, request, token);

    public Task<HiringBacklogResponse> ListHiringRecommendationsAsync(CancellationToken token = default) =>
        InvokeAsync<object, HiringBacklogResponse>(PlatformCapabilities.HiringRecommendationList, new { }, token);

    public Task<HiringRecommendationResponse> UpsertHiringRecommendationAsync(UpsertHiringRecommendationRequest request, CancellationToken token = default) =>
        InvokeAsync<UpsertHiringRecommendationRequest, HiringRecommendationResponse>(PlatformCapabilities.HiringRecommendationUpsert, request, token);

    public Task<HiringRecommendationResponse> ResolveHiringRecommendationAsync(ResolveHiringRecommendationRequest request, CancellationToken token = default) =>
        InvokeAsync<ResolveHiringRecommendationRequest, HiringRecommendationResponse>(PlatformCapabilities.HiringRecommendationResolve, request, token);

    public Task<HiringRecommendationResponse> WithdrawHiringRecommendationAsync(WithdrawHiringRecommendationRequest request, CancellationToken token = default) =>
        InvokeAsync<WithdrawHiringRecommendationRequest, HiringRecommendationResponse>(PlatformCapabilities.HiringRecommendationWithdraw, request, token);

    public Task<ResourceChangeRequestResponse> ProposeResourceChangeAsync(ResourceChangeProposalRequest request, CancellationToken token = default) =>
        InvokeAsync<ResourceChangeProposalRequest, ResourceChangeRequestResponse>(PlatformCapabilities.ResourceChangePropose, request, token);

    public Task<ResourceChangeReadResponse> ReadResourceChangesAsync(ResourceChangeReadRequest request, CancellationToken token = default) =>
        InvokeAsync<ResourceChangeReadRequest, ResourceChangeReadResponse>(PlatformCapabilities.ResourceChangeRead, request, token);

    /// <summary>Discovers pending corrections and resolves their exact source/current replacement beyond the recent-request page.</summary>
    public async Task<ResourceChangeReadResponse> ReadResourceChangeContextAsync(CancellationToken token = default)
    {
        var current = await ReadResourceChangesAsync(new(), token);
        var requests = current.Requests.ToDictionary(x => x.Id);
        var references = current.Corrections.Where(x => x.Status == "Pending")
            .SelectMany(x => x.ReplacementRequestId is { } replacement ? new[] { x.SourceRequestId, replacement } : new[] { x.SourceRequestId })
            .Distinct().ToArray();
        foreach (var id in references.Where(id => !requests.ContainsKey(id)))
        {
            var exact = await ReadResourceChangesAsync(new(RequestId: id), token);
            foreach (var value in exact.Requests.Where(x => x.Id == id)) requests[id] = value;
        }
        return current with { Requests = requests.Values.OrderByDescending(x => x.CreatedAt).ToArray() };
    }

    public Task<ResourceChangeRequestResponse> DecideResourceChangeAsync(ResourceChangeDecisionRequest request, CancellationToken token = default) =>
        InvokeAsync<ResourceChangeDecisionRequest, ResourceChangeRequestResponse>(PlatformCapabilities.ResourceChangeDecide, request, token);

    public Task<SuggestedUserActionResponse> SuggestUserActionAsync(SuggestUserActionRequest request, CancellationToken token = default) =>
        InvokeAsync<SuggestUserActionRequest, SuggestedUserActionResponse>(PlatformCapabilities.UserActionSuggest, request, token);

    public Task<HiringWorkflowResponse> StageHiringWorkflowAsync(StageHiringWorkflowRequest request, CancellationToken token = default) =>
        InvokeAsync<StageHiringWorkflowRequest, HiringWorkflowResponse>(PlatformCapabilities.HiringWorkflowStage, request, token);

    public Task<TeamRosterResponse> ReadTeamRosterAsync(
        TeamRosterRequest? request = null,
        CancellationToken token = default) =>
        InvokeAsync<TeamRosterRequest, TeamRosterResponse>(
            PlatformCapabilities.TeamRosterRead,
            request ?? new TeamRosterRequest(),
            token);

    /// <summary>
    /// Reads this agent employee's single project assignment, or <see langword="null"/>
    /// when unassigned. The server resolves the caller; no IDs are required.
    /// </summary>
    public async Task<AssignedProjectContext?> ReadProjectAssignmentAsync(
        CancellationToken token = default)
    {
        var response = await InvokeAsync<object, ProjectAssignmentResponse>(
            PlatformCapabilities.ProjectAssignmentRead, new { }, token);
        return response.Assignment;
    }

    public Task<TeamRosterV2Response> ReadTeamRosterAsync(
        TeamRosterV2Request request,
        CancellationToken token = default) =>
        InvokeAsync<TeamRosterV2Request, TeamRosterV2Response>(
            PlatformCapabilities.TeamRosterReadV2,
            request,
            token);

    /// <summary>Reads a stable, complete roster and retries the full paging pass once on revision drift.</summary>
    public async Task<AgentTeamContext?> ReadCompleteTeamRosterAsync(
        int pageSize = 50,
        CancellationToken token = default)
    {
        if (pageSize is < 1 or > 200)
            throw new ArgumentOutOfRangeException(nameof(pageSize));

        for (var pass = 0; pass < 2; pass++)
        {
            AgentTeamContext? first = null;
            var members = new List<AgentTeammate>();
            var page = 1;
            while (true)
            {
                var team = (await ReadTeamRosterAsync(new TeamRosterRequest(page, pageSize), token)).Team;
                if (team is null)
                    return null;
                first ??= team;
                if (team.TeamId != first.TeamId || team.Revision != first.Revision)
                    break;

                members.AddRange(team.Members);
                if (!team.HasMore)
                    return first with { Members = members, TotalMemberCount = members.Count, HasMore = false };
                page++;
            }
        }

        throw new PlatformCapabilityException(
            PlatformCapabilities.TeamRosterRead,
            PlatformCapabilityErrorCode.Conflict,
            "The team roster changed during both complete paging attempts.");
    }

    public async Task<AgentOperatingStateResponse?> ReadOperatingStateAsync(
        AgentOperatingStateReadRequest request,
        CancellationToken token = default)
    {
        var response = await InvokeAsync<AgentOperatingStateReadRequest, AgentOperatingStateReadResponse>(
            PlatformCapabilities.AgentOperatingStateRead, request, token);
        return response.State;
    }

    public Task<AgentOperatingStateResponse> WriteOperatingStateAsync(
        AgentOperatingStateWriteRequest request,
        CancellationToken token = default) =>
        InvokeAsync<AgentOperatingStateWriteRequest, AgentOperatingStateResponse>(
            PlatformCapabilities.AgentOperatingStateWrite, request, token);

    public async Task<AgentOperatingState<TPayload>?> ReadOperatingStateAsync<TPayload>(
        string stateKey,
        CancellationToken token = default)
    {
        var state = await ReadOperatingStateAsync(new AgentOperatingStateReadRequest(stateKey), token);
        if (state is null)
            return null;
        try
        {
            var payload = state.Payload.Deserialize<TPayload>(JsonOptions)
                ?? throw new JsonException("The typed operating-state payload was empty.");
            return new AgentOperatingState<TPayload>(
                state.Id, state.StateKey, state.SchemaId, state.SchemaVersion, state.Status,
                state.SourceRevisions, state.ConditionCodes, state.DecisionFingerprint,
                state.OpenCommitmentCorrelations, state.AttentionReviewId, payload, state.Revision,
                state.CreatedAt, state.UpdatedAt);
        }
        catch (JsonException exception)
        {
            throw new PlatformCapabilityException(
                PlatformCapabilities.AgentOperatingStateRead,
                PlatformCapabilityErrorCode.ValidationFailed,
                "The operating-state payload does not match the requested assessment type.", exception);
        }
    }

    public async Task<AgentOperatingState<TPayload>> WriteOperatingStateAsync<TPayload>(
        WriteAgentOperatingStateRequest<TPayload> request,
        CancellationToken token = default)
    {
        var response = await WriteOperatingStateAsync(new AgentOperatingStateWriteRequest(
            request.StateKey, request.SchemaId, request.SchemaVersion, request.Status,
            request.SourceRevisions, request.ConditionCodes, request.DecisionFingerprint,
            request.OpenCommitmentCorrelations, request.AttentionReviewId,
            JsonSerializer.SerializeToElement(request.Payload, JsonOptions), request.ExpectedRevision,
            request.IdempotencyKey), token);
        var payload = response.Payload.Deserialize<TPayload>(JsonOptions)
            ?? throw new PlatformCapabilityException(
                PlatformCapabilities.AgentOperatingStateWrite,
                PlatformCapabilityErrorCode.ValidationFailed,
                "The platform returned an empty typed operating-state payload.");
        return new AgentOperatingState<TPayload>(
            response.Id, response.StateKey, response.SchemaId, response.SchemaVersion, response.Status,
            response.SourceRevisions, response.ConditionCodes, response.DecisionFingerprint,
            response.OpenCommitmentCorrelations, response.AttentionReviewId, payload, response.Revision,
            response.CreatedAt, response.UpdatedAt);
    }

    public Task<StaffingReplenishmentResponse> ProposeStaffingReplenishmentAsync(
        StaffingReplenishmentProposalRequest request,
        CancellationToken token = default) =>
        InvokeAsync<StaffingReplenishmentProposalRequest, StaffingReplenishmentResponse>(
            PlatformCapabilities.StaffingReplenishmentPropose, request, token);

    public Task<StaffingReplenishmentReadResponse> ReadStaffingReplenishmentsAsync(
        StaffingReplenishmentReadRequest request,
        CancellationToken token = default) =>
        InvokeAsync<StaffingReplenishmentReadRequest, StaffingReplenishmentReadResponse>(
            PlatformCapabilities.StaffingReplenishmentRead, request, token);

    public Task<StaffingReplenishmentResponse> DecideStaffingReplenishmentAsync(
        StaffingReplenishmentDecisionRequest request,
        CancellationToken token = default) =>
        InvokeAsync<StaffingReplenishmentDecisionRequest, StaffingReplenishmentResponse>(
            PlatformCapabilities.StaffingReplenishmentDecide, request, token);

    public async Task<TResponse> InvokeAsync<TRequest, TResponse>(
        string capability,
        TRequest payload,
        CancellationToken cancellationToken = default)
    {
        var arguments = JsonSerializer.SerializeToElement(payload, JsonOptions);
        AgentOperatingStateValidation.ValidateInput(capability, arguments);
        var result = await _tools.InvokeAsync(capability, arguments, cancellationToken);
        return PlatformCapabilityResult.Read<TResponse>(capability, result, JsonOptions,
            "The platform capability returned an empty response.");
    }

    public async Task<IReadOnlyList<AITool>> GetModelToolsAsync(
        CancellationToken cancellationToken = default)
    {
        var descriptors = await _tools.ListToolsAsync(cancellationToken);
        return descriptors
            .Where(descriptor => descriptor.ModelVisible)
            .Select(descriptor => (AITool)new RemotePlatformFunction(_tools, descriptor, PersonalTodo))
            .ToList();
    }

    /// <summary>Resolves exactly the approved model-visible bindings requested by a confined harness.</summary>
    public async Task<IReadOnlyList<AITool>> GetModelToolsAsync(
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        if (capabilities.Count == 0)
            return [];
        var requested = capabilities.ToHashSet(StringComparer.Ordinal);
        if (requested.Count != capabilities.Count)
            throw new PlatformCapabilityException("model-tools", PlatformCapabilityErrorCode.ValidationFailed,
                "Requested model capability names must be unique.");
        var descriptors = await _tools.ListToolsAsync(cancellationToken);
        var resolved = new List<AITool>(requested.Count);
        foreach (var capability in capabilities)
        {
            var matches = descriptors.Where(x => string.Equals(x.Capability, capability, StringComparison.Ordinal)).ToList();
            if (matches.Count != 1 || !matches[0].ModelVisible)
                throw new PlatformCapabilityException(capability, PlatformCapabilityErrorCode.Denied,
                    matches.Count == 0
                        ? "The requested capability has no approved binding."
                        : matches.Count > 1
                            ? "The requested capability has duplicate approved bindings."
                            : "The requested capability is not model-visible.");
            resolved.Add(new RemotePlatformFunction(_tools, matches[0], PersonalTodo));
        }
        return resolved;
    }

    private sealed class RemotePlatformFunction(
        IPlatformToolInvoker tools,
        AgentToolDescriptor descriptor, PlatformPersonalTodoClient personalTodo) : AIFunction
    {
        public override string Name => descriptor.Name;
        public override string Description => descriptor.Description;
        public override JsonElement JsonSchema => descriptor.InputSchema;
        public override JsonElement? ReturnJsonSchema => descriptor.OutputSchema;

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var payload = JsonSerializer.SerializeToElement(
                arguments.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal),
                JsonOptions);
            var result = await tools.InvokeAsync(descriptor.Capability, payload, cancellationToken);
            if (descriptor.Capability == PersonalTodoCapabilities.Update)
            {
                var request = payload.Deserialize<UpdatePersonalTodoItemRequest>(JsonOptions)!;
                personalTodo.ObserveUpdate(request.ItemId, request.ExpectedRevision,
                    PlatformCapabilityResult.Read<PersonalTodoItem>(descriptor.Capability, result, JsonOptions));
            }
            return result;
        }
    }
}

public sealed class PlatformMemoryClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IPlatformToolInvoker _tools;

    internal PlatformMemoryClient(IPlatformToolInvoker tools) => _tools = tools;

    public async Task<T> ExecuteAsync<T>(
        string access,
        string operation,
        object payload,
        CancellationToken cancellationToken = default)
    {
        var capability = access switch
        {
            "query" => "platform.memory.query.v1",
            "write" => "platform.memory.write.v1",
            "manage" => "platform.memory.manage.v1",
            "export" => "platform.memory.export.v1",
            _ => throw new ArgumentOutOfRangeException(nameof(access), "Memory access must be query, write, manage, or export.")
        };
        var result = await _tools.InvokeAsync(
            capability,
            JsonSerializer.SerializeToElement(new
            {
                operation,
                payload = JsonSerializer.SerializeToElement(payload, JsonOptions)
            }, JsonOptions),
            cancellationToken);
        return result.Deserialize<T>(JsonOptions)
            ?? throw new PlatformCapabilityException(
                capability,
                PlatformCapabilityErrorCode.ValidationFailed,
                "The memory capability returned an empty response.");
    }
}

public sealed class AgentPlatformAccessor
{
    private PlatformCapabilityClient? _current;

    public PlatformCapabilityClient Current
    {
        get
        {
            if (InferenceExecutionScope.Current is { } work)
            {
                work.RequireActive("platform.access");
                if (work.Platform is { } bound) return bound;
            }
            return Volatile.Read(ref _current)
                ?? throw new InvalidOperationException("The agent runtime has not established a platform session.");
        }
    }

    internal void SetCurrent(PlatformCapabilityClient platform) =>
        Volatile.Write(ref _current, platform);
}

public sealed class PlatformCapabilityException : Exception
{
    public PlatformCapabilityException(
        string capability,
        PlatformCapabilityErrorCode code,
        string message,
        Exception? inner = null,
        string? failureCode = null,
        bool? retryable = null)
        : base(message, inner)
    {
        Capability = capability;
        Code = code;
        FailureCode = failureCode;
        Retryable = retryable;
    }

    public string Capability { get; }
    public PlatformCapabilityErrorCode Code { get; }
    public string? FailureCode { get; }
    public bool? Retryable { get; }

}
