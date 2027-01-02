using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.Tests;

public sealed class ResolutionRelationshipTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private const string Controls = "docs/controls.md";
    private const string Score = "docs/score.md";

    private static WorkRefinementRequest Request(params Guid[] findings) =>
        ScopedWorkRefinementTests.Request() with {
            FindingIds = findings, ReviewOwnerId = Guid.NewGuid(),
            Kinds = [new("Task", "task", true, null)],
            Constraints = ["Separate review tickets are required now."]
        };

    private static WorkRefinementItem Item(params string[] paths) =>
        new("Task", "Guide", "Prepare guide", ["Independently reviewed"], null, [], "third-party-capable-author")
            { PlannedEdits = paths };

    private static WorkRefinementDraft Draft(WorkRefinementItem[] items, params FindingDisposition[] links) =>
        new("Deliver the corrections", items) {
            Register = new(links, [], items.SelectMany(i => i.PlannedEdits!).ToArray(), [])
        };

    private static FindingDisposition Link(Guid finding, int i) => new(finding,"next","Correct the guide",i);

    [Theory]
    [InlineData("period")]
    [InlineData("documents")]
    [InlineData("common")]
    [InlineData("guide")]
    [InlineData("review")]
    public async Task Model_choices_and_rejections_use_only_the_visible_inputs(string scenario)
    {
        var request = Request(A,B) with {
            Kinds = [.. ScopedWorkRefinementTests.Request().Kinds, new("Bug","general.bug.v1",true,"Story")],
            Roles = [new("game-engineer","Artifact","specialist-execution")]
        };
        var old = ScopedWorkRefinementTests.Draft();
        var review = new RefinementReview(old with { Items = old.Items.Select(i =>
            i.RoleKey == null ? i : i with {RoleKey="game-engineer"}).ToArray() }, "Check scope",
            [new(A,"First observation"),new(B,"Second observation")]);
        var board = JsonSerializer.Deserialize<WorkBoardDetail>("{}")! with {
            Board = JsonSerializer.Deserialize<WorkBoardSummary>("{}")! with { ManagerOrganizationUserId=request.ReviewOwnerId!.Value },
            Items=[]
        };
        using var client = new AgentModelJsonTests.ScriptedClient(Enumerable.Range(1,3).Select(n =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures",$"refinement-qwen-{scenario}-{n}.json"))).ToArray());
        var failure = await Assert.ThrowsAsync<AgentModelJsonException>(() =>
            RefinementRecovery.ReviseAsync(request,review,"Synthetic fixture",board,client,default));
        Assert.Equal(3,client.Calls.Count);
        if (scenario == "review")
        {
            Assert.Contains("2 coverage entries",client.Calls[1].Last().Text);
            Assert.Contains("coverage[0].kind",client.Calls[2].Last().Text);
            Assert.Contains("coverage[0].kind",failure.Message);
        }
        else if (scenario == "common")
        {
            Assert.Contains("increments[1]",failure.Message);
            Assert.All(client.Calls.Skip(1), call => Assert.Contains("records/june.md",call.Last().Text));
        }
        else if (scenario == "guide")
        {
            Assert.Contains("guide/both.md",failure.Message);
            Assert.All(client.Calls.Skip(1),call => Assert.Contains("one writer",call.Last().Text));
        }
        else Assert.Contains("Amend only existing executable proposals",failure.Message);
        var input = JsonSerializer.Deserialize<JsonElement>(client.Calls[0].Last().Text!);
        var offered = Assert.Single(input.GetProperty("proposed").EnumerateArray());
        Assert.Equal(2,offered.GetProperty("index").GetInt32());
        Assert.Equal("Task",offered.GetProperty("item").GetProperty("kind").GetString());
    }

    [Theory]
    [InlineData("common-001")]
    [InlineData("common-002")]
    [InlineData("period-001")]
    [InlineData("quotes-001")]
    [InlineData("non-executable-amendments")]
    public async Task Recorded_singleton_selection_does_not_spend_a_correction(string fixture)
    {
        var correction = fixture == "non-executable-amendments";
        var request = Request(correction || fixture == "quotes-001" ? [A] : [A,B]) with {
            Kinds = ScopedWorkRefinementTests.Request().Kinds, Roles = [new("game-engineer","Artifact","specialist-execution")]
        };
        var old = ScopedWorkRefinementTests.Draft();
        var review = new RefinementReview(old with { Items = old.Items.Select(i =>
            i.RoleKey == null ? i : i with {RoleKey="game-engineer"}).ToArray() }, "Check scope",
            request.FindingIds!.Select(id => new RefinementFinding(id,"Check source")).ToArray());
        var board = JsonSerializer.Deserialize<WorkBoardDetail>("{}")! with {
            Board = JsonSerializer.Deserialize<WorkBoardSummary>("{}")! with { ManagerOrganizationUserId=request.ReviewOwnerId!.Value },
            Items=[]
        };
        static string Read(string name) => File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory,"Fixtures","refinement-"+name+".json"));
        using var client = new AgentModelJsonTests.ScriptedClient(Read(fixture),"""{"value":null}""","""{"value":null}""");
        var draft = await RefinementRecovery.ReviseAsync(request,review,"Synthetic fixture",board,client,default);
        Assert.Equal(correction ? 3 : 1,client.Calls.Count);
        if (correction)
        {
            Assert.Contains("Reference 0",client.Calls[1].Last().Text);
            Assert.Contains("Reference 1",client.Calls[2].Last().Text);
            Assert.All(client.Calls.Skip(1), call => Assert.DoesNotContain("increments", call.Last().Text));
            Assert.Equal("Restrict prior proposal to internal read-only analysis", draft.Register!.Retained[2].Title);
            Assert.StartsWith("Compare Elm and Pine", draft.Items.Last().Title);
        }
        Assert.Equal([2],draft.Register!.Findings.Last().Contributions());
        // Preserve the original semantic miss for independent review. The May draft was never published.
        if (fixture == "period-001")
        {
            Assert.Empty(draft.Register.Findings.First().Contributions());
            Assert.Equal("retained",draft.Register.Findings.First().Kind);
            Assert.Equal(["records/june.md"],draft.Register.PlannedEdits);
        }
    }

    [Theory]
    [InlineData("edition/en", "edition/fr")]
    [InlineData("ledger/2026-10", "ledger/2026-11")]
    public void Reordered_identical_titles_reuse_the_selected_source_after_reload(string first,string second)
    {
        var identities = PlanningObligationCatalog.Bind([], [new("Review", [first]),new("Review",[second])],"approved");
        var reverse = PlanningObligationCatalog.Bind([], [new("Review",[second]),new("Review",[first])],"approved");
        Assert.Equal(identities[0].Key,reverse[1].Key);
        Assert.Equal(identities[1].Key,reverse[0].Key);
        var retained = PlanningObligationCatalog.Bind([identities[1]],
            [new("Review",[second],0),new("New observation",["other"])],"approved",true);
        Assert.Equal(2,retained.Select(x => x.Key).Distinct().Count());
        var restored = JsonSerializer.Deserialize<PlanningObligationIdentity[]>(JsonSerializer.Serialize(identities))!;
        var reordered = PlanningObligationCatalog.Bind(restored,[new("Review",[second],1),new("Review",[first],0)],"approved");
        Assert.Equal(2,reordered.Select(r => r.Key).Distinct().Count());
        Assert.Equal(identities[0].Key,reordered[1].Key);
        Assert.Equal(identities[1].Key,reordered[0].Key);
        Assert.Throws<ArgumentException>(() => PlanningObligationCatalog.Bind(restored,
            [new("Review",[first],0),new("Review",[second],0)],"approved"));
    }

    [Fact]
    public void An_incomplete_shared_resolution_cannot_authorize_the_remaining_workers()
    {
        var session = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var group = RefinementPublication.Group(["a","b","c"]);
        WorkItem Member(string name) => JsonSerializer.Deserialize<WorkItem>("{}")! with {
            Id=Guid.NewGuid(), Status="Ready", ProposalProvenance=new(session,"accepted",name),
            Planning=new(["Inspect"],["Verify"],[group,
                (new EvidenceWriteScope([name+".md"],[A]) { SharedFindings=[A], ResolutionOwnerId=owner }).Constraint()])
        };
        var a = Member("a");
        var b = Member("b");
        var c = Member("c");
        Assert.True(RefinementPublication.Complete(a,[a,b,c]));
        Assert.True(RefinementPublication.Complete(a,[a,b,c with { Status="Completed" }]));
        Assert.False(RefinementPublication.Complete(a,[a,b,c with { Status="Cancelled" }]));
        Assert.False(RefinementPublication.Complete(a,[a,b,c with { Id=b.Id }]));
        Assert.False(RefinementPublication.Complete(a with { Id=Guid.NewGuid() },[a,b,c]));
    }

    [Fact]
    public void Analysis_must_explicitly_disclaim_edits_and_cannot_reserve_an_output()
    {
        var request = Request(A);
        var read = Item() with { ReadOnly=true };
        var draft = Draft([read],Link(A,0));
        ScopedWorkRefinement.Validate(draft,request);
        var scope = RefinementRecovery.ScopeFor(draft,0,request.ReviewOwnerId);
        Assert.Throws<InvalidOperationException>(() => scope.VerifyChanges(["purchase.json"]));
        Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(Draft([Item()],Link(A,0)),request));
        Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(
            Draft([read with { Claims=[new("output",Guid.NewGuid(),"order",ResourceAccess.Write)] }],Link(A,0)),request));
    }

    [Fact]
    public void Ambiguous_legacy_link_requires_clarification_without_replacing_a_known_contribution()
    {
        var request = Request(A,B);
        var known = Link(A,0);
        var missing = new FindingDisposition(B,"next","Unknown contribution");
        var original = Draft([Item(Controls)],known,missing);
        Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(original,request));
        var waiting = Draft([Item(Controls)],known,new(B,"clarify","Select the source",OwnerId:request.ReviewOwnerId));
        ScopedWorkRefinement.Validate(waiting,request);
        var repaired = Draft([waiting.Items[0],Item(Score)],known,Link(B,1));
        ScopedWorkRefinement.Validate(repaired,request);
        Assert.Equal([0],repaired.Register!.Findings[0].Contributions());
        Assert.Equal([1],repaired.Register.Findings[1].Contributions());
        Assert.Null(missing.ProposedIndex);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Structural_validation_is_separate_from_authorized_interpretation(bool separate, bool split)
    {
        var request = Request(A,B);
        if (!separate) request = request with { Constraints = ["Combined review allowed."] };
        var draft = split ? Draft([Item(Controls),Item(Score)],Link(A,0),Link(B,1))
            : Draft([Item(Controls,Score)],Link(A,0),Link(B,0));
        ScopedWorkRefinement.Validate(draft,request);
    }

    [Theory]
    [InlineData("unlinked")]
    [InlineData("duplicate")]
    [InlineData("overlap")]
    [InlineData("role")]
    [InlineData("title")]
    [InlineData("self-dependency")]
    public void Malformed_legacy_proposals_remain_invalid(string fault)
    {
        var second = fault switch {
            "overlap" => Item(Controls),
            "role" => Item(Score) with { RoleKey = "outside-offer" },
            "title" => Item(Score) with { Title = "" },
            "self-dependency" => Item(Score) with { PrerequisiteIndexes = [1] },
            _ => Item(Score)
        };
        var one = fault is "duplicate" or "unlinked";
        var links = fault == "unlinked" ? new[] {Link(A,0)} : [Link(A,0), Link(one ? A : B,1)];
        Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(
            Draft([Item(Controls),second],links), one ? Request(A) : Request(A,B)));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void Only_overlapping_writes_compete_for_a_resource(bool samePath, bool sameFinding)
    {
        var first = new EvidenceWriteScope([Controls],[A]);
        var second = new EvidenceWriteScope([samePath ? Controls : Score],[sameFinding ? A : B]);
        Assert.Equal(samePath,first.ConflictsWith(second));
        Assert.Equal(samePath,second.ConflictsWith(first));
    }

    [Theory]
    [InlineData("[0,1]",true)]
    [InlineData("[1,0]",true)]
    [InlineData("[0,1,1]",false)]
    [InlineData("[0,1,2]",false)]
    [InlineData("[]",false)]
    public void One_accountable_resolution_can_require_several_contributions(string indexes, bool valid)
    {
        var link = JsonSerializer.Deserialize<FindingDisposition>($$"""
            {"findingId":"{{A}}","kind":"contributions","reason":"Both changes","proposedIndexes":{{indexes}}}
            """,JsonSerializerOptions.Web)!;
        var draft = Draft([Item(Controls),Item(Score)],link,Link(B,1));
        var request = Request(A,B);
        if (!valid) Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(draft,request));
        else {
            ScopedWorkRefinement.Validate(draft,request);
            Assert.Equal([A], RefinementRecovery.ScopeFor(draft,0,request.ReviewOwnerId).FindingIds);
            Assert.Equal([A,B], RefinementRecovery.ScopeFor(draft,1,request.ReviewOwnerId).FindingIds);
        }
    }
}
