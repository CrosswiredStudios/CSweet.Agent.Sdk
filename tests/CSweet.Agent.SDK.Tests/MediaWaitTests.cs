using CSweet.Agent.SDK;
using Xunit;
public class MediaWaitTests
{
    [Fact]
    public void Wait_requires_a_job_and_does_not_request_a_retry()
    {
        Assert.Throws<ArgumentException>(() => AgentWorkResult.WaitForMedia(Guid.Empty));
        var id = Guid.NewGuid();
        var wait = AgentWorkResult.WaitForMedia(id);
        Assert.False(wait.Succeeded);
        Assert.False(wait.Retryable);
        Assert.Equal("runtime.media.wait", wait.FailureCode);
        Assert.Equal(id, wait.Value!.Value.GetProperty("jobId").GetGuid());
    }
}
