using System.Net;
using System.Diagnostics.Metrics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSweet.Agent.Contracts.Packaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CSweet.Agent.SDK;

internal sealed partial class McpAgentRuntimeClient : IAgentRuntimeTransport, IAgentGitTransport, IAgentGitRemote
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan DefaultControlRequestTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultCapabilityRequestTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan DefaultRateLimitRetryDelay = TimeSpan.FromSeconds(10);
    private const int MaximumRateLimitAttempts = 3;
    private const int MaximumReplaySafeTransportAttempts = 3;
    private static readonly Meter Meter = new("CSweet.Agent.SDK.Streaming");
    private static readonly Counter<long> StreamFallbacks = Meter.CreateCounter<long>("csweet.agent.sdk.stream.fallbacks");
    private static readonly Counter<long> StreamFrames = Meter.CreateCounter<long>("csweet.agent.sdk.stream.frames");
    private static readonly Counter<long> DuplicateFrames = Meter.CreateCounter<long>("csweet.agent.sdk.stream.duplicate_frames");
    private static readonly Counter<long> StreamFailures = Meter.CreateCounter<long>("csweet.agent.sdk.stream.failures");
    private static readonly Histogram<double> FirstFrameLatency = Meter.CreateHistogram<double>("csweet.agent.sdk.stream.first_frame", "ms");
    private readonly HttpClient _http;
    private readonly AgentRuntimeOptions _options;
    private readonly ILogger<McpAgentRuntimeClient> _logger;
    private bool _supportsLlmJobs;
    private readonly TimeSpan _controlRequestTimeout;
    private readonly TimeSpan _capabilityRequestTimeout;
    private readonly TimeSpan _rateLimitRetryDelay;
    private readonly SemaphoreSlim _sessionGate = new(1, 1);
    private string? _accessToken;
    private long _requestId;

    public McpAgentRuntimeClient(
        HttpClient http,
        IOptions<AgentRuntimeOptions> options,
        ILogger<McpAgentRuntimeClient> logger)
        : this(
            http,
            options,
            logger,
            DefaultControlRequestTimeout,
            DefaultCapabilityRequestTimeout,
            DefaultRateLimitRetryDelay)
    {
    }

    internal McpAgentRuntimeClient(
        HttpClient http,
        IOptions<AgentRuntimeOptions> options,
        ILogger<McpAgentRuntimeClient> logger,
        TimeSpan controlRequestTimeout,
        TimeSpan capabilityRequestTimeout,
        TimeSpan? rateLimitRetryDelay = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(controlRequestTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capabilityRequestTimeout, TimeSpan.Zero);
        if (rateLimitRetryDelay <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(rateLimitRetryDelay));
        _http = http;
        _options = options.Value;
        _logger = logger;
        _controlRequestTimeout = controlRequestTimeout;
        _capabilityRequestTimeout = capabilityRequestTimeout;
        _rateLimitRetryDelay = rateLimitRetryDelay ?? DefaultRateLimitRetryDelay;
    }

    public AgentRuntimeSession? Session { get; private set; }

    public async Task<AgentRuntimeSession> InitializeAsync(
        AgentManifest manifest,
        CancellationToken cancellationToken)
    {
        var workloadToken = await ReadWorkloadTokenAsync(cancellationToken);
        using var request = CreateRequest(
            "initialize",
            new
            {
                protocolVersion = "2025-06-18",
                capabilities = new { },
                clientInfo = new { name = manifest.Id, version = manifest.Version },
                _meta = new
                {
                    csweet = new
                    {
                        agentId = manifest.Id,
                        agentVersion = manifest.Version,
                        installationId = _options.InstallationId,
                        businessId = _options.BusinessId,
                        runtimeInstanceId = _options.RuntimeInstanceId,
                        tickId = _options.TickId
                    }
                }
            },
            workloadToken);

        using var response = await SendAsync(request, "initialize", cancellationToken);
        var result = await ReadResultAsync(response, cancellationToken);
        var meta = result.GetProperty("_meta").GetProperty("csweet");
        _supportsLlmJobs = meta.TryGetProperty("llmJobs", out var jobs) && jobs.ValueKind == JsonValueKind.True;
        _accessToken = RequiredString(meta, "accessToken");
        var expiresAt = meta.GetProperty("expiresAt").GetDateTimeOffset();
        var sessionId = response.Headers.TryGetValues("Mcp-Session-Id", out var values)
            ? values.Single()
            : RequiredString(meta, "sessionId");
        var identity = meta.TryGetProperty("identity", out var identityElement) &&
                       identityElement.ValueKind == JsonValueKind.Object
            ? identityElement.Deserialize<AgentIdentity>(JsonOptions)
            : null;
        var configuration = meta.TryGetProperty("configuration", out var configurationElement) &&
                            configurationElement.ValueKind == JsonValueKind.Object
            ? configurationElement.Deserialize<AgentRuntimeConfiguration>(JsonOptions)
            : null;
        Session = new AgentRuntimeSession(
            sessionId,
            expiresAt,
            meta.GetProperty("grantRevision").GetInt64(),
            identity,
            configuration);
        return Session;
    }

    public async Task<AgentWorkLease?> ClaimAsync(
        int maximumItems,
        CancellationToken cancellationToken)
    {
        var result = await InvokeMethodAsync(
            "csweet/work/claim",
            new
            {
                maximumItems = Math.Max(1, maximumItems),
                waitSeconds = Math.Clamp(_options.ClaimLongPollSeconds, 1, 25)
            },
            cancellationToken);
        if (!result.TryGetProperty("work", out var work) || work.ValueKind == JsonValueKind.Null)
            return null;
        return ParseWork(work);
    }

    public async Task<DateTimeOffset> RenewWorkAsync(
        AgentWorkLease lease,
        CancellationToken cancellationToken)
    {
        // Bound the whole exchange (including backoff) by the last confirmed expiry.
        var remaining = lease.LeaseExpiresAt - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero) throw new TimeoutException("The work lease expired before renewal.");
        using var window = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        window.CancelAfter(remaining < _controlRequestTimeout ? remaining : _controlRequestTimeout);
        var result = await InvokeMethodAsync("csweet/work/renew",
            new { workId = lease.WorkId, leaseToken = lease.LeaseToken, attempt = lease.Attempt }, window.Token);
        return result.GetProperty("leaseExpiresAt").GetDateTimeOffset();
    }

    public Task ReportProgressAsync(
        AgentWorkLease lease,
        long sequence,
        JsonElement value,
        CancellationToken cancellationToken) =>
        InvokeWithoutResultAsync(
            "csweet/work/progress",
            new
            {
                workId = lease.WorkId,
                leaseToken = lease.LeaseToken,
                attempt = lease.Attempt,
                sequence,
                value
            },
            cancellationToken);

    public Task CompleteAsync(
        AgentWorkLease lease,
        AgentWorkResult result,
        CancellationToken cancellationToken) =>
        InvokeWithoutResultAsync(
            "csweet/work/complete",
            new
            {
                workId = lease.WorkId,
                leaseToken = lease.LeaseToken,
                attempt = lease.Attempt,
                result
            },
            cancellationToken);

    public Task FailAsync(
        AgentWorkLease lease,
        string error,
        CancellationToken cancellationToken) =>
        InvokeWithoutResultAsync(
            "csweet/work/fail",
            new
            {
                workId = lease.WorkId,
                leaseToken = lease.LeaseToken,
                attempt = lease.Attempt,
                error
            },
            cancellationToken);

    public Task CompleteRuntimeAsync(
        AgentWorkResult result,
        CancellationToken cancellationToken) =>
        InvokeWithoutResultAsync("csweet/runtime/complete", new { result }, cancellationToken);

    public async Task<JsonElement> InvokeAsync(
        string capability,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var tools = await ListToolsAsync(cancellationToken);
        var descriptor = tools.SingleOrDefault(x =>
            string.Equals(x.Capability, capability, StringComparison.Ordinal))
            ?? throw new PlatformCapabilityException(
                capability,
                PlatformCapabilityErrorCode.Denied,
                $"Capability '{capability}' is not in the active installation grant.");
        var result = await InvokeMethodAsync(
            "tools/call",
            new { name = descriptor.Name, arguments },
            cancellationToken);
        if (result.TryGetProperty("isError", out var isError) && isError.GetBoolean())
        {
            var failure = ReadFailureMetadata(result);
            throw new PlatformCapabilityException(
                capability,
                CapabilityErrorCode(failure.Code, result),
                ReadToolText(result) ?? $"Capability '{capability}' failed.",
                failureCode: failure.Code,
                retryable: failure.Retryable);
        }
        if (ReadContractViolation(result) is { } violation)
            // The platform saved the result but says it breaks the tool's declared output schema.
            // Continue with it: the typed read below escalates without a retry when it is unreadable.
            _logger.LogWarning(
                "The platform completed {Capability} and returned its saved result with a contract violation: {Violation}",
                capability, violation);
        if (result.TryGetProperty("structuredContent", out var structured) &&
            structured.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined)
            return structured.Clone();
        var text = ReadToolText(result);
        return string.IsNullOrWhiteSpace(text)
            ? JsonSerializer.SerializeToElement(new { }, JsonOptions)
            : JsonDocument.Parse(text).RootElement.Clone();
    }

    public async IAsyncEnumerable<JsonElement> InvokeStreamingAsync(
        string capability,
        JsonElement arguments,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var tools = await ListToolsAsync(cancellationToken);
        var descriptor = tools.SingleOrDefault(x =>
            string.Equals(x.Capability, capability, StringComparison.Ordinal))
            ?? throw new PlatformCapabilityException(
                capability,
                PlatformCapabilityErrorCode.Denied,
                $"Capability '{capability}' is not in the active installation grant.");
        if (_supportsLlmJobs && capability == PlatformCapabilities.LlmChatStream && InferenceExecutionScope.Current is { } execution)
        {
            await foreach (var chunk in PollInferenceAsync(descriptor.Name, arguments, execution, cancellationToken))
                yield return chunk;
            yield break;
        }
        var token = _accessToken
            ?? throw new InvalidOperationException("The MCP runtime session is not initialized.");
        using var request = CreateRequest(
            "csweet/tools/call-stream",
            new { name = descriptor.Name, arguments },
            token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        var streamStopwatch = System.Diagnostics.Stopwatch.StartNew();
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCancellation.CancelAfter(_capabilityRequestTimeout);
        using var response = await _http.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            timeoutCancellation.Token);

        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
        {
            StreamFallbacks.Add(1, new KeyValuePair<string, object?>("reason", "unsupported_host"));
            yield return await InvokeAsync(capability, arguments, cancellationToken);
            yield break;
        }
        response.EnsureSuccessStatusCode();
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            StreamFallbacks.Add(1, new KeyValuePair<string, object?>("reason", "non_sse_response"));
            yield return await InvokeAsync(capability, arguments, cancellationToken);
            yield break;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(timeoutCancellation.Token);
        using var reader = new StreamReader(stream);
        var expectedSequence = 0;
        var terminalSeen = false;
        var firstFrame = true;
        while (await reader.ReadLineAsync(timeoutCancellation.Token) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal))
                continue;
            using var frame = JsonDocument.Parse(line["data:".Length..].Trim());
            var root = frame.RootElement;
            var sequence = root.GetProperty("sequence").GetInt32();
            if (sequence < expectedSequence)
            {
                DuplicateFrames.Add(1);
                continue;
            }
            if (sequence != expectedSequence)
            {
                StreamFailures.Add(1, new KeyValuePair<string, object?>("reason", "out_of_order"));
                throw new InvalidOperationException("The MCP capability stream returned an out-of-order frame.");
            }
            expectedSequence++;
            if (firstFrame)
            {
                FirstFrameLatency.Record(streamStopwatch.Elapsed.TotalMilliseconds);
                firstFrame = false;
            }
            StreamFrames.Add(1);
            if (root.TryGetProperty("isError", out var isError) && isError.GetBoolean())
            {
                throw new PlatformCapabilityException(
                    capability,
                    CapabilityErrorCode(root.TryGetProperty("failureCode", out var streamCode) ? streamCode.GetString() : null, root),
                    root.TryGetProperty("error", out var error) ? error.GetString() ?? "The streaming capability failed." : "The streaming capability failed.",
                    failureCode: root.TryGetProperty("failureCode", out var failureCode) ? failureCode.GetString() : null,
                    retryable: root.TryGetProperty("retryable", out var retryable) &&
                               retryable.ValueKind is JsonValueKind.True or JsonValueKind.False
                        ? retryable.GetBoolean()
                        : null);
            }
            if (root.TryGetProperty("structuredContent", out var structured) &&
                structured.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined)
                yield return structured.Clone();
            terminalSeen = root.TryGetProperty("hasMore", out var hasMore) && !hasMore.GetBoolean();
            if (terminalSeen)
                yield break;
        }
        if (!terminalSeen)
        {
            StreamFailures.Add(1, new KeyValuePair<string, object?>("reason", "missing_terminal"));
            throw new InvalidOperationException("The MCP capability stream ended without a terminal frame.");
        }
    }

    public async Task<IReadOnlyList<AgentToolDescriptor>> ListToolsAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await InvokeMethodAsync("tools/list", new { }, cancellationToken);
        var revision = result.TryGetProperty("_meta", out var meta) &&
                       meta.TryGetProperty("csweet", out var csweet) &&
                       csweet.TryGetProperty("grantRevision", out var revisionElement)
            ? revisionElement.GetInt64()
            : Session?.GrantRevision ?? 0;
        return result.GetProperty("tools").EnumerateArray().Select(tool =>
        {
            var toolMeta = tool.TryGetProperty("_meta", out var descriptorMeta) &&
                           descriptorMeta.TryGetProperty("csweet", out var descriptorCsweet)
                ? descriptorCsweet
                : default;
            return new AgentToolDescriptor(
                toolMeta.ValueKind == JsonValueKind.Object &&
                toolMeta.TryGetProperty("capability", out var capability)
                    ? capability.GetString() ?? tool.GetProperty("name").GetString()!
                    : tool.GetProperty("name").GetString()!,
                tool.GetProperty("name").GetString()!,
                tool.TryGetProperty("description", out var description) ? description.GetString() ?? string.Empty : string.Empty,
                tool.GetProperty("inputSchema").Clone(),
                tool.TryGetProperty("outputSchema", out var output) ? output.Clone() : null,
                revision,
                toolMeta.ValueKind != JsonValueKind.Object ||
                !toolMeta.TryGetProperty("modelVisible", out var modelVisible) ||
                modelVisible.GetBoolean());
        }).ToList();
    }

    private async IAsyncEnumerable<JsonElement> PollInferenceAsync(string name, JsonElement arguments,
        InferenceExecutionScope execution,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        var lease = execution.Lease;
        var started = await InvokeMethodAsync("csweet/llm/start", new { name, arguments,
            workId = lease.WorkId, attempt = lease.Attempt, leaseToken = lease.LeaseToken,
            key = Guid.NewGuid().ToString("N") }, token);
        var jobId = started.GetProperty("jobId").GetGuid();
        var completed = false;
        var cursor = 0;
        string? lastState = null;
        try
        {
            await execution.ReportStatusAsync("Received", token);
            while (!completed)
            {
                var result = await InvokeMethodAsync("csweet/llm/read", new { jobId, after = cursor }, token);
                execution.UpdateDeadline(result.GetProperty("workId").GetGuid(), result.GetProperty("workDeadline").GetDateTimeOffset());
                var state = result.GetProperty("state").GetString()!;
                if (state != lastState) { await execution.ReportStatusAsync(state, token); lastState = state; }
                var next = result.GetProperty("next").GetInt32();
                var chunks = result.GetProperty("chunks");
                if (next != cursor + chunks.GetArrayLength()) throw new InvalidOperationException("Invalid inference page cursor.");
                foreach (var chunk in chunks.EnumerateArray())
                {
                    if (!chunk.GetProperty("succeeded").GetBoolean())
                        throw InferenceFailure(chunk);
                    if (chunk.TryGetProperty("payload", out var payload) && payload.ValueKind == JsonValueKind.Object)
                        yield return payload.Clone();
                }
                cursor = next;
                completed = result.GetProperty("completed").GetBoolean();
                if (completed && result.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                    throw InferenceFailure(result);
                if (!completed && chunks.GetArrayLength() == 0) await Task.Delay(TimeSpan.FromSeconds(2), token);
            }
        }
        finally
        {
            if (!completed)
            {
                using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { await InvokeMethodAsync("csweet/llm/cancel", new { jobId }, cancel.Token); }
                catch (Exception) { /* Host abandons an unpolled job after 60 seconds. */ }
            }
        }
    }

    internal static PlatformCapabilityException InferenceFailure(JsonElement result) => new(
        PlatformCapabilities.LlmChatStream,
        CapabilityErrorCode(result.TryGetProperty("failureCode", out var failureCode) ? failureCode.GetString() : null, result),
        result.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String
            ? error.GetString()! : "Inference failed.",
        failureCode: result.TryGetProperty("failureCode", out var code) && code.ValueKind == JsonValueKind.String
            ? code.GetString() : null,
        retryable: result.TryGetProperty("retryable", out var retryable) && retryable.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? retryable.GetBoolean() : null);

    private async Task<JsonElement> InvokeMethodAsync(
        string method,
        object parameters,
        CancellationToken cancellationToken)
    {
        await RenewSessionIfNeededAsync(cancellationToken);
        using var request = CreateRequest(
            method,
            parameters,
            _accessToken ?? throw new InvalidOperationException("The MCP runtime session is not initialized."));
        using var response = await SendAsync(request, method, cancellationToken);
        return await ReadResultAsync(response, cancellationToken);
    }

    private async Task InvokeWithoutResultAsync(
        string method,
        object parameters,
        CancellationToken cancellationToken) =>
        _ = await InvokeMethodAsync(method, parameters, cancellationToken);

    private async Task RenewSessionIfNeededAsync(CancellationToken cancellationToken)
    {
        if (Session is null || Session.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
            return;
        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            if (Session.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
                return;
            using var request = CreateRequest(
                "csweet/session/renew",
                new { sessionId = Session.SessionId },
                _accessToken!);
            using var response = await SendAsync(request, "csweet/session/renew", cancellationToken);
            var result = await ReadResultAsync(response, cancellationToken);
            var meta = result.GetProperty("_meta").GetProperty("csweet");
            _accessToken = RequiredString(meta, "accessToken");
            Session = Session with
            {
                ExpiresAt = meta.GetProperty("expiresAt").GetDateTimeOffset(),
                GrantRevision = meta.GetProperty("grantRevision").GetInt64()
            };
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    private HttpRequestMessage CreateRequest(string method, object parameters, string token)
    {
        var payload = new
        {
            jsonrpc = "2.0",
            id = Interlocked.Increment(ref _requestId).ToString(),
            method,
            @params = parameters
        };
        var request = new HttpRequestMessage(HttpMethod.Post, _options.McpEndpoint)
        {
            Content = JsonContent.Create(payload, options: JsonOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", "2025-06-18");
        if (Session is not null)
            request.Headers.TryAddWithoutValidation("Mcp-Session-Id", Session.SessionId);
        request.Headers.TryAddWithoutValidation("X-CSweet-Runtime-Instance-Id", _options.RuntimeInstanceId);
        request.Headers.TryAddWithoutValidation("X-CSweet-Tick-Id", _options.TickId);
        return request;
    }

    internal TimeSpan ResolveRequestTimeout(string method) => method switch
    {
        "tools/call" => _capabilityRequestTimeout,
        // Long polling consumes time before claim preparation and delivery can begin.
        // Preserve a full control-response budget after the requested server wait;
        // otherwise a late claim can commit after the caller has already disconnected.
        // This does not extend the platform's work lease or replay a lost claim.
        "csweet/work/claim" => _controlRequestTimeout +
            TimeSpan.FromSeconds(Math.Clamp(_options.ClaimLongPollSeconds, 1, 25)),
        _ => _controlRequestTimeout
    };

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        string method,
        CancellationToken cancellationToken)
    {
        var timeout = ResolveRequestTimeout(method);
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCancellation.CancelAfter(timeout);
        try
        {
            var content = request.Content is null
                ? null
                : await request.Content.ReadAsByteArrayAsync(timeoutCancellation.Token);
            var contentHeaders = request.Content?.Headers
                .Select(header => new KeyValuePair<string, IEnumerable<string>>(header.Key, header.Value.ToArray()))
                .ToArray() ?? [];

            for (var attempt = 1; ; attempt++)
            {
                using var attemptRequest = CopyRequest(request, content, contentHeaders);
                HttpResponseMessage response;
                try
                {
                    response = await _http.SendAsync(attemptRequest, timeoutCancellation.Token);
                }
                catch (HttpRequestException exception) when (!timeoutCancellation.IsCancellationRequested)
                {
                    // A start key deduplicates an accepted job, and reads replay the same
                    // cursor. Lease renewal is also safe to repeat for the same authenticated
                    // attempt: the host rejects expired/revoked leases. Never replay arbitrary
                    // capability mutations or token rotations after an unknown outcome.
                    if (method is "csweet/llm/start" or "csweet/llm/read" or "csweet/work/renew" &&
                        IsConnectionInterruption(exception) && attempt < MaximumReplaySafeTransportAttempts)
                    {
                        _logger.LogWarning(
                            "The MCP broker connection interrupted '{Method}' ({RequestBytes} bytes). Retrying attempt {Attempt} of {MaximumAttempts} with the same request.",
                            method, content?.Length ?? 0, attempt + 1, MaximumReplaySafeTransportAttempts);
                        await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), timeoutCancellation.Token);
                        continue;
                    }
                    // Preserve bounded, payload-free evidence even when the guest log tail
                    // cannot retain the full exception stack.
                    throw new HttpRequestException(exception.HttpRequestError,
                        $"MCP broker transport failed during '{method}' ({content?.Length ?? 0} request bytes, {attempt} attempt(s)): " +
                        DescribeTransportFailure(exception), exception, exception.StatusCode);
                }
                if (method == "csweet/work/renew" &&
                    response.StatusCode is HttpStatusCode.InternalServerError or HttpStatusCode.RequestTimeout or
                        HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout &&
                    attempt < MaximumReplaySafeTransportAttempts)
                {
                    response.Dispose();
                    await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), timeoutCancellation.Token);
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.TooManyRequests ||
                    attempt >= MaximumRateLimitAttempts)
                    return response;

                var retryAfter = ResolveRetryDelay(response);
                response.Dispose();
                _logger.LogWarning(
                    "The MCP broker rate-limited '{Method}'. Retrying attempt {Attempt} of {MaximumAttempts} after {RetryDelay}.",
                    method,
                    attempt + 1,
                    MaximumRateLimitAttempts,
                    retryAfter);
                await Task.Delay(retryAfter, timeoutCancellation.Token);
            }
        }
        catch (OperationCanceledException exception) when (
            !cancellationToken.IsCancellationRequested &&
            timeoutCancellation.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"The MCP broker did not respond to '{method}' within {timeout.TotalSeconds:0} seconds.",
                exception);
        }
    }

    internal static bool IsConnectionInterruption(HttpRequestException exception) =>
        exception.StatusCode is null &&
        (exception.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.ResponseEnded ||
         exception.HttpRequestError == HttpRequestError.Unknown && exception.InnerException is IOException);

    private static string DescribeTransportFailure(HttpRequestException exception)
    {
        var cause = exception.GetBaseException();
        return cause is System.Net.Sockets.SocketException socket
            ? $"{exception.HttpRequestError}; {nameof(System.Net.Sockets.SocketException)} ({socket.SocketErrorCode})."
            : $"{exception.HttpRequestError}; {cause.GetType().Name}.";
    }
    private TimeSpan ResolveRetryDelay(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter?.Delta;
        if (retryAfter is null && response.Headers.RetryAfter?.Date is { } retryAt)
            retryAfter = retryAt - DateTimeOffset.UtcNow;
        return retryAfter.HasValue && retryAfter.Value > TimeSpan.Zero &&
               retryAfter.Value <= TimeSpan.FromSeconds(30)
            ? retryAfter.Value
            : _rateLimitRetryDelay;
    }

    private static HttpRequestMessage CopyRequest(
        HttpRequestMessage source,
        byte[]? content,
        IReadOnlyList<KeyValuePair<string, IEnumerable<string>>> contentHeaders)
    {
        var copy = new HttpRequestMessage(source.Method, source.RequestUri)
        {
            Version = source.Version,
            VersionPolicy = source.VersionPolicy
        };
        foreach (var header in source.Headers)
            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        if (content is null)
            return copy;
        copy.Content = new ByteArrayContent(content);
        foreach (var header in contentHeaders)
            copy.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        return copy;
    }

    private async Task<string> ReadWorkloadTokenAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.WorkloadTokenFile))
            throw new InvalidOperationException("CSweet:Agent:WorkloadTokenFile is required.");
        var token = (await File.ReadAllTextAsync(_options.WorkloadTokenFile, cancellationToken)).Trim();
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("The C-Sweet workload token file is empty.");
        return token;
    }

    private static async Task<JsonElement> ReadResultAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            var message = response.ReasonPhrase;
            if (response.Content.Headers.ContentLength is not 0)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (!string.IsNullOrWhiteSpace(body))
                {
                    try
                    {
                        using var errorDocument = JsonDocument.Parse(body);
                        var error = errorDocument.RootElement.TryGetProperty("error", out var value)
                            ? value
                            : errorDocument.RootElement;
                        if (error.ValueKind == JsonValueKind.Object &&
                            error.TryGetProperty("message", out var errorMessage))
                            message = errorMessage.GetString() ?? message;
                    }
                    catch (JsonException)
                    {
                        // Non-success response bodies are not required to use the MCP envelope.
                    }
                }
            }
            throw new HttpRequestException(
                $"The MCP service rejected the request: {message ?? response.StatusCode.ToString()}",
                null,
                response.StatusCode);
        }

        var document = await response.Content.ReadFromJsonAsync<JsonDocument>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("The MCP service returned an empty response.");
        using (document)
        {
            var root = document.RootElement;
            var hasError = root.TryGetProperty("error", out var error);
            if (hasError)
            {
                var message = error.ValueKind == JsonValueKind.Object &&
                              error.TryGetProperty("message", out var errorMessage)
                    ? errorMessage.GetString()
                    : response.ReasonPhrase;
                throw new InvalidOperationException($"The MCP service rejected the request: {message}");
            }
            return root.GetProperty("result").Clone();
        }
    }

    private static AgentWorkLease ParseWork(JsonElement work) => new(
        work.GetProperty("workId").GetGuid(),
        work.GetProperty("attempt").GetInt32(),
        Enum.Parse<AgentWorkKind>(RequiredString(work, "kind"), ignoreCase: true),
        RequiredString(work, "name"),
        work.GetProperty("payload").Clone(),
        RequiredString(work, "leaseToken"),
        work.GetProperty("leaseExpiresAt").GetDateTimeOffset(),
        work.GetProperty("deadline").GetDateTimeOffset(),
        work.TryGetProperty("eventId", out var eventId) &&
        eventId.ValueKind is not JsonValueKind.Null
            ? eventId.GetGuid()
            : null,
        work.TryGetProperty("correlationId", out var correlationId) ? correlationId.GetString() : null)
    {
        Resources = work.TryGetProperty("resources", out var resources) && resources.ValueKind == JsonValueKind.Object
            ? resources.Deserialize<WorkloadResources>(JsonOptions) : null
    };

    private static string RequiredString(JsonElement element, string name) =>
        element.GetProperty(name).GetString()
        ?? throw new InvalidOperationException($"The MCP response omitted '{name}'.");

    private static string? ReadToolText(JsonElement result)
    {
        if (!result.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return null;
        return content.EnumerateArray()
            .FirstOrDefault(x => x.TryGetProperty("type", out var type) && type.GetString() == "text")
            .TryGetProperty("text", out var text)
            ? text.GetString()
            : null;
    }

    private static PlatformCapabilityErrorCode CapabilityErrorCode(string? failureCode, JsonElement result)
    {
        // Hosts have emitted both enum names and platform.capability.* metadata.
        // Preserve domain failures so author callbacks can reread and merge conflicts.
        var code = failureCode;
        if (string.IsNullOrWhiteSpace(code) &&
            result.TryGetProperty("structuredContent", out var payload) && payload.ValueKind == JsonValueKind.Object &&
            payload.TryGetProperty("code", out var payloadCode) && payloadCode.ValueKind == JsonValueKind.String)
            code = payloadCode.GetString();
        return code switch
        {
            "Denied" or "platform.capability.denied" => PlatformCapabilityErrorCode.Denied,
            "Unavailable" or "platform.capability.unavailable" => PlatformCapabilityErrorCode.Unavailable,
            "NotFound" or "platform.capability.not_found" => PlatformCapabilityErrorCode.NotFound,
            "Conflict" or "platform.capability.conflict" => PlatformCapabilityErrorCode.Conflict,
            "ValidationFailed" or "platform.capability.validation_failed" => PlatformCapabilityErrorCode.ValidationFailed,
            "ApprovalRequired" or "platform.capability.approval_required" => PlatformCapabilityErrorCode.ApprovalRequired,
            "BudgetExceeded" or "platform.capability.budget_exceeded" => PlatformCapabilityErrorCode.BudgetExceeded,
            "Unknown" or "platform.capability.unknown" => PlatformCapabilityErrorCode.Unknown,
            _ => PlatformCapabilityErrorCode.Unavailable
        };
    }

    private static string? ReadContractViolation(JsonElement result) =>
        result.TryGetProperty("_meta", out var meta) && meta.ValueKind == JsonValueKind.Object &&
        meta.TryGetProperty("csweet", out var csweet) && csweet.ValueKind == JsonValueKind.Object &&
        csweet.TryGetProperty("contractViolation", out var violation) && violation.ValueKind == JsonValueKind.Object
            ? violation.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
                ? message.GetString()
                : PlatformCapabilityResult.ContractViolationCode
            : null;

    private static (string? Code, bool? Retryable) ReadFailureMetadata(JsonElement result)
    {
        if (!result.TryGetProperty("_meta", out var meta) ||
            !meta.TryGetProperty("csweet", out var csweet) ||
            csweet.ValueKind != JsonValueKind.Object)
            return (null, null);
        return (
            csweet.TryGetProperty("failureCode", out var code) ? code.GetString() : null,
            csweet.TryGetProperty("retryable", out var retryable) &&
            retryable.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? retryable.GetBoolean()
                : null);
    }

    public ValueTask DisposeAsync()
    {
        _accessToken = null;
        Session = null;
        _sessionGate.Dispose();
        _logger.LogDebug("Disposed the C-Sweet MCP runtime client.");
        return Interlocked.Exchange(ref _gitForwarder, null)?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}
