using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.WorkManagement;

/// <summary>The posted comment or the platform error from one posting attempt.</summary>
public sealed class WorkItemCommentResult
{
    internal WorkItemCommentResult(WorkItemComment comment) => Comment = comment;
    internal WorkItemCommentResult(PlatformCapabilityException error) => Error = error;

    public WorkItemComment? Comment { get; }
    public PlatformCapabilityException? Error { get; }
    public bool Succeeded => Comment is not null;
    public bool BodyTooLong => Error is { Code: PlatformCapabilityErrorCode.ValidationFailed } &&
        (Error.Message.StartsWith("JSON Schema validation failed: $.body is too long.", StringComparison.Ordinal) ||
         Error.Message.StartsWith("Comment body cannot exceed ", StringComparison.Ordinal));
}

/// <summary>Typed, grant-governed access to C-Sweet work management.</summary>
public sealed class PlatformWorkClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IPlatformToolInvoker _tools;

    internal PlatformWorkClient(IPlatformToolInvoker tools) => _tools = tools;

    public Task<WorkDeliveryPlanResponse> CoordinateDeliveryCorrectionAsync(CoordinateWorkDeliveryCorrectionRequest request, CancellationToken ct = default) =>
        InvokeAsync<CoordinateWorkDeliveryCorrectionRequest, WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Correct, request, ct);

    public Task<IReadOnlyList<WorkDeliveryPlanResponse>> ReadDeliveryPlansAsync(ReadWorkDeliveryPlansRequest request, CancellationToken ct = default) =>
        InvokeAsync<ReadWorkDeliveryPlansRequest, IReadOnlyList<WorkDeliveryPlanResponse>>(WorkDeliveryCapabilities.Read, request, ct);
    public Task<WorkDeliveryPlanResponse> ConfigureDeliveryPlanAsync(ConfigureWorkDeliveryPlanRequest request, CancellationToken ct = default) =>
        InvokeAsync<ConfigureWorkDeliveryPlanRequest, WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Configure, request, ct);
    public Task<WorkDeliveryPlanResponse> ControlDeliveryPlanAsync(ControlWorkDeliveryPlanRequest request, CancellationToken ct = default) =>
        InvokeAsync<ControlWorkDeliveryPlanRequest, WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Control, request, ct);
    public Task<WorkDeliveryPlanResponse> AcceptDeliveryAsync(DecideWorkDeliveryAcceptanceRequest request, CancellationToken ct = default) =>
        InvokeAsync<DecideWorkDeliveryAcceptanceRequest, WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Accept, request, ct);
    public Task<WorkDeliveryPlanResponse> RecoverDeliveryAsync(RecoverWorkDeliveryRequest request, CancellationToken ct = default) =>
        InvokeAsync<RecoverWorkDeliveryRequest, WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Recover, request, ct);
    public async Task<WorkDeliveryEvidenceResponse> ReadDeliveryEvidenceAsync(ReadWorkDeliveryEvidenceRequest request, CancellationToken ct = default)
    {
        Task<WorkDeliveryEvidenceResponse> Read(ReadWorkDeliveryEvidenceRequest page) =>
            InvokeAsync<ReadWorkDeliveryEvidenceRequest, WorkDeliveryEvidenceResponse>(WorkDeliveryCapabilities.Evidence, page, ct);
        if (request.RepositoryId is null || request.ArchiveOffset.HasValue) return await Read(request);
        var first = await Read(request with { ArchiveOffset = 0 });
        if (first.ArchiveLength is null && first.ArchiveOffset is null) return first;
        if (first.ArchiveLength is not > 0 || first.ArchiveSha256 is not { Length: 64 } ||
            string.IsNullOrWhiteSpace(first.CommitSha))
            throw new InvalidDataException("Missing archive identity or length.");
        using var stream = new MemoryStream();
        var page = first;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (page.ArchiveOffset != stream.Length || page.ArchiveLength != first.ArchiveLength ||
                page.Candidate.Digest != first.Candidate.Digest || page.CommitSha != first.CommitSha ||
                page.ArchiveSha256 != first.ArchiveSha256 || page.Archive is not { Length: > 0 } part ||
                stream.Length + part.Length > first.ArchiveLength.Value)
                throw new InvalidDataException("The authorized archive changed or a page is missing.");
            stream.Write(part);
            if (stream.Length == first.ArchiveLength.Value) break;
            page = await Read(request with { ArchiveOffset = checked((int)stream.Length) });
        }
        var bytes = stream.Length == stream.Capacity ? stream.GetBuffer() : stream.ToArray();
        if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)) != first.ArchiveSha256)
            throw new InvalidDataException("The assembled archive digest differs from the authorized source.");
        return first with { Archive = bytes, ArchiveOffset = null, ArchiveLength = null };
    }
    public Task<WorkDeliveryPlanResponse> CompleteDeliveryReviewAsync(CompleteWorkDeliveryReviewRequest request, CancellationToken ct = default) =>
        InvokeAsync<CompleteWorkDeliveryReviewRequest, WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Review, request, ct);

    public Task<IReadOnlyList<WorkBoardSummary>> ListBoardsAsync(
        WorkBoardListRequest? request = null,
        CancellationToken cancellationToken = default) =>
        InvokeAsync<WorkBoardListRequest, IReadOnlyList<WorkBoardSummary>>(
            WorkBoardCapabilities.Read, request ?? new(), cancellationToken);

    public Task<WorkBoardDetail> ReadBoardAsync(
        Guid boardId, CancellationToken cancellationToken = default) =>
        InvokeAsync<WorkBoardReference, WorkBoardDetail>(
            WorkItemCapabilities.Read, new(boardId), cancellationToken);

    public Task<WorkItem> ReadItemAsync(
        WorkItemReference request, CancellationToken cancellationToken = default) =>
        InvokeAsync<WorkItemReference, WorkItem>(
            WorkItemCapabilities.Read, request, cancellationToken);

    public Task<WorkBoardSummary> CreateBoardAsync(
        CreateWorkBoardRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<CreateWorkBoardRequest, WorkBoardSummary>(
            WorkBoardCapabilities.Create, request, cancellationToken);

    public Task<WorkBoardSummary> ConfigureBoardAsync(
        ConfigureWorkBoardRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ConfigureWorkBoardRequest, WorkBoardSummary>(
            WorkBoardCapabilities.Configure, request, cancellationToken);

    public Task<WorkBoardDetail> ConfigureBoardColumnsAsync(
        ConfigureWorkBoardColumnsRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ConfigureWorkBoardColumnsRequest, WorkBoardDetail>(
            WorkBoardCapabilities.ConfigureColumns, request, cancellationToken);

    public Task<WorkItem> CreateItemAsync(
        CreateWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<CreateWorkItemRequest, WorkItem>(
            WorkItemCapabilities.Create, request, cancellationToken);

    public Task<WorkItemTypeCatalog> ReadTypeCatalogAsync(
        ReadWorkItemTypesRequest? request = null,
        CancellationToken cancellationToken = default) =>
        InvokeAsync<ReadWorkItemTypesRequest, WorkItemTypeCatalog>(
            WorkItemCapabilities.ReadTypes, request ?? new(), cancellationToken);

    public Task<WorkItem> RevisePlanningAsync(
        ReviseWorkItemPlanningRequest request,
        CancellationToken cancellationToken = default) =>
        InvokeAsync<ReviseWorkItemPlanningRequest, WorkItem>(
            WorkItemCapabilities.RevisePlanning, request, cancellationToken);

    public Task<WorkItemApproval> DecideApprovalAsync(
        DecideWorkItemApprovalRequest request,
        CancellationToken cancellationToken = default) =>
        InvokeAsync<DecideWorkItemApprovalRequest, WorkItemApproval>(
            WorkItemCapabilities.DecideApproval, request, cancellationToken);

    public Task<WorkItem> FinalizeItemDeliveryAsync(
        FinalizeWorkItemDeliveryRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<FinalizeWorkItemDeliveryRequest, WorkItem>(
            WorkItemCapabilities.FinalizeDelivery, request, cancellationToken);

    public Task<WorkItemComment> CommentAsync(
        CommentOnWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<CommentOnWorkItemRequest, WorkItemComment>(
            WorkItemCapabilities.Comment, request, cancellationToken);

    /// <summary>Post once and return a platform error to the caller. Cancellation and transport exceptions propagate.</summary>
    public async Task<WorkItemCommentResult> TryCommentAsync(
        CommentOnWorkItemRequest request, CancellationToken cancellationToken = default)
    {
        try { return new(await CommentAsync(request, cancellationToken)); }
        catch (PlatformCapabilityException error) { return new(error); }
    }

    public Task<WorkItemCommentPage> ReadCommentsAsync(
        ReadWorkItemCommentsRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ReadWorkItemCommentsRequest, WorkItemCommentPage>(
            WorkItemCapabilities.ReadComments, request, cancellationToken);

    public Task<WorkItemComment> UpdateCommentAsync(
        UpdateWorkItemCommentRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<UpdateWorkItemCommentRequest, WorkItemComment>(
            WorkItemCapabilities.CommentUpdate, request, cancellationToken);

    public Task<DeleteWorkItemCommentResult> DeleteCommentAsync(
        DeleteWorkItemCommentRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<DeleteWorkItemCommentRequest, DeleteWorkItemCommentResult>(
            WorkItemCapabilities.CommentDelete, request, cancellationToken);

    public Task<WorkItem> EstimateAsync(
        EstimateWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<EstimateWorkItemRequest, WorkItem>(
            WorkItemCapabilities.Estimate, request, cancellationToken);

    public Task<WorkItem> MoveItemAsync(
        MoveWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<MoveWorkItemRequest, WorkItem>(
            WorkItemCapabilities.Move, request, cancellationToken);

    public Task<WorkItem> StartItemAsync(
        TransitionWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<TransitionWorkItemRequest, WorkItem>(
            WorkItemCapabilities.Start, request, cancellationToken);

    public Task<WorkItem> CompleteItemAsync(
        TransitionWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<TransitionWorkItemRequest, WorkItem>(
            WorkItemCapabilities.Complete, request, cancellationToken);

    public Task<WorkItem> CancelItemAsync(
        TransitionWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<TransitionWorkItemRequest, WorkItem>(
            WorkItemCapabilities.Cancel, request, cancellationToken);

    public Task<WorkItem> ReopenItemAsync(
        TransitionWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<TransitionWorkItemRequest, WorkItem>(
            WorkItemCapabilities.Reopen, request, cancellationToken);

    public Task<WorkOrchestrationPolicyRevision> ConfigureSoftwareTemplateAsync(
        ConfigureSoftwareOrchestrationTemplateRequest request,
        CancellationToken cancellationToken = default) =>
        InvokeAsync<ConfigureSoftwareOrchestrationTemplateRequest, WorkOrchestrationPolicyRevision>(
            WorkOrchestrationCapabilities.ConfigureSoftwareTemplate, request, cancellationToken);

    public Task<ConfigureProfileOrchestrationResponse> ConfigureProfileOrchestrationAsync(
        ConfigureProfileOrchestrationRequest request,
        CancellationToken cancellationToken = default) =>
        InvokeAsync<ConfigureProfileOrchestrationRequest, ConfigureProfileOrchestrationResponse>(
            WorkOrchestrationCapabilities.ConfigureProfile, request, cancellationToken);

    public Task<WorkSprintPreflightResult> PreflightSprintAsync(
        StartWorkSprintExecutionRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<StartWorkSprintExecutionRequest, WorkSprintPreflightResult>(
            WorkOrchestrationCapabilities.Preflight, request, cancellationToken);

    public Task<WorkSprintExecutionResponse> StartSprintExecutionAsync(
        StartWorkSprintExecutionRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<StartWorkSprintExecutionRequest, WorkSprintExecutionResponse>(
            WorkOrchestrationCapabilities.Start, request, cancellationToken);

    public Task<IReadOnlyList<TeamRepositoryOption>> ListTeamRepositoryOptionsAsync(
        TeamRepositoryOptionsRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<TeamRepositoryOptionsRequest, IReadOnlyList<TeamRepositoryOption>>(
            SourceControlCapabilities.TeamRepositoryOptions, request, cancellationToken);

    public Task<WorkItemTransfer> TransferAsync(
        TransferWorkItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<TransferWorkItemRequest, WorkItemTransfer>(
            WorkItemCapabilities.Transfer, request, cancellationToken);

    public Task<IReadOnlyList<WorkSprint>> ListSprintsAsync(
        Guid boardId, CancellationToken cancellationToken = default) =>
        InvokeAsync<WorkBoardReference, IReadOnlyList<WorkSprint>>(
            WorkSprintCapabilities.Read, new(boardId), cancellationToken);

    public Task<WorkSprint> CreateSprintAsync(
        CreateWorkSprintRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<CreateWorkSprintRequest, WorkSprint>(
            WorkSprintCapabilities.Create, request, cancellationToken);

    public Task<WorkItem> SetItemSprintAsync(
        SetWorkItemSprintRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<SetWorkItemSprintRequest, WorkItem>(
            WorkSprintCapabilities.ManageScope, request, cancellationToken);

    public Task<WorkSprint> SetSprintCapacityAsync(
        SetWorkSprintCapacityRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<SetWorkSprintCapacityRequest, WorkSprint>(
            WorkSprintCapabilities.ManageCapacity, request, cancellationToken);

    public Task<WorkSprintCarryOver> CarryOverSprintAsync(
        CarryOverWorkSprintRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<CarryOverWorkSprintRequest, WorkSprintCarryOver>(
            WorkSprintCapabilities.CarryOver, request, cancellationToken);

    public Task<WorkSprintReport> ReadSprintReportAsync(
        Guid boardId, CancellationToken cancellationToken = default) =>
        InvokeAsync<WorkBoardReference, WorkSprintReport>(
            WorkSprintCapabilities.ReadReports, new(boardId), cancellationToken);

    public Task<WorkFlowMetricsReport> ReadFlowMetricsAsync(
        ReadWorkFlowMetricsRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ReadWorkFlowMetricsRequest, WorkFlowMetricsReport>(
            WorkFlowMetricCapabilities.Read, request, cancellationToken);

    public Task<WorkSprintExecutionResponse?> ReadOrchestrationAsync(
        ReadWorkOrchestrationRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ReadWorkOrchestrationRequest, WorkSprintExecutionResponse?>(
            WorkOrchestrationCapabilities.Read, request, cancellationToken);

    public Task<WorkStageExecutionResponse> RetryBlockedStageAsync(
        RetryWorkStageExecutionRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<RetryWorkStageExecutionRequest, WorkStageExecutionResponse>(
            WorkOrchestrationCapabilities.Retry, request, cancellationToken);

    public Task<WorkStageExecutionResponse> DecideApprovalStageAsync(
        DecideWorkApprovalStageRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<DecideWorkApprovalStageRequest, WorkStageExecutionResponse>(
            WorkOrchestrationCapabilities.DecideApproval, request, cancellationToken);

    private async Task<TResponse> InvokeAsync<TRequest, TResponse>(
        string capability, TRequest request, CancellationToken cancellationToken)
    {
        var result = await _tools.InvokeAsync(
            capability, JsonSerializer.SerializeToElement(request, JsonOptions), cancellationToken);
        return PlatformCapabilityResult.Read<TResponse>(capability, result, JsonOptions,
            "The work-management capability returned an empty response.");
    }
}
