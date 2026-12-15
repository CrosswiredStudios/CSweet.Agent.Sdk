using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.WorkManagement;

/// <summary>Grant-governed access to the caller's and direct reports' personal work queues.</summary>
public sealed class PlatformPersonalTodoClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IPlatformToolInvoker _tools;

    internal PlatformPersonalTodoClient(IPlatformToolInvoker tools) => _tools = tools;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, long> _claimRevisions = new();
    internal void BeginClaim(PersonalTodoItem item) => _claimRevisions[item.Id] = item.Revision;
    internal long ClaimedRevision(Guid itemId, long original) => Math.Max(original, _claimRevisions.GetValueOrDefault(itemId, original));

    // Advance only along our own accepted edits. A directory read or a concurrent writer
    // must never allow this callback to finalize over someone else's newer revision.
    internal void ObserveUpdate(Guid id, long expected, PersonalTodoItem updated)
    {
        if (updated.Id == id && updated.Status == PersonalTodoStatuses.Running && updated.Revision > expected)
            _claimRevisions.TryUpdate(id, updated.Revision, expected);
    }

    public async Task<PersonalWorkPlan> CreatePlanAsync(CreatePersonalWorkPlanRequest request, CancellationToken cancellationToken = default)
    {
        var plan = await InvokeAsync<CreatePersonalWorkPlanRequest, PersonalWorkPlan>(PersonalWorkPlanCapabilities.Create, request, cancellationToken);
        _claimRevisions[request.RootItemId] = plan.RootRevision;
        return plan;
    }

    public Task<PersonalTodoItem> ReportPlanTaskAsync(ReportPersonalWorkPlanTaskRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ReportPersonalWorkPlanTaskRequest, PersonalTodoItem>(PersonalWorkPlanCapabilities.ReportTask, request, cancellationToken);
    public Task<PersonalTodoDirectory> ListAsync(CancellationToken cancellationToken = default) =>
        InvokeAsync<object, PersonalTodoDirectory>(PersonalTodoCapabilities.Read, new { }, cancellationToken);

    public Task<PersonalTodoItem> AddAsync(
        AddPersonalTodoItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<AddPersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Add, request, cancellationToken);

    public Task<PersonalTodoItem> ReorderAsync(
        ReorderPersonalTodoItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ReorderPersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Reorder, request, cancellationToken);

    public Task<PersonalTodoItem> RequeueAsync(
        RequeuePersonalTodoItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<RequeuePersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Requeue, request, cancellationToken);

    public Task<PersonalTodoItem> ActivateAsync(
        ActivatePersonalTodoItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ActivatePersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Activate, request, cancellationToken);

    public async Task<PersonalTodoItem> UpdateAsync(
        UpdatePersonalTodoItemRequest request, CancellationToken cancellationToken = default)
    {
        var updated = await InvokeAsync<UpdatePersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Update, request, cancellationToken);
        ObserveUpdate(request.ItemId, request.ExpectedRevision, updated);
        return updated;
    }

    public Task<PersonalTodoItem> ArchiveAsync(
        ArchivePersonalTodoItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<ArchivePersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Archive, request, cancellationToken);

    public Task<PersonalTodoItem> RestoreAsync(
        RestorePersonalTodoItemRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync<RestorePersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Restore, request, cancellationToken);

    internal Task<PersonalTodoClaim> ClaimAsync(Guid eventId, CancellationToken cancellationToken) =>
        ClaimAsync(eventId, null, null, cancellationToken);

    internal Task<PersonalTodoClaim> ClaimAsync(Guid eventId, Guid? itemId, long? expectedRevision, CancellationToken cancellationToken) =>
        InvokeAsync<ClaimPersonalTodoItemRequest, PersonalTodoClaim>(
            PersonalTodoCapabilities.Claim,
            new(eventId, $"personal-todo-claim:{eventId:N}:{itemId?.ToString("N") ?? "next"}")
            {
                ItemId = itemId,
                ExpectedRevision = expectedRevision
            }, cancellationToken);

    internal Task<PersonalTodoItem> CompleteAsync(
        Guid itemId, Guid eventId, long expectedRevision, string? summary,
        CancellationToken cancellationToken) =>
        InvokeAsync<CompletePersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Complete,
            new(itemId, eventId, expectedRevision, summary,
                $"personal-todo-complete:{eventId:N}:{itemId:N}"), cancellationToken);

    internal Task<PersonalTodoItem> BlockAsync(
        Guid itemId, Guid eventId, long expectedRevision, string reason,
        CancellationToken cancellationToken) =>
        InvokeAsync<BlockPersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Block,
            new(itemId, eventId, expectedRevision, reason,
                $"personal-todo-block:{eventId:N}:{itemId:N}"), cancellationToken);

    internal Task<PersonalTodoItem> ReleaseAsync(
        Guid itemId, Guid eventId, long expectedRevision, bool keepInProgress,
        CancellationToken cancellationToken) =>
        InvokeAsync<ReleasePersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Release,
            new(itemId, eventId, expectedRevision,
                $"personal-todo-release:{eventId:N}:{itemId:N}:{expectedRevision}")
            {
                KeepInProgress = keepInProgress
            },
            cancellationToken);

    internal Task<PersonalTodoItem> DeferAsync(
        Guid itemId,
        Guid eventId,
        long expectedRevision,
        DateTimeOffset nextReviewAt,
        string reason,
        Guid? waitingOnOrganizationUserId,
        CancellationToken cancellationToken,
        PersonalTodoDependency? dependency = null) =>
        InvokeAsync<DeferPersonalTodoItemRequest, PersonalTodoItem>(
            PersonalTodoCapabilities.Defer,
            new(itemId, eventId, expectedRevision, nextReviewAt, reason,
                waitingOnOrganizationUserId,
                $"personal-todo-defer:{eventId:N}:{itemId:N}:{expectedRevision}") { Dependency = dependency },
            cancellationToken);

    private async Task<TResponse> InvokeAsync<TRequest, TResponse>(
        string capability, TRequest payload, CancellationToken cancellationToken)
    {
        var result = await _tools.InvokeAsync(capability,
            JsonSerializer.SerializeToElement(payload, JsonOptions), cancellationToken);
        return PlatformCapabilityResult.Read<TResponse>(capability, result, JsonOptions,
            "The personal to-do capability returned an empty response.");
    }
}
