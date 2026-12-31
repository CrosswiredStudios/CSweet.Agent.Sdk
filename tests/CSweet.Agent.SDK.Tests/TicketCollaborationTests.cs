using System.Text.Json;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.Tests;

public sealed class TicketCollaborationTests
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;
    private static WorkExecutionAssignment Assignment(TicketDiscussionContext team, params WorkExecutionEvidence[] evidence) =>
        JsonSerializer.Deserialize<WorkExecutionAssignment>("{}")! with
        {
            Scope = WorkExecutionScopes.Task, StageExecutionId = Guid.NewGuid(), AttemptId = Guid.NewGuid(),
            SprintExecutionId = Guid.NewGuid(), SprintId = Guid.NewGuid(), PolicyRevisionId = Guid.NewGuid(),
            BoardId = Guid.NewGuid(), ItemId = Guid.NewGuid(), Identifier = "FIELD-1", StageKey = "survey",
            Item = JsonSerializer.SerializeToElement(new { }), Input = JsonSerializer.SerializeToElement(new { }),
            PriorOutcomes = [], Evidence = [new(TicketDiscussionContext.EvidenceKind, "Team",
                JsonSerializer.Serialize(team, Json)), .. evidence]
        };

    private sealed class Surveyor(Func<WorkExecutionAssignment, TicketCollaboration, AgentRuntimeContext, Task> run) : CSweetAgentBase
    {
        public override string AgentId => "example.surveyor";
        public override string Version => "1.0.0";
        protected override AgentConfigurationBuilder Configure(AgentConfigurationBuilder builder) =>
            builder.LlmProvider("provider", "Provider", defaultValue: Guid.NewGuid().ToString("D"));
        protected override async Task<AgentWorkResult> ExecuteCapabilityCoreAsync(AgentCapabilityRequest request,
            AgentRuntimeContext context, CancellationToken token)
        {
            var work = DeserializePayload<WorkExecutionAssignment>(request.Arguments)!;
            await run(work, Assert.IsType<TicketCollaboration>(context.Collaboration), context);
            return AgentWorkResult.Success(new { work.AttemptId });
        }
    }

    [Theory, Trait("Category", "AgentHarness")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Scoped_tools_check_recipients_and_reuse_the_private_message_key(bool canMessage)
    {
        var peer = new TicketPeer(Guid.NewGuid(), "Kai", "survey analysis");
        var work = Assignment(new([peer], [], canMessage));
        var chat = Guid.NewGuid();
        var messages = new HashSet<string>();
        var runtime = new AgentTestRuntime()
            .RegisterCapability<CreateCommunicationChat, CommunicationAction>(CommunicationCapabilities.ChatCreate, (r, _) =>
                Task.FromResult(new CommunicationAction(true, null, "Ready",
                    new CommunicationChat(chat, "Survey", null, true, true, false, false, DateTimeOffset.UtcNow,
                        [new(peer.EmployeeId, peer.Name, "Agent", "Peer")], null, null, 0))))
            .RegisterCapability<JsonElement, CommunicationMessage>(CommunicationCapabilities.MessageSend, (r, _) =>
            {
                Assert.Equal(chat, r.GetProperty("chatId").GetGuid());
                messages.Add(r.GetProperty("idempotencyKey").GetString()!);
                return Task.FromResult(new CommunicationMessage(Guid.NewGuid(), 1, chat, null, "Sender", "Agent",
                    r.GetProperty("content").GetString()!, DateTimeOffset.UtcNow, Guid.NewGuid()));
            });
        var agent = new Surveyor(async (assignment, ticket, context) =>
        {
            var tools = new WorkInputTools(work.BoardId, work.TaskItemId, work.SprintId!.Value, context).Tools();
            Assert.Contains(tools, t => t.Name == "consult_ticket_teammates");
            Assert.Equal(canMessage, tools.Any(t => t.Name == "consult_privately"));
            Assert.DoesNotContain(new WorkInputTools(work.BoardId, Guid.NewGuid(), work.SprintId.Value, context).Tools(),
                t => t.Name == "consult_ticket_teammates");
            Assert.Throws<ArgumentException>(() => ticket.Consult("Question?", Guid.NewGuid()));
            Assert.Throws<ArgumentException>(() => ticket.Consult("Question?", peer.EmployeeId, peer.EmployeeId));
            await Assert.ThrowsAsync<ArgumentException>(() => ticket.SendDirectAsync(Guid.NewGuid(), "Private evidence"));
            if (canMessage) await ticket.SendDirectAsync(peer.EmployeeId, "Private evidence");
            else await Assert.ThrowsAsync<ArgumentException>(() => ticket.SendDirectAsync(peer.EmployeeId, "Private evidence"));
            var yielded = ticket.Consult("Which sample is authoritative?", peer.EmployeeId);
            var outcome = yielded.Value!.Value.Deserialize<WorkExecutionOutcomeV1>(Json)!;
            Assert.Equal(peer.EmployeeId, Assert.Single(outcome.Output.Deserialize<WorkInputRequest>(Json)!.Consult!));
        });
        for (var replay = 0; replay < 2; replay++)
        {
            var result = await new AgentTestHost(agent, runtime).ExecuteCapabilityAsync(WorkManagementCapabilityNames.ExecutionRun, work);
            Assert.True(result.Succeeded, result.Error);
        }
        Assert.Equal(canMessage ? 1 : 0, messages.Count);
        Assert.DoesNotContain(runtime.Calls, c => c.Capability == WorkItemCapabilities.Comment);
    }

    [Fact, Trait("Category", "AgentHarness")]
    public async Task Directory_cannot_be_used_by_another_installation()
    {
        var peer = new TicketPeer(Guid.NewGuid(), "Sage", "lab");
        var work = Assignment(new([peer], [new("Complete sample", "Sage", "inspection", false, "Missing sample")]))
            with { AgentInstallationId = Guid.NewGuid() };
        var platform = new AgentTestRuntime();
        var host = new AgentTestHost(new Surveyor((_, _, _) => throw new Exception("Wrong worker invoked")), platform);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.ExecuteCapabilityAsync(WorkManagementCapabilityNames.ExecutionRun, work));
        Assert.Empty(platform.Calls);
        Assert.Throws<ArgumentException>(() => new WorkInputRequest(Guid.NewGuid(), true, "Missing data")
            { Consult = [peer.EmployeeId] }.Yield(work));
    }

    [Fact, Trait("Category", "AgentHarness")]
    public async Task Authorized_correction_reaches_a_different_worker_with_one_retained_plan()
    {
        var peer = new TicketPeer(Guid.NewGuid(), "Sam", "measurements");
        var answer = new TicketAnswers(Guid.NewGuid(), "What did you measure?",
            [new(peer.Name, Guid.NewGuid(), 1, "The west bank is missing. The boundary marker is visible.")]);
        const string plan = "Survey the west bank and independently compare both banks to the marker.";
        var work = Assignment(new([peer], [new("Both banks", peer.Name, "sample", false, "Missing bank"),
            new("Both banks", "Alex", "inspection", true, "Two labels on the chart")]),
            new WorkExecutionEvidence(TicketDiscussionContext.AnswersKind, "Replies", JsonSerializer.Serialize(answer, Json)));
        var plans = new Dictionary<string, WorkItemComment>();
        var runtime = new AgentTestRuntime().RegisterCapability<JsonElement, object>(PlatformCapabilities.LlmChatStream, (r, _) =>
        {
            Assert.Contains("west bank", r.ToString());
            return Task.FromResult<object>(new { text = r.ToString().Contains("compatible")
                ? JsonSerializer.Serialize(new { compatible = true, reason = "Both banks use the same reference point." })
                : JsonSerializer.Serialize(new { requiresDecision = false, direction = plan }) });
        }).RegisterCapability<CommentOnWorkItemRequest, WorkItemComment>(WorkItemCapabilities.Comment, (r, _) =>
        {
            Assert.Equal("discussion.plan", r.Kind);
            Assert.Equal(answer.QuestionId.ToString("D"), r.CausationId);
            Assert.Equal(work.TaskItemId, r.ItemId);
            plans.TryAdd(r.IdempotencyKey, new(Guid.NewGuid(), r.ItemId, "AgentInstallation", Guid.NewGuid(),
                "Surveyor", r.Body, 1, DateTimeOffset.UtcNow, null));
            return Task.FromResult(plans[r.IdempotencyKey]);
        });
        var callbacks = 0;
        for (var replay = 0; replay < 2; replay++)
        {
            var worker = new Surveyor((assignment, ticket, _) =>
            {
                Assert.Equal(work.AttemptId, assignment.AttemptId);
                Assert.Equal(plan, ticket.ProposedPlan);
                Assert.Equal(answer.QuestionId, ticket.Answers!.QuestionId);
                Assert.Contains(plan, Assert.Single(assignment.Evidence, e => e.Kind == WorkInputRequest.EvidenceKind).Value);
                callbacks++;
                return Task.CompletedTask;
            });
            var result = await new AgentTestHost(worker, runtime).ExecuteCapabilityAsync(WorkManagementCapabilityNames.ExecutionRun, work);
            Assert.True(result.Succeeded, result.Error);
        }
        Assert.Single(plans);
        Assert.Equal(2, callbacks);
    }
}
