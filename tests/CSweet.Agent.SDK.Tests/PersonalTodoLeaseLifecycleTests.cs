using System.Runtime.CompilerServices;
using System.Text.Json;
using CSweet.Agent.Contracts.Packaging;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CSweet.Agent.SDK.Tests;

public sealed class PersonalTodoLeaseLifecycleTests
{
    [Fact, Trait("Category", "AgentHarness")]
    public async Task Ticket19_renewal_500_preserves_the_original_lease_and_one_completion()
    {
        await using var broker = await McpAgentRuntimeClientTests.StreamingFixture.CreateAsync(null);
        var requests = new List<string>();
        broker.Handler.Control = (method, body) =>
        {
            Assert.Equal("csweet/work/renew", method);
            requests.Add(body);
            return requests.Count == 1 ? new(System.Net.HttpStatusCode.InternalServerError) :
                new(System.Net.HttpStatusCode.OK) { Content = System.Net.Http.Json.JsonContent.Create(
                    new { result = new { leaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(3) } }) };
        };
        await RunWorkerAsync(false, false, broker.Client);
        Assert.Equal(2, requests.Count);
        Assert.Equal(requests[0], requests[1]);
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(503, true)]
    [InlineData(403, false)]
    public void Renewal_diagnostic_is_safe_and_preserves_revocation(int status, bool retry)
    {
        var failure = AgentRuntimeWorker<TestAgent>.DescribeRenewalFailure(
            new HttpRequestException("private reply", null, (System.Net.HttpStatusCode)status));
        Assert.Equal($"agent-failure:v1;code=runtime.lease_renewal;retryable={retry.ToString().ToLowerInvariant()};httpStatus={status}", failure);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public Task StartupWaitsForDurableDeliveryThenRunsPersonalWorkWithProgressAndInferenceScope(bool replacement, bool firstProgressFails) =>
        RunWorkerAsync(replacement, firstProgressFails);

    private static async Task RunWorkerAsync(bool replacement, bool firstProgressFails, McpAgentRuntimeClient? broker = null)
    {
        var path = Path.GetTempFileName();
        await File.WriteAllTextAsync(path, """
        {
          "manifestVersion":"2.0","kind":"agent","id":"com.example.recovery",
          "name":"Recovery","version":"1.0.0","publisher":{"id":"example","name":"Example"},
          "rolePolicy":{"profile":"individual-contributor.v1","declaredRoleKeys":["software-developer"]},
          "runtime":{"type":"dotnet-project","projectPath":"src/Example.csproj","targetFramework":"net10.0","defaultActivationMode":"OnDemand"},
          "protocol":{"minimumVersion":"2.0","maximumVersion":"2.x"},
          "provides":[],"requires":[{"name":"work.personal-todo.claim.v1"}],
          "events":{"subscribes":["com.csweet.work.personal-todo.available.v1"]}
        }
        """);
        // Use the published constant so this test exercises the real startup subscription.
        var manifest = await File.ReadAllTextAsync(path);
        await File.WriteAllTextAsync(path, manifest.Replace("work.personal-todo.claim.v1", PersonalTodoCapabilities.Claim));
        await using var transport = new Transport(replacement, firstProgressFails, broker);
        var agent = new TestAgent { WaitForRenewal = broker is null ? null : transport.Renewed.Task };
        using var worker = new AgentRuntimeWorker<TestAgent>(agent, transport,
            new AgentPlatformAccessor(), Options.Create(new AgentRuntimeOptions { ManifestPath = path, LeaseRenewalSeconds = 5 }),
            NullLogger<AgentRuntimeWorker<TestAgent>>.Instance);
        try
        {
            await worker.StartAsync(default);
            await transport.WaitingForDelivery.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(0, transport.PersonalClaims);
            transport.DeliveryAvailable.TrySetResult();
            await transport.Finished.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(1, transport.LeaseCompletions);
            Assert.Empty(transport.Failures);
            Assert.Equal(1, transport.CompletedItems);
            Assert.Equal(1, transport.InferenceCalls);
            Assert.Equal(new long[] { 1, 2 }, transport.ProgressSequences);
            // A report the platform did not accept does not use up its number (QFN Games, 2026-11-11).
            Assert.Equal(firstProgressFails ? new long[] { 1, 1, 2 } : new long[] { 1, 2 }, transport.AttemptedSequences);
            if (!replacement && !firstProgressFails)
                await AssertStandaloneCompletionMatchesAsync(transport);
            var failure = await Assert.ThrowsAsync<PlatformCapabilityException>(() => agent.RetainedContext!.Platform.ReadBusinessProfileAsync());
            Assert.Equal("agent.context_ended", failure.FailureCode);
            Assert.False(failure.Retryable);
            var progressFailure = await Assert.ThrowsAsync<PlatformCapabilityException>(() => agent.RetainedContext!.ReportProgressAsync(new { late = true }));
            Assert.Equal("agent.context_ended", progressFailure.FailureCode);
            Assert.Equal(new long[] { 1, 2 }, transport.ProgressSequences);
        }
        finally
        {
            await worker.StopAsync(default);
            File.Delete(path);
        }
    }

    private static async Task AssertStandaloneCompletionMatchesAsync(Transport worker)
    {
        PersonalTodoItem? ready = worker.Item;
        CompletePersonalTodoItemRequest? completion = null;
        var runtime = new AgentTestRuntime()
            .RegisterCapability<ClaimPersonalTodoItemRequest, PersonalTodoClaim>(PersonalTodoCapabilities.Claim,
                (_, _) => Task.FromResult(new PersonalTodoClaim(Interlocked.Exchange(ref ready, null))))
            .RegisterCapability<CompletePersonalTodoItemRequest, PersonalTodoItem>(PersonalTodoCapabilities.Complete,
                (request, _) => { completion = request; return Task.FromResult(worker.Item); })
            .RegisterCapability<JsonElement, JsonElement>(PlatformCapabilities.LlmChatStream,
                (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { text = "Implemented" })));

        var result = await new AgentTestHost(new TestAgent(), runtime).DeliverEventAsync(
            PersonalTodoEvents.Available, new { }, worker.EventId);
        Assert.True(result.Succeeded);
        Assert.NotNull(worker.Completion);
        Assert.Equal(worker.Completion, completion);
        Assert.Equal(["coding", "tested"], runtime.Progress.Select(value => value.GetProperty("stage").GetString()));
    }

