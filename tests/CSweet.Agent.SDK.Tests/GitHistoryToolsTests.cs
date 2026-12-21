using System.Text.Json;
using CSweet.Agent.Testing;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK.Tests;

public sealed class GitHistoryToolsTests
{
    private static readonly string Head = new('a', 40);
    private static readonly string Ancestor = new('b', 40);

    [Theory, Trait("Category", "AgentHarness")]
    [InlineData("workspace")]
    [InlineData("review")]
    [InlineData("deployment")]
    public async Task Assigned_history_follows_blame_to_show_without_exposing_assignment_arguments(string scope)
    {
        var assignment = new GitHistoryAssignment(Guid.NewGuid(), 3, Head, scope == "workspace" ? Guid.NewGuid() : null,
            scope == "review" ? Guid.NewGuid() : null, scope == "review" ? new string('c', 40) : null);
        var ticket = new GitHistoryTicket(Ancestor, Guid.NewGuid(), "#18", "Preserve defaults", "Keep explicit overrides.");
        var requests = new List<GitHistoryQuery>();
        var runtime = new AgentTestRuntime().RegisterCapability<GitHistoryQuery, GitHistoryResult>(
            GitWorkspaceCapabilities.History, (q, _) =>
            {
                requests.Add(q);
                return Task.FromResult(q.Operation == "blame"
                    ? new GitHistoryResult(Head, Head, q.Path, [new(7, 5, Ancestor, "Initial change", "default", false)],
                        null, [], null, null, false, [ticket])
                    : new GitHistoryResult(Head, Ancestor, q.Path, [], "Initial change", [], "+default", null, false, [ticket]));
            });
        var result = await new AgentTestHost(new Reader(), runtime).ExecuteCapabilityAsync("example.history.read.v1", assignment);
        Assert.Equal(new[] { new GitHistoryQuery(assignment, "blame", "src/options.cs", 7, 1),
            new GitHistoryQuery(assignment, "show", CommitSha: Ancestor) }, requests);
        var details = result.Value!.Value.Deserialize<GitHistoryResult>(JsonSerializerOptions.Web)!;
        Assert.Equal(ticket, Assert.Single(details.Tickets));
        Assert.Equal("+default", details.Patch);
    }

    [Fact]
    public void History_rejects_paths_refs_and_limits_before_dispatch()
    {
        var assignment = new GitHistoryAssignment(Guid.NewGuid(), 1, Head);
        var valid = new GitHistoryQuery(assignment, "blame", "a.txt");
        foreach (var q in new[] { valid with { Path = "../a" }, valid with { Path = "a/.git/config" },
            valid with { StartLine = 0 }, valid with { LineCount = 101 }, valid with { Operation = "log" },
            valid with { Assignment = assignment with { ExpectedCommitSha = "HEAD" } },
            new(assignment, "show", CommitSha: "main"), new(assignment, "show", Offset: -1) })
            Assert.Throws<ArgumentException>(q.Validate);
    }

    private sealed class Reader : CSweetAgentBase
    {
        public override string AgentId => "com.example.history";
        public override string Version => "1.0.0";

        protected override async Task<AgentWorkResult> ExecuteCapabilityCoreAsync(AgentCapabilityRequest request,
            AgentRuntimeContext context, CancellationToken ct)
        {
            var history = context.Platform.Git.History(DeserializePayload<GitHistoryAssignment>(request.Arguments)!);
            var options = new ChatOptions();
            history.Attach(options);
            history.Attach(options);
            var tools = options.Tools!.Cast<AIFunction>().ToDictionary(t => t.Name);
            Assert.Equal(2, tools.Count);
            foreach (var tool in tools.Values)
                Assert.DoesNotContain("assignment", tool.JsonSchema.GetRawText(), StringComparison.OrdinalIgnoreCase);
            var blame = await tools["git_blame"].InvokeAsync(new AIFunctionArguments
                { ["path"] = "src/options.cs", ["startLine"] = 7, ["lineCount"] = 1 }, ct);
            var lines = JsonSerializer.SerializeToElement(blame, JsonSerializerOptions.Web)
                .Deserialize<GitHistoryResult>(JsonSerializerOptions.Web)!.Lines;
            var show = await tools["git_show"].InvokeAsync(new AIFunctionArguments { ["commitSha"] = Assert.Single(lines).CommitSha }, ct);
            return AgentWorkResult.Success(JsonSerializer.SerializeToElement(show, JsonSerializerOptions.Web));
        }
    }
}
