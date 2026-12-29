using System.Text.Json;
using CSweet.Agent.SDK;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.Testing;

/// <summary>Run only with disposable platform fixtures. Exercise the callback, not its method name.</summary>
public static class CooperationProbe
{
    public static async Task<WorkContractError?> CheckOfferAsync(AgentTestHost host,
        JsonElement declaration, JsonElement input, CancellationToken token = default)
    {
        var name = declaration.GetProperty("name").GetString();
        if (string.IsNullOrWhiteSpace(name)) return new("offer.name", "name", "Declare the capability.");
        var request = declaration.GetProperty("inputSchema").GetRawText();
        var output = declaration.GetProperty("outputSchema").GetRawText();
        if (WorkSchema.Check(request, input, "input") is { } invalid) return invalid;
        if (WorkSchema.CheckDefinition(output) is { } unsupported) return unsupported;
        var result = await host.ExecuteCapabilityAsync(name, input, cancellationToken: token);
        if (!result.Succeeded || result.Value is not { } value)
            return new("offer.handler", name, result.FailureCode ?? "The advertised handler did not return its result.");
        return WorkSchema.Check(output, value);
    }

    public static async Task<RespondToAgentCoordinationRequest> ReplayTurnAsync(
        Func<CSweetAgentBase> create, AgentCoordinationTurnRequest request,
        Action<AgentTestRuntime>? setup = null, CancellationToken token = default)
    {
        var eventId = Guid.NewGuid();
        var accepted = new Dictionary<string, RespondToAgentCoordinationRequest>(StringComparer.Ordinal);
        var now = DateTimeOffset.UtcNow;
        var session = new AgentCoordinationSession(request.SessionId, Guid.NewGuid(), Guid.Empty, Guid.Empty,
            Guid.Empty, request.Self, request.Counterpart, request.Subject, request.Objective, request.SuccessCriteria,
            "Active", request.ExpectedRevision + 1, request.TurnOrdinal, null, false, null, now, now, request.Transcript);
        for (var delivery = 0; delivery < 2; delivery++)
        {
            var runtime = new AgentTestRuntime();
            setup?.Invoke(runtime);
            var replies = 0;
            runtime.RegisterCapability<RespondToAgentCoordinationRequest, AgentCoordinationSession>(
                CommunicationCapabilities.CoordinationRespond, (reply, _) =>
                {
                    replies++;
                    if (reply.SessionId != request.SessionId || reply.ExpectedRevision != request.ExpectedRevision ||
                        reply.ExpectedTurnOrdinal != request.TurnOrdinal || string.IsNullOrWhiteSpace(reply.IdempotencyKey))
                        throw new InvalidOperationException("The callback replied to a different turn.");
                    if (!accepted.TryAdd(reply.IdempotencyKey, reply) &&
                        JsonSerializer.Serialize(accepted[reply.IdempotencyKey]) != JsonSerializer.Serialize(reply))
                        throw new InvalidOperationException("A redelivery changed the proposed response.");
                    return Task.FromResult(session);
                });
            var host = new AgentTestHost(create(), runtime, installationId: request.Self.AgentInstallationId.ToString());
            var work = await host.DeliverCoordinationTurnAsync(request, eventId, token);
            if (!work.Succeeded || replies != 1 || accepted.Count != 1)
                throw new InvalidOperationException("Expected one correlated response on each delivery and one accepted effect.");
        }
        return accepted.Values.Single();
    }
}