    private sealed class TestAgent : CSweetAgentBase
    {
        public AgentRuntimeContext? RetainedContext;
        public Task? WaitForRenewal { get; init; }
        public override string AgentId => "com.example.recovery";
        public override string Version => "1.0.0";
        public override async Task<PersonalTodoResult> HandlePersonalTodoAsync(
            PersonalTodoItem item, AgentRuntimeContext context, CancellationToken cancellationToken)
        {
            RetainedContext = context;
            // A failed report is retried once, as an agent that keeps its telemetry would.
            try { await context.ReportProgressAsync(new { stage = "coding" }, cancellationToken); }
            catch (HttpRequestException) { await context.ReportProgressAsync(new { stage = "coding" }, cancellationToken); }
            if (WaitForRenewal is not null) await WaitForRenewal.WaitAsync(cancellationToken);
            using var client = context.CreateChatClient(new(Guid.NewGuid(), "test-model"));
            var response = await client.GetResponseAsync("Build the application", cancellationToken: cancellationToken);
            Assert.Equal("Implemented", response.Text);
            await context.ReportProgressAsync(new { stage = "tested" }, cancellationToken);
            return PersonalTodoResult.Completed("Built and tested");
        }
    }

    private sealed class Transport(bool replacement, bool firstProgressFails, McpAgentRuntimeClient? broker) : IAgentRuntimeTransport
    {
        public TaskCompletionSource Renewed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<long> AttemptedSequences { get; } = [];
        public TaskCompletionSource WaitingForDelivery { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource DeliveryAvailable { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> Failures { get; } = [];
        public List<long> ProgressSequences { get; } = [];
        public int PersonalClaims, CompletedItems, InferenceCalls;
        public int LeaseCompletions;
        public Guid EventId => eventId;
        public PersonalTodoItem Item => item;
        public CompletePersonalTodoItemRequest? Completion { get; private set; }
        private bool delivered;
        private readonly Guid eventId = Guid.NewGuid();
        private readonly Guid workId = Guid.NewGuid();
        private readonly PersonalTodoItem item = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Daniel", "Build an application", "", PersonalTodoStatuses.Running, WorkPriorities.Medium,
            1024, 1, null, null, null, [], null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        public AgentRuntimeSession? Session { get; private set; }
        public Task<AgentRuntimeSession> InitializeAsync(AgentManifest manifest, CancellationToken ct) =>
            Task.FromResult(Session = new("session", DateTimeOffset.UtcNow.AddHours(1), 1, null, null));
        public async Task<AgentWorkLease?> ClaimAsync(int maximumItems, CancellationToken ct)
        {
            WaitingForDelivery.TrySetResult();
            await DeliveryAvailable.Task.WaitAsync(ct);
            if (delivered) { await Task.Delay(Timeout.Infinite, ct); return null; }
            delivered = true;
            return new(workId, 1, AgentWorkKind.Event, PersonalTodoEvents.Available,
                JsonSerializer.SerializeToElement(new { }), "lease", DateTimeOffset.UtcNow.AddMinutes(1),
                DateTimeOffset.UtcNow.AddHours(1), eventId, null)
            { Resources = replacement ? new(8192, 16384, 1, ResumeWorkItemId: item.Id) : null };
        }
        public Task<JsonElement> InvokeAsync(string capability, JsonElement arguments, CancellationToken cancellationToken = default)
        {
            Assert.Equal(workId, InferenceExecutionScope.Current?.Lease.WorkId);
            if (capability == PersonalTodoCapabilities.Read)
                return Task.FromResult(JsonSerializer.SerializeToElement(new PersonalTodoDirectory([
                    new(item.BoardId, item.OwnerOrganizationUserId, "Daniel", null, null, 1, CompletedItems > 0 ? [item with { Status = PersonalTodoStatuses.Completed }] : [item])], item.OwnerOrganizationUserId), new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            Assert.Equal(eventId, arguments.GetProperty("eventId").GetGuid());
            if (replacement && capability == PersonalTodoCapabilities.Claim) Assert.Equal(item.Id, arguments.GetProperty("itemId").GetGuid());
            object result = capability switch
            {
                var c when c == PersonalTodoCapabilities.Claim => new PersonalTodoClaim(PersonalClaims++ == 0 ? item : null),
                var c when c == PersonalTodoCapabilities.Complete => CompleteItem(arguments),
                _ => throw new InvalidOperationException("Unexpected capability: " + capability)
            };
            return Task.FromResult(JsonSerializer.SerializeToElement(result, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        }
        private PersonalTodoItem CompleteItem(JsonElement arguments)
        {
            Completion = arguments.Deserialize<CompletePersonalTodoItemRequest>(CSweetAgentBase.SerializerOptions);
            CompletedItems++;
            return item;
        }
        public async IAsyncEnumerable<JsonElement> InvokeStreamingAsync(string capability, JsonElement arguments,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Assert.Equal(PlatformCapabilities.LlmChatStream, capability);
            Assert.Equal(workId, InferenceExecutionScope.Current?.Lease.WorkId);
            InferenceCalls++;
            await Task.Yield();
            yield return JsonSerializer.SerializeToElement(new { text = "Implemented" });
        }
        public Task ReportProgressAsync(AgentWorkLease lease, long sequence, JsonElement value, CancellationToken ct)
        {
            Assert.Equal(workId, lease.WorkId);
            AttemptedSequences.Add(sequence);
            if (firstProgressFails && AttemptedSequences.Count == 1)
                throw new HttpRequestException("The MCP service rejected the request: Internal Server Error");
            ProgressSequences.Add(sequence);
            return Task.CompletedTask;
        }
        public async Task<DateTimeOffset> RenewWorkAsync(AgentWorkLease lease, CancellationToken ct)
        {
            Assert.Equal(workId, lease.WorkId);
            Assert.Equal(1, lease.Attempt);
            var expiry = broker is null ? DateTimeOffset.UtcNow.AddMinutes(3) : await broker.RenewWorkAsync(lease, ct);
            Renewed.TrySetResult();
            return expiry;
        }
        public Task CompleteAsync(AgentWorkLease lease, AgentWorkResult result, CancellationToken ct)
        {
            Assert.Equal(workId, lease.WorkId);
            Assert.Equal(1, lease.Attempt);
            Interlocked.Increment(ref LeaseCompletions);
            Finished.TrySetResult();
            return Task.CompletedTask;
        }
        public Task FailAsync(AgentWorkLease lease, string error, CancellationToken ct)
        { Failures.Add(error); Finished.TrySetResult(); return Task.CompletedTask; }
        public Task CompleteRuntimeAsync(AgentWorkResult result, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<AgentToolDescriptor>> ListToolsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AgentToolDescriptor>>([]);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
