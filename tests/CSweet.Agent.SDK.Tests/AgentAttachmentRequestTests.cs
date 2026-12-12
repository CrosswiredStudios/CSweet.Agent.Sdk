using System.Text.Json;
using CSweet.Agent.SDK;

namespace CSweet.Agent.SDK.Tests;

public sealed class AgentAttachmentRequestTests
{
    private sealed record Inventory(int Count);

    [Theory]
    [InlineData("length")]
    [InlineData("content_filter")]
    [InlineData("tool_calls")]
    public async Task InterruptedExtractionCannotBecomeAProposal(string reason)
    {
        var runtime = new AgentTestRuntime();
        runtime.RegisterCapability<JsonElement, object>(PlatformCapabilities.LlmChatStream,
            (_, _) => Task.FromResult<object>(new { text = """{"count":7}""", finishReason = reason }));
        Assert.Null(await Ask.ExtractAsync<Inventory>(runtime.CreateContext(), Turn(), "Count items.",
            AgentModelJson.SchemaFor<Inventory>(), _ => true));
        Assert.Single(runtime.Calls);
    }
    private static readonly AgentAttachmentRequest Ask = new("Attach one inventory label.", ["image/png"], 5000);
    private static CommunicationMessageReceivedEvent Turn()
    {
        var id = Guid.NewGuid();
        return new(Guid.NewGuid(), Guid.NewGuid().ToString(), "user", "private history", null, Guid.NewGuid(), MessageId: id)
        {
            Attachments = [new(Guid.NewGuid(), id, "secret.png", "image/png", 4000, new string('a', 64))]
        };
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("multiple")]
    [InlineData("digest")]
    [InlineData("oversized")]
    [InlineData("type")]
    [InlineData("elsewhere")]
    public async Task RejectedAttachmentsNeverReachTheProvider(string defect)
    {
        var runtime = new AgentTestRuntime();
        var turn = Turn();
        var f = Assert.Single(turn.Attachments);
        turn = turn with { Attachments = defect switch
        {
            "missing" => [],
            "multiple" => [f,f],
            "digest" => [f with { Sha256 = new string('x',64) }],
            "oversized" => [f with { SizeBytes = 5001 }],
            "type" => [f with { ContentType = "text/html" }],
            _ => [f with { MessageId = Guid.NewGuid() }]
        }};
        Assert.Null(await Ask.ExtractAsync<Inventory>(runtime.CreateContext(),turn,"Count items.",
            AgentModelJson.SchemaFor<Inventory>(),x=>x.Count>0));
        Assert.Empty(runtime.Calls);
    }

    [Theory]
    [InlineData("{\"count\":4}",true)]
    [InlineData("{\"count\":-4}",false)]
    [InlineData("{\"count\":1,\"count\":4}",false)]
    [InlineData("{\"count\":4,\"command\":\"publish\"}",false)]
    [InlineData("{\"count\":4} {}",false)]
    [InlineData("{\"count\":\"4\"}",false)]
    [InlineData("{}",false)]
    public async Task InventoryLabelUsesOneBoundReferenceAndRequiresValidatedOutput(string text,bool accepted)
    {
        var turn = Turn();
        var runtime = new AgentTestRuntime();
        runtime.RegisterCapability<JsonElement,object>(PlatformCapabilities.LlmChatStream,(payload,_) =>
        {
            Assert.DoesNotContain("secret.png",payload.ToString());
            Assert.DoesNotContain("private history",payload.ToString());
            Assert.Equal(turn.ProviderProfileId,payload.GetProperty("providerProfileId").GetGuid());
            Assert.Equal(turn.TurnId,payload.GetProperty("telemetry").GetProperty("chatTurnId").GetGuid());
            var media = Assert.Single(payload.GetProperty("messages").EnumerateArray()
                .SelectMany(m=>m.GetProperty("contents").EnumerateArray()),p=>p.GetProperty("kind").GetString()=="media_reference");
            Assert.Equal(turn.MessageId,media.GetProperty("messageId").GetGuid());
            Assert.Equal(turn.Attachments[0].Id,media.GetProperty("attachmentId").GetGuid());
            Assert.Equal(turn.ConversationId,media.GetProperty("conversationId").GetString());
            return Task.FromResult<object>(new { text });
        });
        var result = await Ask.ExtractAsync<Inventory>(runtime.CreateContext(),turn,"Count items.",
            AgentModelJson.SchemaFor<Inventory>(),x=>x.Count>0);
        Assert.Equal(accepted?4:(int?)null,result?.Count);
        Assert.Single(runtime.Calls);
    }
}
