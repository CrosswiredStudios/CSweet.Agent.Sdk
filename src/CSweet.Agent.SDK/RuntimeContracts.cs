using System.Text.Json;
using CSweet.WorkManagement.Contracts;
using CSweet.Agent.Contracts.Packaging;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

public enum AgentWorkKind
{
    Capability,
    Event,
    ConfigurationUpdate,
    Shutdown
}

public sealed record AgentCapabilityRequest(
    Guid WorkId,
    string Capability,
    JsonElement Arguments,
    string? CorrelationId = null,
    string? SourceAgentId = null)
{
    public JsonElement Payload => Arguments;
    public string RequestingAgentId => SourceAgentId ?? string.Empty;
}

public sealed record AgentEventEnvelope(
    Guid WorkId,
    Guid EventId,
    string EventType,
    JsonElement Data,
    DateTimeOffset OccurredAt,
    string? CorrelationId = null)
{
    public JsonElement Payload => Data;
    /// <summary>Broker-authenticated project context for routing, isolation, and audit correlation.</summary>
    public AgentWorkContext? WorkContext { get; init; }
    /// <summary>The event or operation that directly caused this event, when known.</summary>
    public string? CausationId { get; init; }
}

public sealed record AgentWorkResult(
    bool Succeeded,
    JsonElement? Value = null,
    string? Error = null,
    string? FailureCode = null,
    bool? Retryable = null)
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new(JsonSerializerDefaults.Web);

    /// <summary>Creates a successful result serialized with the SDK's camel-case JSON contract.</summary>
    public static AgentWorkResult Success<T>(T value) =>
        new(true, JsonSerializer.SerializeToElement(value, SerializerOptions));

    /// <summary>Creates a safe expected failure result.</summary>
    public static AgentWorkResult Failure(
        string error,
        string failureCode = "agent.rejected",
        bool retryable = false) =>
        new(false, Error: error, FailureCode: failureCode, Retryable: retryable);

    /// <summary>Release an assigned execution lease until its own media job reaches a terminal state.</summary>
    public static AgentWorkResult WaitForMedia(Guid jobId) =>
        jobId == Guid.Empty ? throw new ArgumentException("An accepted media job is required.", nameof(jobId)) :
        new(false, JsonSerializer.SerializeToElement(new MediaJobWait(jobId), SerializerOptions),
            "Waiting for media generation.", "runtime.media.wait", false);

    /// <summary>Yield this exact work operation after checkpointing; this is not a task failure.</summary>
    public static AgentWorkResult ResourceHandoff(WorkloadResourceRequest request) =>
        new(false, JsonSerializer.SerializeToElement(request, SerializerOptions),
            "Source checkpoint saved; waiting for runtime replacement.", "runtime.resources.handoff", true);
}

public sealed record AgentRuntimeSession(
    string SessionId,
    DateTimeOffset ExpiresAt,
    long GrantRevision,
    AgentIdentity? Identity,
    AgentRuntimeConfiguration? Configuration);

/// <summary>
/// The platform-owned installation configuration captured when a runtime session is established.
/// The SDK applies this snapshot before activation callbacks or durable work are allowed to run.
/// </summary>
public sealed record AgentRuntimeConfiguration(
    string SchemaVersion,
    IReadOnlyDictionary<string, JsonElement> Settings,
    Guid InstallationId = default,
    long DesiredRevision = 0,
    string EffectiveDigest = "");

/// <summary>A durable platform-owned effective-configuration refresh.</summary>
public sealed record AgentConfigurationUpdate(
    Guid InstallationId,
    string SchemaVersion,
    IReadOnlyDictionary<string, JsonElement> EffectiveSettings,
    IReadOnlyList<string> ChangedKeys,
    long DesiredRevision,
    string EffectiveDigest);

/// <summary>The action requested after an agent observes a new settings snapshot.</summary>
public enum ConfigurationApplyResult
{
    Applied,
    RestartRequired
}

/// <summary>Strongly typed context passed to the configuration-change callback.</summary>
public sealed record AgentConfigurationChangedContext(
    AgentSettings Previous,
    AgentSettings Current,
    IReadOnlyList<string> ChangedKeys,
    long DesiredRevision,
    string EffectiveDigest);

public sealed record AgentWorkLease(
    Guid WorkId,
    int Attempt,
    AgentWorkKind Kind,
    string Name,
    JsonElement Payload,
    string LeaseToken,
    DateTimeOffset LeaseExpiresAt,
    DateTimeOffset Deadline,
    Guid? EventId,
    string? CorrelationId)
{
    public WorkloadResources? Resources { get; init; }
}

internal sealed record AgentToolDescriptor(
    string Capability,
    string Name,
    string Description,
    JsonElement InputSchema,
    JsonElement? OutputSchema,
    long GrantRevision,
    bool ModelVisible);

internal interface IPlatformToolInvoker
{
    Task<JsonElement> InvokeAsync(
        string capability,
        JsonElement arguments,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<JsonElement> InvokeStreamingAsync(
        string capability,
        JsonElement arguments,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AgentToolDescriptor>> ListToolsAsync(
        CancellationToken cancellationToken = default);
}

internal interface IAgentProgressReporter
{
    Task ReportAsync(
        object? value,
        CancellationToken cancellationToken = default);
}

internal interface IAgentRuntimeTransport : IPlatformToolInvoker, IAsyncDisposable
{
    AgentRuntimeSession? Session { get; }

    Task<AgentRuntimeSession> InitializeAsync(
        AgentManifest manifest,
        CancellationToken cancellationToken);

    Task<AgentWorkLease?> ClaimAsync(
        int maximumItems,
        CancellationToken cancellationToken);

    Task<DateTimeOffset> RenewWorkAsync(
        AgentWorkLease lease,
        CancellationToken cancellationToken);

    Task ReportProgressAsync(
        AgentWorkLease lease,
        long sequence,
        JsonElement value,
        CancellationToken cancellationToken);

    Task CompleteAsync(
        AgentWorkLease lease,
        AgentWorkResult result,
        CancellationToken cancellationToken);

    Task FailAsync(
        AgentWorkLease lease,
        string error,
        CancellationToken cancellationToken);

    Task CompleteRuntimeAsync(
        AgentWorkResult result,
        CancellationToken cancellationToken);
}
