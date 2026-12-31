using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.Tests;

public sealed class DecisionBatchTests
{
    private readonly Dictionary<string,AgentOperatingStateResponse> states = new();
    private AgentRuntimeContext Restart() => new AgentTestRuntime()
        .RegisterCapability<AgentOperatingStateReadRequest, AgentOperatingStateReadResponse>(PlatformCapabilities.AgentOperatingStateRead,
            (r, _) => Task.FromResult(new AgentOperatingStateReadResponse(states.GetValueOrDefault(r.StateKey))))
        .RegisterCapability<AgentOperatingStateWriteRequest, AgentOperatingStateResponse>(PlatformCapabilities.AgentOperatingStateWrite,
            (r, _) => Task.FromResult(states[r.StateKey] = new(Guid.NewGuid(),r.StateKey,"test",1,"Active",new Dictionary<string,string>(),[],
                "test",[],Guid.NewGuid(),r.Payload,1,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow)))
        .CreateContext();

    [Fact]
    public async Task Preserve_valid_entries_across_interruption_and_repair_only_missing_or_invalid_entries()
    {
        var calls = new List<int[]>();
        Task<DecisionBatches.Answer> Ask(IReadOnlyList<int> items,IReadOnlyList<string> problems,CancellationToken token)
        {
            calls.Add(items.ToArray());
            if (calls.Count == 1) return Task.FromResult(new DecisionBatches.Answer(
                [new(1,"ok","First"),new(2,"bad","Second"),new(3,"ok","Third"),new(3,"ok","Duplicate")]));
            if (calls.Count == 2) throw new IOException();
            if (calls.Count == 3) Assert.Equal(2, problems.Count);
            return Task.FromResult(new DecisionBatches.Answer(items.Select(i => new DecisionBatches.Decision(i,"ok","Repaired")).ToArray()));
        }
        Task<IReadOnlyList<DecisionBatches.Decision>> Run(string key) => DecisionBatches.ResolveAsync(key, [1,2,3,4],3,Ask,
            d=>d.Choice=="ok" ? null : "unknown",Restart(),default);
        await Assert.ThrowsAsync<IOException>(()=>Run("current"));
        var result = await Run("current");
        Assert.Equal("First", result[0].Reason);
        Assert.Equal([2,3], calls[2]);
        Assert.Equal(result,await Run("current"));
        Assert.Equal(4,calls.Count);
        await Run("changed");
        Assert.Equal(6,calls.Count);
    }

    [Fact]
    public async Task Exhausted_malformed_decisions_stay_bounded_after_restart()
    {
        int calls=0;
        Task<IReadOnlyList<DecisionBatches.Decision>> Run() => DecisionBatches.ResolveAsync("bounded",[0,1],1,(_,_,_) =>
        {
            calls++;
            return Task.FromResult(AgentModelJson.Parse<DecisionBatches.Answer>("{\"decisions\":[{"));
        }, _ => null, Restart(),default);
        await Assert.ThrowsAsync<AgentModelJsonException>(Run);
        await Assert.ThrowsAsync<AgentModelJsonException>(Run);
        Assert.Equal(3,calls);
    }

    [Fact]
    public void Sections_are_lossless_and_rank_specific_evidence()
    {
        var text = new string('x', 127) + "🎁" + new string('a', 250) + " ownership";
        var index = new EvidenceSections(text,128);
        Assert.Equal(text, string.Concat(index.Offsets.Select(i=>index.Read(i).Text)));
        Assert.Contains("ownership", Assert.Single(index.Select("ownership",1)).Text);
        Assert.Throws<ArgumentOutOfRangeException>(()=>index.Read(-1));
    }

    [Fact]
    public void A_criterion_requires_an_exact_match_even_if_another_issue_quotes_it()
    {
        var id=Guid.NewGuid();
        var link=WorkObligation.Link(id,"Record subsequent decision");
        Assert.True(WorkObligation.Matches([link],id,"Record subsequent decision","Record subsequent decision"));
        Assert.False(WorkObligation.Matches([link],id,"Record","Record subsequent decision"));
        Assert.False(WorkObligation.Matches([link],Guid.NewGuid(),"Record subsequent decision","Record subsequent decision"));
        Assert.True(WorkObligation.Matches([new("WorkItem",id)],id,"Deferred","Evidence to collect: Deferred\n\nReview basis"));
    }
}
