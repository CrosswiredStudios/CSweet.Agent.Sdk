using System.Text.Json;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;
using Xunit;

namespace CSweet.Agent.SDK.Tests;

[Trait("Category", "AgentHarness")]
public sealed class StageRecoveryTests
{
    private sealed class Observer : CSweetAgentBase
    {
        public override string AgentId => "example.recovery";
        public override string Version => "1.0.0";
        protected override async Task<AgentWorkResult> ExecuteCapabilityCoreAsync(
            AgentCapabilityRequest request, AgentRuntimeContext context, CancellationToken token)
        {
            var read = request.Arguments.Deserialize<ReadWorkRecoveryRequest>(JsonSerializerOptions.Web)!;
            try
            {
                return AgentWorkResult.Success(await context.Platform.ReadStageRecoveryAsync(
                    read.ItemId, read.StageExecutionId!.Value, token));
            }
            catch (InvalidOperationException ex) { return AgentWorkResult.Failure(ex.Message); }
        }
    }

    [Theory]
    [InlineData("matching")]
    [InlineData("other-stage")]
    [InlineData("other-task")]
    [InlineData("old-host")]
    public async Task Read_requires_exact_work_and_stage(string scenario)
    {
        var work = Guid.NewGuid();
        var stage = Guid.NewGuid();
        int calls = 0;
        var request = new ReadWorkRecoveryRequest(work) { StageExecutionId = stage };
        var runtime = new AgentTestRuntime().RegisterCapability<ReadWorkRecoveryRequest, WorkRecoveryFacts>(
            WorkRecoveryCapabilities.Read, (read, _) =>
            {
                calls++;
                Assert.Equal(request, read);
                return Task.FromResult(new WorkRecoveryFacts(scenario == "other-task" ? Guid.NewGuid() : work,
                    Guid.NewGuid(), null, null, "review", null, "Investigate", "basis", "Review the existing submission.")
                {
                    Operation = scenario == "old-host" ? null : new(scenario == "other-stage" ? Guid.NewGuid() : stage,
                        "publication", "digest", WorkOperationFacts.Uncertain, null, null, 1, 2, null)
                });
            });
        var result = await new AgentTestHost(new Observer(), runtime).ExecuteCapabilityAsync("observe", request);
        Assert.Equal(1, calls);
        Assert.Equal(scenario == "matching", result.Succeeded);
    }
}
