using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>
/// Recommended base class for agent callbacks, typed payload serialization, and declarative
/// installation configuration.
/// </summary>
public abstract partial class CSweetAgentBase : ICSweetAgent
{
    internal static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly object _settingsLock = new();
    private AgentConfigurationDefinition? _configuration;
    private Dictionary<string, JsonElement>? _settings;
    private long _configurationRevision;

    /// <summary>Gets the stable package identity declared by the root manifest.</summary>
    public abstract string AgentId { get; }

    /// <summary>Gets the semantic version declared by the root manifest.</summary>
    public abstract string Version { get; }

    /// <summary>Gets the agent-owned configuration schema version.</summary>
    protected virtual string ConfigurationSchemaVersion => "1.0";

    /// <summary>Gets a snapshot of the current installation settings.</summary>
    protected AgentSettings Settings
    {
        get
        {
            lock (_settingsLock)
            {
                EnsureConfiguration();
                return new AgentSettings(CloneSettings(_settings!));
            }
        }
    }

    /// <summary>Handles a subscribed durable event. Unknown events should be ignored safely.</summary>
    public virtual Task HandleEventAsync(
        AgentEventEnvelope message,
        AgentRuntimeContext context,
        CancellationToken cancellationToken)
    {
        if (message.EventType is ProjectAssignmentEvents.Assigned or ProjectAssignmentEvents.Changed)
        {
            var change = DeserializePayload<ProjectAssignmentChangedEvent>(message.Data);
            if (change is not null)
                return OnProjectAssignedAsync(change, message, context, cancellationToken);
            return Task.CompletedTask;
        }

        if (message.EventType is ProjectAssignmentEvents.Removed)
        {
            var change = DeserializePayload<ProjectAssignmentChangedEvent>(message.Data);
            if (change is not null)
                return OnProjectRemovedAsync(change, message, context, cancellationToken);
            return Task.CompletedTask;
        }

        if (message.EventType is AgentLifecycleEvents.Onboarded)
        {
            var onboarded = DeserializePayload<AgentOnboardedEvent>(message.Data);
            if (onboarded is not null)
                return OnOnboardedAsync(onboarded, message, context, cancellationToken);
            return Task.CompletedTask;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Handles assignment to a project. The event is a wake hint; re-read authoritative
    /// assignment before advancing work. The default implementation ignores the event.
    /// </summary>
    protected virtual Task OnProjectAssignedAsync(
        ProjectAssignmentChangedEvent change,
        AgentEventEnvelope message,
        AgentRuntimeContext context,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <summary>
    /// Handles removal from a project. The event is a wake hint; re-read authoritative
    /// assignment before advancing work. The default implementation ignores the event.
    /// </summary>
    protected virtual Task OnProjectRemovedAsync(
        ProjectAssignmentChangedEvent change,
        AgentEventEnvelope message,
        AgentRuntimeContext context,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <summary>
    /// Handles installation onboarding. The event is a wake hint; re-read authoritative
    /// identity before advancing work. The default implementation ignores the event.
    /// </summary>
    protected virtual Task OnOnboardedAsync(
        AgentOnboardedEvent onboarded,
        AgentEventEnvelope message,
        AgentRuntimeContext context,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <summary>
    /// Handles the next atomically claimed item from this installation's personal queue. The SDK
    /// owns claiming and transitions; implementations report Completed, InProgress, or Blocked.
    /// </summary>
    public virtual Task<PersonalTodoResult> HandlePersonalTodoAsync(
        PersonalTodoItem item,
        AgentRuntimeContext context,
        CancellationToken cancellationToken) =>
        Task.FromResult(PersonalTodoResult.Blocked(
            $"Agent '{AgentId}' does not support personal to-do work."));

    /// <summary>Receives a durable calendar reminder. Work dispatch is owned by the platform scheduler.</summary>
    public virtual Task HandleCalendarReminderAsync(CalendarReminderDueEvent reminder,
        AgentRuntimeContext context, CancellationToken cancellationToken) =>
        context.ReportProgressAsync(new { calendarReminder = reminder, message = "Calendar reminder received. Scheduled assignments are tracked in the work queue." }, cancellationToken);
    /// <summary>Reconciles durable role commitments without requiring a model call.</summary>
    public virtual Task HandleAttentionReviewAsync(
        AgentAttentionReviewContext review,
        AgentRuntimeContext context,
        CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Handles one durable turn in a platform-governed agent collaboration. Implementations must
    /// explicitly continue, complete, or block; the SDK submits the returned disposition.
    /// </summary>
    public virtual Task<AgentCoordinationTurnResult> HandleCoordinationTurnAsync(
        AgentCoordinationTurnRequest request,
        AgentRuntimeContext context,
        CancellationToken cancellationToken) =>
        Task.FromResult(AgentCoordinationTurnResult.Blocked(
            $"Agent '{AgentId}' does not implement collaborative coordination turns."));

    /// <summary>
    /// Dispatches built-in configuration capabilities before invoking the agent capability hook.
    /// </summary>
    public async Task<AgentWorkResult> ExecuteCapabilityAsync(
        AgentCapabilityRequest request,
        AgentRuntimeContext context,
        CancellationToken cancellationToken)
    {
        if (request.Capability == AgentConfigurationCapabilities.Describe)
        {
            return AgentWorkResult.Success(CreateConfigurationSchema());
        }

        if (request.Capability == AgentConfigurationCapabilities.Update)
        {
            return UpdateConfiguration(request);
        }

        if (request.Capability == ProjectPipelineCapabilities.Assess)
        {
            var assessment = DeserializePayload<AssessProjectPipeline>(request.Payload);
            if (assessment is null || assessment.AssessmentId == Guid.Empty)
                return AgentWorkResult.Failure("A current pipeline assessment is required.");
            return await context.Platform.Pipelines.AssessAsync(assessment, cancellationToken);
        }

        if (request.Capability == WorkManagementCapabilityNames.ExecutionRun || request.Capability == DeliveryBuildReadiness.ExecutionCapability || request.Capability == DeliveryComputeTest.ExecutionCapability)
        {
            var assignment = DeserializePayload<WorkExecutionAssignment>(request.Payload);
            if (assignment is null) return AgentWorkResult.Failure("The execution assignment is required.");
            if (assignment.Scope is not (WorkExecutionScopes.Task or WorkExecutionScopes.Story or WorkExecutionScopes.Epic or WorkExecutionScopes.Release or WorkExecutionScopes.Ticket) ||
                assignment.Scope != WorkExecutionScopes.Task &&
                (assignment.SprintId is not null || assignment.SprintExecutionId is not null || assignment.PolicyRevisionId is not null))
                return AgentWorkResult.Failure("The execution scope or its authority is invalid.", "execution.invalid_assignment");
            if ((request.Capability == DeliveryBuildReadiness.ExecutionCapability || request.Capability == DeliveryComputeTest.ExecutionCapability) &&
                (assignment.Scope is not (WorkExecutionScopes.Release or WorkExecutionScopes.Ticket) ||
                    assignment.StageKey != "build-readiness" && assignment.Handler is not ("build-readiness" or "compute-test")))
                return AgentWorkResult.Failure("Build readiness requires its assigned release scope.");
            if (assignment.Scope == WorkExecutionScopes.Task)
            {
                assignment.RequireTaskScope();
                var contract = assignment.ResultContract;
                if (contract != null && (contract.Version != WorkSchema.Version ||
                    WorkSchema.CheckDefinition(contract.SchemaJson) != null))
                    return AgentWorkResult.Failure("Unsupported task result contract.", WorkResultContract.RejectionCode);
                var result = await ExecuteCapabilityCoreAsync(request, context, cancellationToken);
                if (result.Succeeded && contract?.CheckSubmission(assignment, result.Value) is { } error)
                {
                    // Only repair the proposed result. Never rerun the task or its effects.
                    var corrected = await CorrectTaskResultAsync(assignment, result, error, context, cancellationToken);
                    if (corrected is null)
                        return AgentWorkResult.Failure(error.ToString(), WorkResultContract.RejectionCode);
                    if (corrected.Succeeded && contract.CheckSubmission(assignment, corrected.Value) is { } repeated)
                        return AgentWorkResult.Failure(repeated.ToString(), WorkResultContract.RejectionCode);
                    return corrected;
                }
                return result;
            }
            return await ExecuteDeliveryScopeAsync(assignment, context, cancellationToken);
        }
        return await ExecuteCapabilityCoreAsync(request, context, cancellationToken);
    }

    /// <summary>Optionally revise a rejected proposal once using retained evidence. Do not repeat domain effects.</summary>
    protected virtual Task<AgentWorkResult?> CorrectTaskResultAsync(WorkExecutionAssignment assignment,
        AgentWorkResult proposed, WorkContractError error, AgentRuntimeContext context, CancellationToken token) =>
        Task.FromResult<AgentWorkResult?>(null);

    /// <summary>Executes a delivery-plan review using its real aggregate identity and exact candidate.</summary>
    protected virtual Task<AgentWorkResult> ExecuteDeliveryScopeAsync(WorkExecutionAssignment assignment,
        AgentRuntimeContext context, CancellationToken cancellationToken) => Task.FromResult(AgentWorkResult.Failure(
            "This agent has no handler for the assigned aggregate review.", "delivery.unsupported_scope"));

    /// <summary>Implements capabilities declared by this package.</summary>
    protected virtual Task<AgentWorkResult> ExecuteCapabilityCoreAsync(
        AgentCapabilityRequest request,
        AgentRuntimeContext context,
        CancellationToken cancellationToken) =>
        Task.FromResult(AgentWorkResult.Failure(
            $"Capability '{request.Capability}' is not supported by this agent."));

    /// <summary>Declares installation configuration fields and their defaults.</summary>
    protected virtual AgentConfigurationBuilder Configure(AgentConfigurationBuilder builder) => builder;

    /// <summary>Performs agent-specific validation for a proposed configuration value.</summary>
    protected virtual string? ValidateConfigurationUpdate(
        AgentConfigurationField field,
        JsonElement value,
        AgentSettings currentSettings) =>
        null;

    /// <summary>
    /// Observes an atomically installed control-plane configuration snapshot. Return
    /// <see cref="ConfigurationApplyResult.RestartRequired"/> when a live transition is unsafe.
    /// The default implementation applies the new snapshot without a restart.
    /// </summary>
    protected virtual Task<ConfigurationApplyResult> OnConfigurationChangedAsync(
        AgentConfigurationChangedContext change,
        CancellationToken cancellationToken) =>
        Task.FromResult(ConfigurationApplyResult.Applied);

    internal async Task<ConfigurationApplyResult> ApplyPlatformConfigurationAsync(
        AgentRuntimeConfiguration configuration,
        IReadOnlyList<string>? changedKeys,
        CancellationToken cancellationToken)
    {
        AgentSettings previous;
        AgentSettings current;
        lock (_settingsLock)
        {
            var definition = EnsureConfiguration();
            if (configuration.DesiredRevision > 0 && configuration.DesiredRevision <= _configurationRevision)
                return ConfigurationApplyResult.Applied;
            var validationError = ValidateSettings(definition, configuration.Settings);
            if (validationError is not null)
                throw new InvalidOperationException(validationError);
            previous = new AgentSettings(CloneSettings(_settings!));
            _settings = CloneSettings(configuration.Settings);
            _configurationRevision = configuration.DesiredRevision;
            current = new AgentSettings(CloneSettings(_settings));
        }

        var changed = changedKeys?.Distinct(StringComparer.Ordinal).ToArray()
            ?? configuration.Settings.Keys.Order(StringComparer.Ordinal).ToArray();
        return await OnConfigurationChangedAsync(new AgentConfigurationChangedContext(
            previous, current, changed, configuration.DesiredRevision, configuration.EffectiveDigest), cancellationToken);
    }

    /// <summary>Deserializes a callback payload with the SDK web JSON contract.</summary>
    protected static T? DeserializePayload<T>(JsonElement payload) =>
        payload.Deserialize<T>(SerializerOptions);

    /// <summary>Serializes a callback value with the SDK web JSON contract.</summary>
    protected static JsonElement SerializePayload<T>(T payload) =>
        JsonSerializer.SerializeToElement(payload, SerializerOptions);

    private AgentConfigurationSchemaResponse CreateConfigurationSchema()
    {
        lock (_settingsLock)
        {
            var configuration = EnsureConfiguration();
            return new AgentConfigurationSchemaResponse(
                AgentId,
                Version,
                ConfigurationSchemaVersion,
                configuration.Fields,
                CloneSettings(_settings!));
        }
    }

    private AgentWorkResult UpdateConfiguration(AgentCapabilityRequest request)
    {
        UpdateAgentConfigurationRequest? update;
        try
        {
            update = DeserializePayload<UpdateAgentConfigurationRequest>(request.Arguments);
        }
        catch (JsonException)
        {
            return AgentWorkResult.Failure("The configuration payload is not valid JSON.");
        }

        if (update is null)
        {
            return AgentWorkResult.Failure("The configuration payload is required.");
        }

        lock (_settingsLock)
        {
            var configuration = EnsureConfiguration();
            var validationError = ValidateSettings(configuration, update.Settings);
            if (validationError is not null)
            {
                return AgentWorkResult.Failure(validationError);
            }

            _settings = MergeSettings(_settings!, update.Settings);
            var response = new AgentConfigurationUpdateResponse(
                true,
                "Agent settings updated.",
                CloneSettings(_settings));

            return new AgentWorkResult(true, SerializePayload(response));
        }
    }

    private string? ValidateSettings(
        AgentConfigurationDefinition configuration,
        IReadOnlyDictionary<string, JsonElement> settings)
    {
        var knownFields = configuration.Fields.ToDictionary(field => field.Key, StringComparer.Ordinal);
        var currentSettings = new AgentSettings(CloneSettings(_settings!));

        var merged = MergeSettings(_settings!, settings);
        foreach (var (key, value) in settings)
        {
            if (!knownFields.TryGetValue(key, out var field))
            {
                return $"Setting '{key}' is not supported by this agent.";
            }

            var validationError = ValidateField(field, value) ??
                ValidateConfigurationUpdate(field, value, currentSettings);

            if (validationError is not null)
            {
                return validationError;
            }
        }

        foreach (var field in configuration.Fields.Where(x => x.Required && IsVisible(x, merged)))
            if (!merged.TryGetValue(field.Key, out var value) || IsEmpty(value))
                return $"Setting '{field.Key}' is required.";

        foreach (var field in configuration.Fields.Where(x => !string.IsNullOrWhiteSpace(x.LessThanFieldKey)))
            if (merged.TryGetValue(field.Key, out var value) &&
                value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var dependentValue) &&
                merged.TryGetValue(field.LessThanFieldKey!, out var targetValue) &&
                targetValue.ValueKind == JsonValueKind.Number && targetValue.TryGetDecimal(out var limit) &&
                dependentValue >= limit)
                return $"Setting '{field.Key}' must be less than setting '{field.LessThanFieldKey}'.";

        return null;
    }

    private static string? ValidateField(AgentConfigurationField field, JsonElement value)
    {
        switch (field.Type)
        {
            case AgentConfigurationFieldTypes.Select:
                if (value.ValueKind != JsonValueKind.String ||
                    field.Options is null ||
                    !field.Options.Any(option => option.Value == value.GetString()))
                {
                    return $"Setting '{field.Key}' must be one of the values exposed by this agent.";
                }
                break;

            case AgentConfigurationFieldTypes.Boolean:
                if (value.ValueKind is not JsonValueKind.True and not JsonValueKind.False)
                {
                    return $"Setting '{field.Key}' must be true or false.";
                }
                break;

            case AgentConfigurationFieldTypes.Number:
                if (value.ValueKind != JsonValueKind.Number ||
                    !value.TryGetDecimal(out var number) ||
                    (field.Minimum is not null && number < field.Minimum) ||
                    (field.Maximum is not null && number > field.Maximum))
                {
                    return $"Setting '{field.Key}' is outside the supported range.";
                }
                break;

            case AgentConfigurationFieldTypes.Text:
            case AgentConfigurationFieldTypes.TextArea:
            case AgentConfigurationFieldTypes.Secret:
            case AgentConfigurationFieldTypes.LlmProvider:
            case AgentConfigurationFieldTypes.LlmModel:
                if (value.ValueKind is not JsonValueKind.String and not JsonValueKind.Null)
                {
                    return $"Setting '{field.Key}' must be text.";
                }

                if (field.Type == AgentConfigurationFieldTypes.LlmProvider &&
                    value.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(value.GetString()) &&
                    !Guid.TryParse(value.GetString(), out _))
                {
                    return $"Setting '{field.Key}' must be a provider profile id.";
                }
                break;
        }

        return null;
    }

    private AgentConfigurationDefinition EnsureConfiguration()
    {
        if (_configuration is not null)
        {
            return _configuration;
        }

        _configuration = Configure(new AgentConfigurationBuilder()).Build();
        _settings = CloneSettings(_configuration.DefaultSettings);
        return _configuration;
    }

    private static bool IsEmpty(JsonElement value) =>
        value.ValueKind == JsonValueKind.Null ||
        (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()));

    private static bool IsVisible(
        AgentConfigurationField field,
        IReadOnlyDictionary<string, JsonElement> settings)
    {
        if (string.IsNullOrWhiteSpace(field.VisibleWhenFieldKey))
            return true;
        return settings.TryGetValue(field.VisibleWhenFieldKey, out var controller) &&
               controller.ValueKind == JsonValueKind.String &&
               string.Equals(controller.GetString(), field.VisibleWhenValue, StringComparison.Ordinal);
    }

    private static Dictionary<string, JsonElement> MergeSettings(
        IReadOnlyDictionary<string, JsonElement> current,
        IReadOnlyDictionary<string, JsonElement> updates)
    {
        var merged = CloneSettings(current);
        foreach (var (key, value) in updates)
        {
            merged[key] = value.Clone();
        }

        return merged;
    }

    private static Dictionary<string, JsonElement> CloneSettings(IReadOnlyDictionary<string, JsonElement> settings) =>
        settings.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
}
