using System.Text.Json;
using CSweet.Agent.SDK;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.Template;

public sealed record TemplateRequest(string? Input);
public sealed record TemplateResponse(string Message);

public sealed class TemplateAgent : CSweetAgentBase
{
    public const string PrimaryCapability = "example.execute.v1";

    public override string AgentId => "com.example.agent";
    public override string Version => "0.1.0";

    protected override AgentConfigurationBuilder Configure(AgentConfigurationBuilder builder) => builder
        .LlmProvider("llmProviderId", "Reasoning service", required: false)
        .LlmModel("llmModel", "Reasoning model", "llmProviderId", required: false);

    public override async Task<AgentCoordinationTurnResult> HandleCoordinationTurnAsync(
        AgentCoordinationTurnRequest request, AgentRuntimeContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (WorkContributions.IsReply(request))
            return await WorkContributions.ReceiveAsync(request, context, token);
        if (Settings.GetGuid("llmProviderId") is not { } provider)
            return request.IsFinalization
                ? AgentCoordinationTurnResult.Blocked("Configure a reasoning service to answer this consultation.")
                : AgentCoordinationTurnResult.Continue(
                    $"I can process a text input through {PrimaryCapability}. Which input needs processing? " +
                    "For an assessment, the installation owner must configure a reasoning service.");
        var model = new AgentLlmSelection(provider, Settings.GetString("llmModel"));
        var last = request.Transcript.LastOrDefault(t => t.SpeakerOrganizationUserId == request.Counterpart.OrganizationUserId);
        if (last?.Artifact?.Type == WorkContributions.RequestType)
            return await WorkContributions.ExecuteAsync(request, context, model, PrimaryCapability, null, token);
        if (last?.Artifact != null)
            return AgentCoordinationTurnResult.Blocked("This consultation requires an unsupported artifact type.");

        var response = await context.CreateChatClient(model).GetResponseAsync([
            new ChatMessage(ChatRole.System, "Give concise advice within your declared capability. Use only the supplied facts. Identify missing information. Never claim to execute work, approve a decision or read a document."),
            new ChatMessage(ChatRole.User, JsonSerializer.Serialize(new { capability = PrimaryCapability,
                request.Subject, request.Objective, request.SuccessCriteria, question = last?.Content }))
        ], cancellationToken: token);
        return string.IsNullOrWhiteSpace(response.Text)
            ? AgentCoordinationTurnResult.Blocked("The reasoning service returned no assessment.")
            : AgentCoordinationTurnResult.Completed(response.Text);
    }

    public override Task<CSweet.WorkManagement.Contracts.DelegationResponse> HandleDelegationReceivedAsync(
        CSweet.WorkManagement.Contracts.DelegationSnapshot delegation, AgentRuntimeContext context, CancellationToken cancellationToken) =>
        Task.FromResult<CSweet.WorkManagement.Contracts.DelegationResponse>(
            new CSweet.WorkManagement.Contracts.DelegationResponse.Clarification("Please supply the typed example input required by this agent."));

    protected override async Task<AgentWorkResult> ExecuteCapabilityCoreAsync(
        AgentCapabilityRequest request,
        AgentRuntimeContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Capability != PrimaryCapability)
            return AgentWorkResult.Failure($"Capability '{request.Capability}' is not supported.");

        TemplateRequest? input;
        try
        {
            input = DeserializePayload<TemplateRequest>(request.Arguments);
        }
        catch (JsonException)
        {
            return AgentWorkResult.Failure("The request payload is not valid.");
        }

        if (string.IsNullOrWhiteSpace(input?.Input))
            return AgentWorkResult.Failure("input is required.");

        await context.ReportProgressAsync(
            new { stage = "accepted", message = "The request is being processed." },
            cancellationToken);
        return AgentWorkResult.Success(new TemplateResponse($"Processed: {input.Input}"));
    }
}
