using System.Text.Json;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK.Tests;

public sealed class ProjectStatusInquiryTests
{
    private sealed class Lead : CSweetAgentBase
    {
        public override string AgentId => "test.lead";
        public override string Version => "1.0.0";
        public bool Handled { get; private set; }
        public override Task HandleEventAsync(AgentEventEnvelope envelope, AgentRuntimeContext context, CancellationToken token)
        {
            Handled = true;
            return Task.CompletedTask;
        }
    }

    [Theory, Trait("Category", "AgentHarness")]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public Task CardAndDirectQuestionCommitOnlyTheManagersStatus(bool card, bool ordinary) =>
        ExerciseAsync(card, ordinary, null);

    [EvidencePolicyTests.LocalFact, Trait("Category", "LocalInference")]
    public async Task LiveManagerDistinguishesPlanningFromStatusAndReportsTheBlocker()
    {
        using var model = new EvidencePolicyTests.Inference();
        await ExerciseAsync(false, true, model);
        await ExerciseAsync(false, false, model);
        await ExerciseAsync(true, false, model);
    }

    private static async Task ExerciseAsync(bool card, bool ordinary, IChatClient? model)
    {
        var manager = Guid.NewGuid();
        var project = Guid.NewGuid();
        var board = Guid.NewGuid();
        var data = new ProjectStatusContext(card, [new(project, "Harbor", [board])]);
        var current = ordinary ? "Please start planning Harbor." : "How is Harbor coming along?";
        var incoming = new CommunicationMessageReceivedEvent(Guid.NewGuid(), Guid.NewGuid().ToString(),
            Guid.NewGuid().ToString(), "Unrelated private history", new Dictionary<string,string>
            {
                ["currentUserMessage"] = current,
                [ProjectStatusContext.ContextKey] = JsonSerializer.Serialize(data, JsonSerializerOptions.Web)
            }, Guid.NewGuid(), 1, Guid.NewGuid());
        var agent = new Lead();
        var attempts = 0;
        const string summary = "Testing is blocked by a missing sample.";
        var runtime = new AgentTestRuntime()
            .RegisterCapability<ReadWorkstreamRequest, WorkstreamDetail>(PlatformCapabilities.WorkstreamRead, (r, _) =>
            {
                Assert.Equal(project, r.WorkstreamId);
                return Task.FromResult(new WorkstreamDetail(project, "Harbor", "", [], "Testing", "Active", manager,
                    null, null, null, null, null, null, null, 1));
            })
            .RegisterCapability<WorkBoardReference, WorkBoardDetail>(WorkItemCapabilities.Read, (r, _) =>
            {
                Assert.Equal(board, r.BoardId);
                return Task.FromResult(new WorkBoardDetail(new(board, "Work", "", false, false, 1, []) { WorkstreamId = project }, [],
                    [new(Guid.NewGuid(), Guid.NewGuid(), null, null, "Task", "Missing sample", "", "Blocked", "High", null, 1, 1, null)]));
            })
            .RegisterCapability<JsonElement, JsonElement>(PlatformCapabilities.LlmChatStream, (r, _) =>
            {
                var input = r.GetRawText();
                Assert.DoesNotContain("Unrelated private history", input);
                if (model != null) return LiveAsync(model, r);
                if (input.Contains("current message solely"))
                {
                    Assert.False(card);
                    Assert.Contains(current, input);
                    return Reply(new { project = ordinary ? null : "Harbor" });
                }
                Assert.Contains("Missing sample", input);
                return Reply(new { summary = ++attempts == 1 ? "First. Second." : summary });
            });
        var host = new AgentTestHost(agent, runtime, new(manager.ToString(), "Lead", null, null, null, [], null, null, null));
        Assert.True((await host.DeliverEventAsync(CommunicationEvents.MessageReceived, incoming)).Succeeded);
        Assert.Equal(ordinary, agent.Handled);
        if (ordinary)
        {
            Assert.Empty(runtime.Progress);
            Assert.Single(runtime.Calls);
            return;
        }
        var final = Assert.Single(runtime.Progress).Deserialize<AgentTurnStreamEvent>(JsonSerializerOptions.Web)!;
        Assert.True(final.IsFinal);
        Assert.Equal(incoming.TurnId, final.TurnId);
        Assert.Equal(project.ToString(), final.Metadata![ProjectStatusContext.ReplyKey]);
        if (model is null)
        {
            Assert.Equal(2, attempts);
            Assert.Equal(summary, final.Delta);
        }
        else
        {
            Assert.True(ProjectStatusContext.IsSummary(final.Delta));
            Assert.Contains("sample", final.Delta, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static async Task<JsonElement> LiveAsync(IChatClient model, JsonElement payload)
    {
        var input = payload.Deserialize<PlatformChatRequest>(JsonSerializerOptions.Web)!;
        var result = await model.GetResponseAsync(input.Messages.Select(m => new ChatMessage(new ChatRole(m.Role), m.Text)));
        return JsonSerializer.SerializeToElement(new { text = result.Text, role = "assistant" });
    }

    private static Task<JsonElement> Reply(object value) => Task.FromResult(JsonSerializer.SerializeToElement(
        new { text = JsonSerializer.Serialize(value), role = "assistant" }));
}
