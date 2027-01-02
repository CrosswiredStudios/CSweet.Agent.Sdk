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
    public async Task Changed_shared_source_reopens_only_its_claims_and_duplicate_edits_leave_other_editions_intact()
    {
        var calls = new List<int[]>();
        Task<IReadOnlyList<DecisionBatches.Decision>> Run(string source) => DecisionBatches.ResolveBoundAsync("editions",
            [new(11, source), new(32, "independent"), new(18, source)], 3, (ids, errors, _) =>
            {
                calls.Add([..ids]);
                if (calls.Count == 1) return Task.FromResult(new DecisionBatches.Answer(
                    [new(32,"other","retain"), new(18,source,"first"), new(11,source,"second"), new(11,source,"ambiguous")]));
                if (calls.Count == 2) Assert.Contains("Item 11", Assert.Single(errors));
                return Task.FromResult(new DecisionBatches.Answer(ids.Reverse().Select(i =>
                    new DecisionBatches.Decision(i, source, "revised")).ToArray()));
            }, d => d.Choice == (d.Item == 32 ? "other" : source) ? null : "unsupported source", Restart(), default);
        Assert.Equal("first", (await Run("one"))[2].Reason);
        var revised = await Run("two");
        Assert.Equal(["two","other","two"], revised.Select(d => d.Choice));
        Assert.Equal("retain", revised[1].Reason);
        Assert.Equal(revised, await Run("two"));
        Assert.Collection(calls, c => Assert.Equal([11,32,18],c), c => Assert.Equal([11],c), c => Assert.Equal([11,18],c));
    }

    [Fact]
    public async Task Interrupted_correction_survives_restart_smaller_batch_and_different_contributor()
    {
        var calls = new List<string>();
        Task<IReadOnlyList<DecisionBatches.Decision>> Run(string contributor, int size, int limit) =>
            DecisionBatches.ResolveBoundAsync("location-report", [new(1,"west"),new(2,"east")],size,(ids,errors,_) =>
            {
                calls.Add(contributor);
                if (calls.Count > 1) Assert.Equal([2], ids);
                if (calls.Count == 2) throw new IOException("Interrupted during correction.");
                return Task.FromResult(new DecisionBatches.Answer(ids.Select(i =>
                    new DecisionBatches.Decision(i,i == 1 ? "ok" : "bad",contributor)).ToArray()));
            }, d => d.Choice == "ok" ? null : "missing evidence for location", Restart(), default,limit);
        await Assert.ThrowsAsync<IOException>(() => Run("first",2,2));
        var error = await Assert.ThrowsAsync<AgentModelJsonException>(() => Run("second",1,5));
        Assert.Contains("Item 2: missing evidence", error.Message);
        await Assert.ThrowsAsync<AgentModelJsonException>(() => Run("third",2,5));
        Assert.Equal(["first","first","second"], calls);
    }

    [Fact]
    public async Task A_changed_candidate_still_uses_the_original_repair_allowance()
    {
        var attempts=0;
        Task<IReadOnlyList<DecisionBatches.Decision>> Run(string revision) =>
            DecisionBatches.ResolveBoundAsync("same-report",[new(2,revision)],1,(_,_,_) =>
            {
                if (++attempts == 2) throw new IOException("Interrupted after dispatch.");
                return Task.FromResult(new DecisionBatches.Answer([new(2,"bad","Invalid evidence")]));
            },_=>"missing proof",Restart(),default,1);
        await Assert.ThrowsAsync<IOException>(()=>Run("one"));
        var exhausted=await Assert.ThrowsAsync<AgentModelJsonException>(()=>Run("two"));
        Assert.Contains("missing proof",exhausted.Problem);
        Assert.Equal(2,attempts);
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
