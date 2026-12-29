using System.Text.Json;
using CSweet.Agent.SDK;
using CSweet.WorkManagement.Contracts;

namespace FirstContact;

public sealed record Consultation(TeamRosterV2Request Scope, string Skill, string Question,
    Guid Conversation, Guid Turn, Guid Message);

// The requester only needs the SDK, the authorized scope and the caller's request.
public sealed class Requester : CSweetAgentBase
{
    public override string AgentId => "example.inquiry";
    public override string Version => "1.0.0";

    protected override async Task<AgentWorkResult> ExecuteCapabilityCoreAsync(
        AgentCapabilityRequest request, AgentRuntimeContext context, CancellationToken token)
    {
        if (request.Capability != "example.consult.v1")
            return AgentWorkResult.Failure("Unsupported request.");
        var input = request.Arguments.Deserialize<Consultation>(JsonSerializerOptions.Web)!;
        var team = await context.Platform.DiscoverAsync(input.Scope, input.Skill, token);
        var candidates = team.Where(c => c.Eligible).ToList();
        if (candidates.Count != 1)
            return AgentWorkResult.Failure("Expected one eligible specialist. " +
                string.Join(", ", team.Select(c => c.Gap).Distinct()));
        var target = Guid.Parse(candidates.Single().Member.EmployeeId);
        var session = await context.Platform.Communication.StartCoordinationAsync(
            new(target, "Consultation", input.Question, [], input.Question, input.Conversation,
                input.Turn, input.Message, $"consult-{input.Message:N}"), token);
        return AgentWorkResult.Success(session.Id);
    }
}
