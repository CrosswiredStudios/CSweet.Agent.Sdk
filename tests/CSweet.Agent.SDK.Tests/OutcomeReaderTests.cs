using System.Text.Json;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;
using Xunit;

namespace CSweet.Agent.SDK.Tests;

[Trait("Category", "AgentHarness")]
public sealed class OutcomeReaderTests
{
    private sealed class Reader : CSweetAgentBase
    {
        public override string AgentId => "sample.project-observer";
        public override string Version => "1.0.0";
        public WorkOutcomePage? Inventory { get; private set; }

        protected override async Task<AgentWorkResult> ExecuteCapabilityCoreAsync(
            AgentCapabilityRequest request, AgentRuntimeContext context, CancellationToken token)
        {
            try
            {
                Inventory = await context.Platform.ReadAllWorkOutcomesAsync(
                    request.Arguments.GetProperty("project").GetGuid(), 2, token);
                return AgentWorkResult.Success(new { Inventory.IsComplete });
            }
            catch (InvalidOperationException ex) { return AgentWorkResult.Failure(ex.Message); }
        }
    }

    [Theory]
    [InlineData("complete", true, true)]
    [InlineData("missing", true, false)]
    [InlineData("restricted", true, false)]
    [InlineData("restricted-last", true, false)]
    [InlineData("changed-source", false, false)]
    [InlineData("missing-source", false, false)]
    [InlineData("same-source", true, true)]
    [InlineData("limit", true, false)]
    [InlineData("duplicate", false, false)]
    [InlineData("wrong-project", false, false)]
    [InlineData("stale", false, false)]
    [InlineData("empty-loop", false, false)]
    [InlineData("history", false, false)]
    public async Task Outcome_pages_preserve_scope_and_signal_gaps(string scenario, bool readable, bool complete)
    {
        var project = Guid.NewGuid();
        var source = Guid.NewGuid();
        int calls = 0;
        var runtime = new AgentTestRuntime().RegisterCapability<ReadWorkOutcomesRequest, WorkOutcomePage>(
            PlatformCapabilities.WorkstreamOutcomesRead, (request, _) =>
            {
                Assert.Equal(project, request.WorkstreamId);
                var first = ++calls == 1;
                Assert.Equal(first ? null : "more", request.Cursor);
                Assert.Equal(first ? 2 : 1, request.PageSize);
                var key = first || scenario == "duplicate" ? "score" : "controls";
                WorkRequiredOutcome row = new(key, key, "criterion", null, 1, null, [], null, 0, "Unverified", ["no-coverage"], []);
                return Task.FromResult(new WorkOutcomePage(scenario == "wrong-project" ? Guid.NewGuid() : project,
                    new(2, !first && scenario == "stale" ? 2 : 1, "basis"), scenario switch
                    {
                        "same-source" => source,
                        "changed-source" => first ? source : Guid.NewGuid(),
                        "missing-source" => first ? source : null,
                        _ => null
                    }, scenario == "empty-loop" ? [] : [row],
                    first && scenario != "missing" || scenario == "limit" ? "more" : null,
                    (first && scenario == "restricted") || (!first && scenario == "restricted-last") ? ["restricted"] : [],
                    scenario == "history", scenario == "limit" ? 3 : 2));
            });
        var reader = new Reader();
        var result = await new AgentTestHost(reader, runtime).ExecuteCapabilityAsync("observe", new { project });
        Assert.Equal(readable, result.Succeeded);
        Assert.Equal(complete, reader.Inventory?.IsComplete ?? false);
        Assert.InRange(calls, 1, 2);
    }
}
