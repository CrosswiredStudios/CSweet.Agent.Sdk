using CSweet.Agent.Contracts.Packaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace CSweet.Agent.SDK.Tests;

public sealed class McpAgentRuntimeClientTests
{
    [Theory]
    [InlineData(-1, 1)]
    [InlineData(10, 10)]
    [InlineData(99, 25)]
    public async Task Claim_budget_uses_the_same_bounded_poll_as_the_wire_request(int configured, int expected)
    {
        await using var fixture = await StreamingFixture.CreateAsync(null, claimLongPollSeconds: configured);
        Assert.Equal(TimeSpan.FromSeconds(2 + expected), fixture.Client.ResolveRequestTimeout("csweet/work/claim"));
    }

    [Fact]
    public async Task Claim_reserves_control_response_budget_after_the_server_poll()
    {
        await using var fixture = await StreamingFixture.CreateAsync(null,
            controlTimeout: TimeSpan.FromMilliseconds(50), claimLongPollSeconds: 1);
        fixture.Handler.ControlAsync = async (method, _, token) =>
        {
            Assert.Equal("csweet/work/claim", method);
            // A late claim response may exceed the ordinary control deadline while
            // remaining within the poll plus response deadline. Never replay it.
            await Task.Delay(150, token);
            return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"work\":null}}") };
        };
        Assert.Null(await fixture.Client.ClaimAsync(1, default));
        Assert.Equal(TimeSpan.FromMilliseconds(1050), fixture.Client.ResolveRequestTimeout("csweet/work/claim"));
        Assert.Equal(TimeSpan.FromMilliseconds(50), fixture.Client.ResolveRequestTimeout("csweet/work/renew"));
        Assert.Equal(TimeSpan.FromSeconds(2), fixture.Client.ResolveRequestTimeout("tools/call"));
    }

    [Fact]
    public async Task Claim_timeout_remains_bounded_and_does_not_replay_unknown_claim()
    {
        await using var fixture = await StreamingFixture.CreateAsync(null,
            controlTimeout: TimeSpan.FromMilliseconds(50), claimLongPollSeconds: 1);
        var calls = 0;
        fixture.Handler.ControlAsync = async (_, _, token) =>
        {
            calls++;
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("Unreachable");
        };
        await Assert.ThrowsAsync<TimeoutException>(() => fixture.Client.ClaimAsync(1, default));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Claim_preserves_caller_cancellation()
    {
        await using var fixture = await StreamingFixture.CreateAsync(null);
        fixture.Handler.ControlAsync = async (_, _, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("Unreachable");
        };
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Client.ClaimAsync(1, cancellation.Token));
    }

    [Theory]
    [InlineData(0, 2, true)] // Lost response, then recovery.
    [InlineData(503, 2, true)]
    [InlineData(500, 2, true)] // #19: heartbeat collided with progress.
    [InlineData(500, 4, false)]
    [InlineData(408, 3, true)]
    [InlineData(0, 10, false)] // Exhaust bounded retries.
    [InlineData(403, 2, false)] // Revocation is never retried.
    public async Task Heartbeat_retries_only_transient_failures_with_the_same_attempt(int status, int succeedAt, bool succeeds)
    {
        await using var fixture = await StreamingFixture.CreateAsync(null);
        var bodies = new List<string>();
        fixture.Handler.Control = (method, body) =>
        {
            Assert.Equal("csweet/work/renew", method);
            bodies.Add(body);
            if (bodies.Count < succeedAt)
            {
                if (status == 0) throw new HttpRequestException(HttpRequestError.ResponseEnded);
                return new HttpResponseMessage((HttpStatusCode)status);
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = JsonContent.Create(new { result = new { leaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(3) } }) };
        };
        var lease = new AgentWorkLease(Guid.NewGuid(), 2, AgentWorkKind.Capability, "test",
            JsonSerializer.SerializeToElement(new { }), "test-lease", DateTimeOffset.UtcNow.AddMinutes(3),
            DateTimeOffset.UtcNow.AddMinutes(30), null, null);
        if (succeeds) await fixture.Client.RenewWorkAsync(lease, default);
        else await Assert.ThrowsAsync<HttpRequestException>(() => fixture.Client.RenewWorkAsync(lease, default));
        var expected = status == 403 ? 1 : succeeds ? succeedAt : 3;
        Assert.Equal(expected, bodies.Count);
        Assert.All(bodies, body => Assert.Equal(bodies[0], body));
        await Assert.ThrowsAsync<TimeoutException>(() =>
            fixture.Client.RenewWorkAsync(lease with { LeaseExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1) }, default));
        Assert.Equal(expected, bodies.Count);
    }

    [Theory]
    [InlineData("Conflict", PlatformCapabilityErrorCode.Conflict)]
    [InlineData("platform.capability.conflict", PlatformCapabilityErrorCode.Conflict)]
    [InlineData("Denied", PlatformCapabilityErrorCode.Denied)]
    [InlineData("platform.capability.denied", PlatformCapabilityErrorCode.Denied)]
    [InlineData("NotFound", PlatformCapabilityErrorCode.NotFound)]
    [InlineData("platform.capability.not_found", PlatformCapabilityErrorCode.NotFound)]
    [InlineData("ValidationFailed", PlatformCapabilityErrorCode.ValidationFailed)]
    [InlineData("platform.capability.validation_failed", PlatformCapabilityErrorCode.ValidationFailed)]
    [InlineData("ApprovalRequired", PlatformCapabilityErrorCode.ApprovalRequired)]
    [InlineData("platform.capability.approval_required", PlatformCapabilityErrorCode.ApprovalRequired)]
    [InlineData("BudgetExceeded", PlatformCapabilityErrorCode.BudgetExceeded)]
    [InlineData("platform.capability.budget_exceeded", PlatformCapabilityErrorCode.BudgetExceeded)]
    [InlineData("platform.capability.unavailable", PlatformCapabilityErrorCode.Unavailable)]
    [InlineData("custom.failure", PlatformCapabilityErrorCode.Unavailable)]
    [InlineData(null, PlatformCapabilityErrorCode.Unavailable)]
    public async Task InvokeAsync_PreservesTypedFailuresAndRetryMetadata(string? code, PlatformCapabilityErrorCode expected)
    {
        var result = new { isError = true, content = new[] { new { type = "text", text = "State changed." } },
            _meta = new { csweet = new { failureCode = code, retryable = false } } };
        await using var fixture = await StreamingFixture.CreateAsync(null, result);
        var error = await Assert.ThrowsAsync<PlatformCapabilityException>(() =>
            fixture.Client.InvokeAsync("test.stream.v1", JsonSerializer.SerializeToElement(new { })));
        Assert.Equal(expected, error.Code);
        Assert.Equal(code, error.FailureCode);
        Assert.False(error.Retryable);
        Assert.Equal("State changed.", error.Message);
        Assert.Equal(1, fixture.Handler.NonStreamingCalls);
    }

    [Fact]
    public async Task InvokeAsync_LegacyPayloadConflictReachesAuthorRecoveryCatch()
    {
        await using var fixture = await StreamingFixture.CreateAsync(null,
            new { isError = true, structuredContent = new { code = "Conflict", message = "State changed." } });
        var recovered = false;
        try { await fixture.Client.InvokeAsync("test.stream.v1", JsonSerializer.SerializeToElement(new { })); }
        catch (PlatformCapabilityException error) when (error.Code == PlatformCapabilityErrorCode.Conflict)
        { recovered = true; }
        Assert.True(recovered);
    }

    [Theory]
    [InlineData("Conflict")]
    [InlineData("platform.capability.conflict")]
    public async Task InvokeStreamingAsync_PreservesTypedConflict(string code)
    {
        var frame = JsonSerializer.Serialize(new { sequence = 0, isError = true, hasMore = false,
            error = "State changed.", failureCode = code, retryable = false });
        await using var fixture = await StreamingFixture.CreateAsync($"data: {frame}\n\n");
        var error = await Assert.ThrowsAsync<PlatformCapabilityException>(async () =>
        {
            await foreach (var _ in fixture.Client.InvokeStreamingAsync("test.stream.v1", JsonSerializer.SerializeToElement(new { }))) { }
        });
        Assert.Equal(PlatformCapabilityErrorCode.Conflict, error.Code);
        Assert.Equal(code, error.FailureCode);
        Assert.False(error.Retryable);
    }

    [Fact]
    public async Task InitializeAsync_HungBrokerRequestFailsWithinConfiguredBoundary()
    {
        var tokenPath = Path.GetTempFileName();
        await File.WriteAllTextAsync(tokenPath, "workload-token");
        try
        {
            using var http = new HttpClient(new HangingHandler());
            await using var client = new McpAgentRuntimeClient(
                http,
                Options.Create(new AgentRuntimeOptions
                {
                    McpEndpoint = "http://agenthost/mcp",
                    WorkloadTokenFile = tokenPath,
                    InstallationId = Guid.NewGuid().ToString(),
                    BusinessId = Guid.NewGuid().ToString(),
                    RuntimeInstanceId = Guid.NewGuid().ToString(),
                    TickId = Guid.NewGuid().ToString()
                }),
                NullLogger<McpAgentRuntimeClient>.Instance,
                TimeSpan.FromMilliseconds(50),
                TimeSpan.FromMilliseconds(50));

            var exception = await Assert.ThrowsAsync<TimeoutException>(() =>
                client.InitializeAsync(Manifest(), CancellationToken.None));

            Assert.Contains("initialize", exception.Message);
            Assert.Contains("MCP broker did not respond", exception.Message);
        }
        finally
        {
            File.Delete(tokenPath);
        }
    }

    [Fact]
    public async Task InitializeAsync_RateLimitRetriesAndDoesNotClassifyEmptyBodyAsInvalidJson()
    {
        var tokenPath = Path.GetTempFileName();
        await File.WriteAllTextAsync(tokenPath, "workload-token");
        try
        {
            var handler = new RateLimitedHandler(succeedOnAttempt: 3);
            using var http = new HttpClient(handler);
            await using var client = new McpAgentRuntimeClient(
                http,
                Options.Create(new AgentRuntimeOptions
                {
                    McpEndpoint = "http://agenthost/mcp",
                    WorkloadTokenFile = tokenPath,
                    InstallationId = Guid.NewGuid().ToString(),
                    BusinessId = Guid.NewGuid().ToString(),
                    RuntimeInstanceId = Guid.NewGuid().ToString(),
                    TickId = Guid.NewGuid().ToString()
                }),
                NullLogger<McpAgentRuntimeClient>.Instance,
                TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(2),
                TimeSpan.FromMilliseconds(1));

            var session = await client.InitializeAsync(Manifest(), CancellationToken.None);

            Assert.Equal("session-1", session.SessionId);
            Assert.Equal(3, handler.Attempts);
        }
        finally
        {
            File.Delete(tokenPath);
        }
    }

    [Fact]
    public async Task InitializeAsync_ExhaustedRateLimitIsRetryableTransportFailure()
    {
        var tokenPath = Path.GetTempFileName();
        await File.WriteAllTextAsync(tokenPath, "workload-token");
        try
        {
            using var http = new HttpClient(new RateLimitedHandler(succeedOnAttempt: int.MaxValue));
            await using var client = new McpAgentRuntimeClient(
                http,
                Options.Create(new AgentRuntimeOptions
                {
                    McpEndpoint = "http://agenthost/mcp",
                    WorkloadTokenFile = tokenPath,
                    InstallationId = Guid.NewGuid().ToString(),
                    BusinessId = Guid.NewGuid().ToString(),
                    RuntimeInstanceId = Guid.NewGuid().ToString(),
                    TickId = Guid.NewGuid().ToString()
                }),
                NullLogger<McpAgentRuntimeClient>.Instance,
                TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(2),
                TimeSpan.FromMilliseconds(1));

            var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
                client.InitializeAsync(Manifest(), CancellationToken.None));
            var failure = AgentRuntimeWorker<TestAgent>.DescribeFailure(exception, Guid.Empty);

            Assert.Equal(HttpStatusCode.TooManyRequests, exception.StatusCode);
            Assert.Contains("code=runtime.rate_limited;retryable=true", failure, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(tokenPath);
        }
    }

    [Fact]
    public async Task InvokeStreamingAsync_preserves_frames_and_rejects_out_of_order_sequences()
    {
        var ordered = string.Join('\n',
            "event: capability", "data: {\"sequence\":0,\"hasMore\":true,\"structuredContent\":{\"text\":\"first\"}}", "",
            "event: capability", "data: {\"sequence\":0,\"hasMore\":true,\"structuredContent\":{\"text\":\"duplicate\"}}", "",
            "event: capability", "data: {\"sequence\":1,\"hasMore\":false,\"structuredContent\":{\"text\":\"second\"}}", "", "");
        await using (var fixture = await StreamingFixture.CreateAsync(ordered))
        {
            var values = new List<JsonElement>();
            await foreach (var value in fixture.Client.InvokeStreamingAsync("test.stream.v1", JsonSerializer.SerializeToElement(new { })))
                values.Add(value);
            Assert.Equal(["first", "second"], values.Select(value => value.GetProperty("text").GetString()));
        }

        var malformed = string.Join('\n',
            "data: {\"sequence\":1,\"hasMore\":false,\"structuredContent\":{}}", "", "");
        await using (var fixture = await StreamingFixture.CreateAsync(malformed))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await foreach (var _ in fixture.Client.InvokeStreamingAsync("test.stream.v1", JsonSerializer.SerializeToElement(new { }))) { }
            });
        }
    }

    [Fact]
    public async Task InvokeStreamingAsync_falls_back_when_old_host_does_not_support_stream_method()
    {
        await using var fixture = await StreamingFixture.CreateAsync(streamBody: null);
        var values = new List<JsonElement>();

        await foreach (var value in fixture.Client.InvokeStreamingAsync("test.stream.v1", JsonSerializer.SerializeToElement(new { })))
            values.Add(value);

        Assert.Single(values);
        Assert.Equal("fallback", values[0].GetProperty("text").GetString());
        Assert.Equal(1, fixture.Handler.NonStreamingCalls);
    }

    [Fact]
    public void ConnectionRetryClassificationExcludesRejectionsAndNonTransportFailures()
    {
        Assert.True(McpAgentRuntimeClient.IsConnectionInterruption(
            new HttpRequestException(HttpRequestError.ConnectionError)));
        Assert.True(McpAgentRuntimeClient.IsConnectionInterruption(
            new HttpRequestException(HttpRequestError.ResponseEnded)));
        Assert.True(McpAgentRuntimeClient.IsConnectionInterruption(
            new HttpRequestException("Error while copying content to a stream.", new IOException())));
        Assert.False(McpAgentRuntimeClient.IsConnectionInterruption(
            new HttpRequestException(HttpRequestError.ConnectionError, statusCode: HttpStatusCode.Forbidden)));
        Assert.False(McpAgentRuntimeClient.IsConnectionInterruption(
            new HttpRequestException(HttpRequestError.SecureConnectionError)));
        Assert.False(McpAgentRuntimeClient.IsConnectionInterruption(
            new HttpRequestException("Serialization failed", new ObjectDisposedException("document"))));
    }
    private static AgentManifest Manifest() => new()
    {
        Id = "com.example.timeout-test",
        Name = "Timeout Test",
        Version = "1.0.0",
        Publisher = new AgentPublisher("example", "Example"),
        Runtime = new AgentRuntimeManifest(),
        Protocol = new AgentProtocolManifest("2.0", "2.0")
    };

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("The cancellation token should end the simulated request.");
        }
    }

    private sealed class RateLimitedHandler(int succeedOnAttempt) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Attempts++;
            if (Attempts < succeedOnAttempt)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Content = new ByteArrayContent([])
                });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    result = new
                    {
                        _meta = new
                        {
                            csweet = new
                            {
                                accessToken = "session-token",
                                expiresAt = DateTimeOffset.UtcNow.AddMinutes(10),
                                sessionId = "session-1",
                                grantRevision = 1
                            }
                        }
                    }
                }), Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class TestAgent : CSweetAgentBase
    {
        public override string AgentId => "com.example.failure-test";
        public override string Version => "1.0.0";
    }

    internal sealed class StreamingFixture : IAsyncDisposable
    {
        private readonly string _tokenPath;
        private readonly HttpClient _http;

        private StreamingFixture(string tokenPath, HttpClient http, McpAgentRuntimeClient client, ScriptedHandler handler)
        {
            _tokenPath = tokenPath;
            _http = http;
            Client = client;
            Handler = handler;
        }

        public McpAgentRuntimeClient Client { get; }
        public ScriptedHandler Handler { get; }

        public static async Task<StreamingFixture> CreateAsync(string? streamBody, object? toolResult = null,
            TimeSpan? controlTimeout = null, int claimLongPollSeconds = 25)
        {
            var tokenPath = Path.GetTempFileName();
            await File.WriteAllTextAsync(tokenPath, "workload-token");
            var handler = new ScriptedHandler(streamBody, toolResult);
            var http = new HttpClient(handler);
            var client = new McpAgentRuntimeClient(
                http,
                Options.Create(new AgentRuntimeOptions
                {
                    McpEndpoint = "http://agenthost/mcp",
                    ClaimLongPollSeconds = claimLongPollSeconds,
                    WorkloadTokenFile = tokenPath,
                    InstallationId = Guid.NewGuid().ToString(),
                    BusinessId = Guid.NewGuid().ToString(),
                    RuntimeInstanceId = Guid.NewGuid().ToString(),
                    TickId = Guid.NewGuid().ToString()
                }),
                NullLogger<McpAgentRuntimeClient>.Instance,
                controlTimeout ?? TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(2));
            await client.InitializeAsync(Manifest(), CancellationToken.None);
            return new StreamingFixture(tokenPath, http, client, handler);
        }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            _http.Dispose();
            File.Delete(_tokenPath);
        }
    }

    internal sealed class ScriptedHandler(string? streamBody, object? toolResult = null) : HttpMessageHandler
    {
        public int NonStreamingCalls { get; private set; }
        public Func<string, string, HttpResponseMessage>? Control { get; set; }
        public Func<string, string, CancellationToken, Task<HttpResponseMessage>>? ControlAsync { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var requestJson = await request.Content!.ReadAsStringAsync(cancellationToken);
            var method = JsonDocument.Parse(requestJson).RootElement.GetProperty("method").GetString();
            if (ControlAsync is not null) return await ControlAsync(method!, requestJson, cancellationToken);
            if (Control is not null) return Control(method!, requestJson);
            if (method == "initialize")
                return JsonResponse(new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    result = new
                    {
                        _meta = new
                        {
                            csweet = new
                            {
                                accessToken = "session-token",
                                expiresAt = DateTimeOffset.UtcNow.AddMinutes(10),
                                sessionId = "session-1",
                                grantRevision = 1
                            }
                        }
                    }
                });
            if (method == "tools/list")
                return JsonResponse(new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    result = new
                    {
                        tools = new[]
                        {
                            new
                            {
                                name = "test_stream",
                                description = "test",
                                inputSchema = new { type = "object" },
                                _meta = new { csweet = new { capability = "test.stream.v1", modelVisible = true } }
                            }
                        }
                    }
                });
            if (method == "csweet/tools/call-stream")
            {
                if (streamBody is null)
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(streamBody, Encoding.UTF8, "text/event-stream")
                };
            }
            if (method == "tools/call")
            {
                NonStreamingCalls++;
                return JsonResponse(new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    result = toolResult ?? new { isError = false, structuredContent = new { text = "fallback" } }
                });
            }
            throw new InvalidOperationException($"Unexpected MCP method {method}.");
        }

        private static HttpResponseMessage JsonResponse(object value) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
        };
    }
}
