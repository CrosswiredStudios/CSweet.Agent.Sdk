using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.Tests;

public sealed class WorkstreamLifecycleClientTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Advancement_uses_its_own_grant_and_preserves_conflicts(bool accepted)
    {
        var command = new AdvanceWorkstreamLifecycleRequest(Guid.NewGuid(), 7, "profile", "a", "b", Guid.NewGuid(), 2, "key");
        var runtime = new AgentTestRuntime().RegisterCapability<AdvanceWorkstreamLifecycleRequest, MutationResponse>(
            WorkstreamCapabilityNames.AdvanceLifecycleV1, (request, _) =>
            {
                Assert.Equal(command, request);
                if (!accepted) throw new PlatformCapabilityException(WorkstreamCapabilityNames.AdvanceLifecycleV1,
                    PlatformCapabilityErrorCode.Conflict, "Changed", retryable: false);
                return Task.FromResult(new MutationResponse(true, 8, null, null));
            });
        var client = runtime.CreateContext().Platform;
        if (accepted) Assert.Equal(8, (await client.AdvanceWorkstreamLifecycleAsync(command)).Revision);
        else await Assert.ThrowsAsync<PlatformCapabilityException>(() => client.AdvanceWorkstreamLifecycleAsync(command));
    }
}
