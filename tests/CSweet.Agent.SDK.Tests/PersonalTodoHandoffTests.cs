using System.Text.Json;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK.Tests;

[Trait("Category", "AgentHarness")]
public sealed class PersonalTodoHandoffTests
{
    [Theory]
    [InlineData("tool")]
    [InlineData("typed")]
    [InlineData("foreign")]
    [InlineData("validation")]
    [InlineData("transient")]
    public async Task ActionFinalizesOnlyItsOwnAcceptedRevisionAndReplayDoesNotRepeat(string route)
    {
        var item = JsonSerializer.Deserialize<PersonalTodoItem>("{}")! with {
            Id = Guid.NewGuid(), Status = PersonalTodoStatuses.Running, Revision = 8, Title = "Reconcile staffing"
        };
        var delivery = Guid.NewGuid();
        var claimed = false;
        var edits = 0;
        var outcomes = new List<(Guid Id, Guid Event, long Revision, string Result)>();
        var runtime = new AgentTestRuntime()
            .RegisterCapability<ClaimPersonalTodoItemRequest, PersonalTodoClaim>(PersonalTodoCapabilities.Claim, (_, _) => {
                var next = claimed ? null : item;
                claimed = true;
                return Task.FromResult(new PersonalTodoClaim(next));
            })
            .RegisterCapability<UpdatePersonalTodoItemRequest, PersonalTodoItem>(PersonalTodoCapabilities.Update, (r, _) => {
                edits++;
                return Task.FromResult(item with { Id = r.ItemId, Revision = r.ExpectedRevision + 1 });
            }, toolName: "edit_task", modelVisible: true)
            .RegisterCapability<DeferPersonalTodoItemRequest, PersonalTodoItem>(PersonalTodoCapabilities.Defer, (r, _) => {
                outcomes.Add((r.ItemId, r.EventId, r.ExpectedRevision, "wait"));
                return Task.FromResult(item);
            })
            .RegisterCapability<BlockPersonalTodoItemRequest, PersonalTodoItem>(PersonalTodoCapabilities.Block, (r, _) => {
                Assert.Contains("missing surface", r.Reason);
                outcomes.Add((r.ItemId, r.EventId, r.ExpectedRevision, "block"));
                return Task.FromResult(item);
            })
            .RegisterCapability<AgentOperatingStateReadRequest, AgentOperatingStateReadResponse>(PlatformCapabilities.AgentOperatingStateRead,
                (_, _) => Task.FromResult(new AgentOperatingStateReadResponse(null)))
            .RegisterCapability<AgentOperatingStateWriteRequest, AgentOperatingStateResponse>(PlatformCapabilities.AgentOperatingStateWrite,
                (r, _) => Task.FromResult(new AgentOperatingStateResponse(Guid.NewGuid(), r.StateKey, r.SchemaId, r.SchemaVersion,
                    r.Status, r.SourceRevisions, [], "", [], Guid.NewGuid(), r.Payload, 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)));
        for (var attempt = 0; attempt < 2; attempt++)
            Assert.True((await new AgentTestHost(new Editor(route), runtime)
                .DeliverEventAsync(PersonalTodoEvents.Available, new { }, delivery)).Succeeded);
        Assert.Equal(1, edits);
        Assert.Equal((item.Id, delivery, route == "foreign" ? 8L : 9L, route == "validation" ? "block" : "wait"),
            Assert.Single(outcomes));
    }

    private sealed class Editor(string route) : CSweetAgentBase
    {
        public override string AgentId => "com.example.editor";
        public override string Version => "1.0.0";
        public override async Task<PersonalTodoResult> HandlePersonalTodoAsync(PersonalTodoItem item,
            AgentRuntimeContext context, CancellationToken ct)
        {
            var edit = new UpdatePersonalTodoItemRequest(route == "foreign" ? Guid.NewGuid() : item.Id,
                item.Title, "Recorded direction", "High", null, item.Revision, "edit");
            if (route == "tool")
            {
                var tool = Assert.IsAssignableFrom<AIFunction>(Assert.Single(
                    await context.Platform.GetModelToolsAsync([PersonalTodoCapabilities.Update], ct)));
                var arguments = JsonSerializer.SerializeToElement(edit, JsonSerializerOptions.Web);
                await tool.InvokeAsync(new AIFunctionArguments(arguments.EnumerateObject()
                    .ToDictionary(x => x.Name, x => (object?)x.Value)), ct);
            }
            else await context.Platform.PersonalTodo.UpdateAsync(edit, ct);
            if (route is "validation" or "transient")
                throw new PlatformCapabilityException("test.publish", PlatformCapabilityErrorCode.ValidationFailed,
                    "missing surface", retryable: route == "transient");
            return PersonalTodoResult.WaitingUntil(DateTimeOffset.UtcNow.AddMinutes(1), "Waiting on verification");
        }
    }
}
