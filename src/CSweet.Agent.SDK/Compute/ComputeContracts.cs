using System.Text;
using System.Text.Json.Serialization;

namespace CSweet.Agent.SDK.Compute;

public static class ComputeCapabilities
{
    public const string Provision = "compute.provision.v1";
    public const string Read = "compute.read.v1";
    public const string List = "compute.list.v1";
    public const string Start = "compute.start.v1";
    public const string Stop = "compute.stop.v1";
    public const string Restart = "compute.restart.v1";
    public const string Destroy = "compute.destroy.v1";
    public const string Execute = "compute.execute.v1";
    public const string Inbound = "network.inbound.v1";
    public const string PublishPort = "network.publish-port.v1";
    public const string Outbound = "network.outbound.v1";
}

public static class ComputeEvents
{
    public const string Changed = "com.csweet.compute.changed.v1";
    public const string Available = "com.csweet.compute.available.v1";
}

/// <summary>A wake hint. Re-read current authorized state; this event never grants execution authority.</summary>
public sealed record ComputeChangedEvent(Guid EnvironmentId, long Revision);

public sealed record ComputeResources(int CpuCount, long MemoryMiB, long DiskMiB, int GpuCount = 0);

/// <summary>Requested reachability. It does not select a host interface, address, or firewall rule.</summary>
public sealed record ComputeNetworkPolicy(string Mode = "none", bool AllowOutbound = false,
    bool PublicEndpoint = false, IReadOnlyList<int>? PublishedPorts = null);

/// <summary>Provider-independent requirements. OS and architecture identifiers include linux/windows and x64/arm64.
/// Template IDs come from platform configuration; agents never provide image paths or credentials.
/// LifetimeSeconds = 0 requests retention until explicit destruction; positive values request a timed lease.
/// Both are subject to platform grants. Until-release environments report DateTimeOffset.MaxValue as LeaseExpiresAt.</summary>
public sealed record ComputeSpecification(string OperatingSystem, string Architecture, string TemplateId,
    ComputeResources Resources, int LifetimeSeconds, string Persistence = "ephemeral",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputeNetworkPolicy? Network = null);

public sealed record ProvisionComputeRequest(Guid WorkstreamId, string DesiredEnvironmentKey,
    string IdempotencyKey, ComputeSpecification Specification);

public sealed record ComputeLifecycleRequest(Guid EnvironmentId, long ExpectedGeneration, string IdempotencyKey);

/// <summary>Guest-local executable and arguments. No host process or filesystem access is implied.</summary>
public sealed record ComputeCommand(Guid RequestId, string Executable, string WorkingDirectory,
    IReadOnlyList<string> Arguments, int TimeoutSeconds = 30, int MaximumOutputBytes = 8192);

public sealed record ExecuteComputeCommandRequest(Guid EnvironmentId, long ExpectedGeneration,
    string IdempotencyKey, ComputeCommand Command, ComputeNodeDependencies? NodeDependencies = null);

/// <summary>Public npm packages pinned by the current source lockfile. Separate scoped outbound authority is required.</summary>
public sealed record ComputeNodePackage(string Url, string Integrity);
public sealed record ComputeNodeDependencies(string LockfileSha256, IReadOnlyList<ComputeNodePackage> Packages);

public sealed record PublishComputePortRequest(Guid EnvironmentId, long ExpectedGeneration,
    string IdempotencyKey, int GuestPort);

public sealed record ComputeEnvironment(Guid Id, long Revision, long Generation, string DesiredState,
    string State, string Persistence, DateTimeOffset CreatedAt, DateTimeOffset LeaseExpiresAt,
    string? FailureCode, string? DesiredEnvironmentKey = null);

public sealed record ComputeEnvironmentPage(IReadOnlyList<ComputeEnvironment> Items, Guid? NextAfterId);

/// <summary>Status values include Pending, Dispatching, Completed, Blocked and Superseded.
/// Completed means the operation finished; inspect Result to determine success.</summary>
public sealed record ComputeOperation(Guid Id, Guid EnvironmentId, long Generation, string Status,
    string? FailureCode, ComputeWorkloadResult? Result);

public sealed record ComputeWorkloadResult(ComputeCommandResult? Command = null, string? Url = null,
    DateTimeOffset? UrlExpiresAt = null, string? ErrorCode = null, ComputeEvidenceArtifact? Artifact = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputeBuildArchiveReceipt? BuildArchive = null);

/// <summary>One pinned browser archive transfer. Guest paths are derived by the provider.</summary>
public sealed record ComputeEvidenceArchive(string SourceCommitSha, string BuildSha256, string Sha256,
    int Length, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ScriptSha256 = null);
public sealed record ExportComputeEvidenceRequest(Guid EnvironmentId, long ExpectedGeneration, string IdempotencyKey,
    ComputeEvidenceArchive Archive);
/// <summary>ArtifactId is the export operation ID. Content is read only through the authorized SDK stream method.</summary>
public sealed record ComputeEvidenceArtifact(string SourceCommitSha, string BuildSha256, string Sha256, int Length, string? ScriptSha256 = null);
public sealed record ComputeEvidencePage(Guid ArtifactId, string Sha256, int Length, int Offset, byte[] Content);

/// <summary>Output is byte-exact; text accessors decode UTF-8 for convenience. An absent exit code or
/// an error such as outcome-unknown is not success and must not cause automatic command re-execution.</summary>
public sealed record ComputeCommandResult(Guid RequestId, int? ExitCode, bool TimedOut,
    byte[]? StandardOutput = null, byte[]? StandardError = null, bool Truncated = false, string? ErrorCode = null)
{
    [JsonIgnore] public string StandardOutputText => Encoding.UTF8.GetString(StandardOutput ?? []);
    [JsonIgnore] public string StandardErrorText => Encoding.UTF8.GetString(StandardError ?? []);
}

/// <summary>Platform-selected scope. Pending/Running means setup continues; Ready supplies usable request defaults.</summary>
public sealed record ComputeDefaults(string State, Guid? WorkstreamId, string? TemplateId, string? ErrorCode)
{
    public string OperatingSystem { get; init; } = "linux";
    public string Architecture { get; init; } = "x64";
    public string? Distribution { get; init; }
    /// <summary>Available application-managed option; absence means the older host has not reported its features.</summary>
    public IReadOnlyList<string> Features { get; init; } = [];
    public IReadOnlyList<string> CachedImages { get; init; } = [];
    public string LinkReachability { get; init; } = "unavailable";
    public int MaximumLifetimeSeconds { get; init; }
}
