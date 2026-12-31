using CSweet.WorkManagement.Contracts;
using System.Text.Json;
using Xunit;

namespace CSweet.Agent.SDK.Tests;

public sealed class WorkProposalAdmissionTests
{
    [Theory]
    [InlineData("both",true)]
    [InlineData("missing",false)]
    [InlineData("different",false)]
    [InlineData("outdated",false)]
    public void O2_combining_sources_cannot_transfer_a_previous_verdict(string current,bool valid)
    {
        WorkOutcomeProof previous = new(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),"observed");
        WorkRequiredOutcome Row(string month,WorkOutcomeProof proof,bool verified) =>
            new(month,month,"criterion",Guid.NewGuid(),1,null,[],new(month,"Audited",Proofs:[proof]),1,
                verified?"Verified":"Unverified",[],[new(proof.StageId,proof.AttemptId,Guid.NewGuid(),
                    proof.CandidateDigest,month,DateTimeOffset.UnixEpoch)]);
        var rows = new[]{Row("October",previous,true), Row("November",current switch {
            "different" => previous with {AttemptId=Guid.NewGuid()},
            "outdated" => previous with {CandidateDigest="updated"},
            _=>previous
        },current!="missing")};
        WorkOutcomePage page=new(Guid.NewGuid(),new(1,1,"approved"),null,rows,null,[],false,2);
        WorkProposalReview review=new(Guid.NewGuid(),Guid.NewGuid(),"draft",[new("note","body",true)],[
            new("report","File the current notice",["October"],["note"],false),
            new("counts","Retain both counts",["October","November"],[],false){ReusedProofs=[previous]}]);
        if (valid) WorkProposalAdmission.Validate(review,page,page.Basis);
        else Assert.Throws<ArgumentException>(()=>WorkProposalAdmission.Validate(review,page,page.Basis));
    }

    [Theory]
    [InlineData("linked")]
    [InlineData("different-work")]
    [InlineData("unverified")]
    [InlineData("absent-observation")]
    public void Existing_selection_reuses_only_the_exact_observed_approval(string variant)
    {
        var response = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-glimmer-implicit-proof.json")));
        var selections = response.GetProperty("results").Deserialize<WorkResultSelection[]>(JsonSerializerOptions.Web)!;
        var id = Guid.NewGuid();
        WorkOutcomeProof proof = new(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),"current");
        WorkRequiredOutcome guide = new("guide","Preserve controls","criterion",Guid.NewGuid(),1,null,[],
            new("guide","Accepted guide",WorkItemIds:[variant=="different-work"?Guid.NewGuid():id],Proofs:[proof]),1,
            variant=="unverified"?"Unverified":"Verified",[],variant=="absent-observation"?[]:
                [new(proof.StageId,proof.AttemptId,Guid.NewGuid(),"current","Controls",DateTimeOffset.UnixEpoch)]);
        WorkRequiredOutcome score = new("score","Update score","outcome",Guid.NewGuid(),1,null,[],null,0,"Unverified",[],[]);
        WorkItem done = new(id,Guid.NewGuid(),null,null,"Task","Guide","Controls","Completed","Medium",1,1,1,null);
        WorkRefinementDraft draft = new("Correction",[
            new("Epic","Manual","Manual",["Review"],null,[],null),
            new("Story","Scoring","Scoring",["Review"],0,[],null),
            new("Task","Correct points","Scoring",["10 per brick"],1,[],"writer")]);
        foreach (var rows in new[] { new[]{guide,score},new[]{score,guide} })
        {
            var catalog = new WorkResultCatalog(new(Guid.NewGuid(),new(1,1,"basis"),null,rows,null,[],false,2),[done]);
            var prior=JsonSerializer.SerializeToElement(catalog.Evidence).GetProperty("sources")[0].GetProperty("acceptedProofs");
            var linked=prior.EnumerateArray().SelectMany(p=>p.GetProperty("existingIndexes").EnumerateArray())
                .Select(i=>i.GetInt32()).ToArray();
            if(variant=="linked") Assert.Equal(0,Assert.Single(linked));
            else Assert.Empty(linked);
            if (variant is "unverified" or "absent-observation") Assert.Empty(catalog.VerifiedRequirementIndexes);
            else Assert.Equal(guide.Statement,catalog.ApprovedRequirements[Assert.Single(catalog.VerifiedRequirementIndexes)]);
            var results = catalog.Bind(selections,draft,"proposal");
            Assert.Equal(id,Assert.Single(results[0].ExistingWorkItemIds!));
            if (variant=="linked") Assert.Equal(proof,Assert.Single(results[0].ReusedProofs!));
            else Assert.Empty(results[0].ReusedProofs!);
            Assert.Empty(results[1].ReusedProofs!);
            Assert.Equal("score",Assert.Single(results[1].OutcomeKeys));
            var omitted = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,"Fixtures","refinement-glimmer-preserve-approved.json")));
            foreach (var reply in omitted.EnumerateArray())
            {
                var delta = reply.GetProperty("results").Deserialize<WorkResultSelection[]>(JsonSerializerOptions.Web)!;
                if (variant is "unverified" or "absent-observation")
                {
                    Assert.Throws<ArgumentException>(() => catalog.Bind(delta,draft,"proposal"));
                    continue;
                }
                var retained = Assert.Single(catalog.Bind(delta,draft,"proposal"),r => r.Key=="guide");
                Assert.Empty(retained.ProposalItemKeys);
                Assert.Equal("guide",Assert.Single(retained.OutcomeKeys));
                Assert.Equal(proof,Assert.Single(retained.ReusedProofs!));
            }
        }
    }

    [Theory]
    [InlineData("handbook",true)]
    [InlineData("split",true)]
    [InlineData("many",true)]
    [InlineData("missing-assignment",false)]
    [InlineData("separate",false)]
    [InlineData("separate-reversed",false)]
    [InlineData("duplicate",false)]
    [InlineData("same-meaning",false)]
    [InlineData("different-source",true)]
    [InlineData("parent",false)]
    [InlineData("unassigned",false)]
    [InlineData("missing-source",false)]
    [InlineData("finding-only",false)]
    [InlineData("stale-proof",false)]
    [InlineData("reuse",true)]
    [InlineData("wrong-revision",false)]
    [InlineData("restricted",false)]
    public void Reviewed_results_must_preserve_required_separation_and_cover_the_basis(string variant,bool valid)
    {
        WorkOutcomeBasis basis = new(1,1,"revision");
        WorkOutcomeProof proof = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),"candidate");
        WorkRequiredOutcome Source(string key) => new(key,key,"outcome",Guid.NewGuid(),1,null,[],
            new(key,"Prior proof",Proofs:[proof]),1,"Verified",[],
            [new(proof.StageId,proof.AttemptId,Guid.NewGuid(),proof.CandidateDigest,"check",DateTimeOffset.UnixEpoch)]);
        WorkOutcomePage page = new(Guid.NewGuid(),basis,null,
            [Source("first"),Source("second"),Source("reported") with { FindingId=Guid.NewGuid(),Origin="finding" }],
            null,variant=="restricted"? ["restricted"]:[],false,3);
        WorkProposedResult a = new("a","One",["first"],["a1"],false);
        WorkProposedResult b = new("b","Two",["second"],["a1"],false);
        var items = new List<WorkProposedItem> { new("parent","container",false),new("a1","body",true) };
        if (variant is "split" or "many" or "duplicate" or "unassigned" or "same-meaning" or "different-source")
        {
            items.Add(new("b1",variant=="duplicate"?"body":"other",true));
            if (variant!="unassigned") b = b with { ProposalItemKeys=variant=="many"?["a1","b1"]:["b1"],SeparateReview=variant=="split" };
        }
        if (variant=="separate-reversed") a = a with { SeparateReview=true };
        if (variant=="same-meaning") a = a with { OutcomeKeys=["first","second"] };
        b=variant switch
        {
            "same-meaning" => b with { Statement=" One ",OutcomeKeys=["second","first"] },
            "different-source" => b with { Statement="One" },
            "separate" => b with { SeparateReview=true },
            "missing-assignment" => b with { ProposalItemKeys=[] },
            "parent" => b with { ProposalItemKeys=["parent"] },
            "missing-source" => b with { OutcomeKeys=["first"] },
            "finding-only" => b with { OutcomeKeys=["reported"] },
            "reuse" or "stale-proof" => b with { ProposalItemKeys=[], ReusedProofs=[variant=="reuse"?proof:proof with { CandidateDigest="old" }] },
            _ => b
        };
        WorkProposalReview review=new(Guid.NewGuid(),Guid.NewGuid(),"draft",items.ToArray(),[a,b]);
        var error=Record.Exception(() => WorkProposalAdmission.Validate(review,page,
            variant=="wrong-revision"? basis with { CoverageRevision=0 }:basis));
        if (valid) Assert.Null(error);
        else Assert.True(error is ArgumentException or InvalidOperationException, error?.ToString() ?? "Incorrect approval");
    }
}
