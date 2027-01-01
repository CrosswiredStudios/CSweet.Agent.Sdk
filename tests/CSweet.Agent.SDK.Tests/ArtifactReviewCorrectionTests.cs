using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK.Tests;

public sealed class ArtifactReviewCorrectionTests
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("checklist")] [InlineData("json")] [InlineData("null")]

    public async Task CorrectsSchemaWithExactCriteriaWithoutChangingVerdictOrRereadingSourceOnEachCorrection(string fault)
    {
        var f=new Fixture();var valid=f.Report(false);
        var invalid=fault switch {
            "checklist"=>Encode(valid with {Criteria=Enumerable.Range(0,8).Select(i=>new WorkDeliveryCriterionResult("Checklist "+i,false,"Actual finding remains")).ToArray()}),
            "json"=>"{not valid JSON",
            "null"=>Encode(valid with {Criteria=null!}),
            "identity"=>Encode(valid with {ArtifactId=Guid.NewGuid(),RevisionId=Guid.NewGuid(),Sha256=new string('b',64)}),
            _=>Encode(valid with {Passed=true})
        };
        using var client=new Client((calls,messages)=> {
            if(calls==1)return invalid;
            var feedback=messages.Last().Text;
            Assert.Contains("exact artifact revision review",feedback);

            return Encode(valid);
        });
        var outcome=await f.Run(client);
        Assert.Equal(2,client.Calls);Assert.Equal(2,f.ArtifactReads);
        Assert.Equal("changes_requested",outcome.OutcomeCode);
        var report=outcome.Output.Deserialize<WorkArtifactQualityResult>(Json)!;
        Assert.False(report.Passed);Assert.Equal(valid.Findings,report.Findings);
        Assert.Equal(f.Criterion,Assert.Single(report.Criteria).Criterion);
    }

    [Fact]
    public async Task StopsAfterOneCorrectionAndReportsTheUnacceptedJudgment()
    {
        var f=new Fixture();using var client=new Client((_,_)=>Encode(f.Report(true) with {Criteria=[]}));
        var error=await Assert.ThrowsAsync<AgentModelJsonException>(()=>f.Run(client));
        Assert.Equal(2,client.Calls);Assert.Equal(1,f.ArtifactReads);
        Assert.Contains("exact artifact revision review",error.Message);
        Assert.Contains("judgment for each criterion",error.Message);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ReauthorizesPlanningAndExactDocumentBeforeAcceptingVerdict(bool changedDocument)
    {
        var f=new Fixture();using var client=new Client((_,_)=> {
            if(changedDocument)f.Content="Changed document";else f.Item=f.Item with {PlanningRevision=2};
            return Encode(f.Report(true));
        });
        var error=await Assert.ThrowsAsync<InvalidOperationException>(()=>f.Run(client));
        Assert.Contains("changed during review; no verdict was accepted",error.Message);
    }

    [Fact]
    public async Task ReviewsMultipleCriteriaWithoutCopyingTheirIdentities()
    {
        var f=new Fixture();var criteria=Enumerable.Range(0,6).Select(i=>"Exact criterion "+i).ToArray();
        f.Item=f.Item with {Planning=new(["Requirement"],criteria)};
        var report=f.Report(true) with {Criteria=criteria.Select(c=>new WorkDeliveryCriterionResult(c,true,new string('e',1500))).ToArray()};
        Assert.InRange(Encode(report).Length,9000,24000);
        using var client=new Client((_,_)=>Encode(report));var outcome=await f.Run(client);
        Assert.Equal("passed",outcome.OutcomeCode);Assert.Equal(1,client.Calls);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ModelCannotChangeCopiedIdentityOrComputeItsOwnVerdict(bool inventedPass)
    {
        var f = new Fixture();
        using var client = new Client((_, _) => Encode(f.Report(false) with {
            ArtifactId = Guid.NewGuid(), RevisionId = Guid.NewGuid(), Sha256 = new string('b', 64), Passed = inventedPass }));
        var outcome = await f.Run(client);
        Assert.Equal("changes_requested", outcome.OutcomeCode);
        var result = outcome.Output.Deserialize<WorkArtifactQualityResult>(Json)!;
        Assert.Equal(f.Artifact, result.ArtifactId); Assert.Equal(f.Revision, result.RevisionId);
        Assert.Equal(f.Sha, result.Sha256); Assert.Equal(1, client.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AssignedReviewProvidesSeparationEvidenceWithoutOverwritingARecordedRejection(bool repeated)
    {
        var f = new Fixture();
        var author = new WorkStageAssignment("specialist-execution","AgentInstallation",Guid.NewGuid(),Guid.NewGuid());
        var reviewer = new WorkStageAssignment("quality","AgentInstallation",Guid.NewGuid(),f.Reviewer);
        f.Item = f.Item with { StageAssignments = [author,reviewer], Planning = new(["Controls"],
            ["docs/controls.md exists as a standalone document", "The guide accurately documents arrow keys for movement",
             "The guide accurately documents space to launch",
             "The guide is independently reviewed by a reviewer separate from its author before acceptance"]) };
        const string recorded = """
            {"summary":"The supplied content documents arrow-key movement and space-bar launch, but no evidence shows independent review by a reviewer separate from the author before acceptance.","criteria":[{"satisfied":true,"evidence":"Supplied content is a standalone '# Controls' guide for the brick game, matching the planned docs/controls.md deliverable."},{"satisfied":true,"evidence":"Content lists Left, Right, Up, and Down arrow keys under Movement with corresponding directions."},{"satisfied":true,"evidence":"Content states: 'Press the space bar to launch.' under Launch."},{"satisfied":false,"evidence":"Review evidence contains only an authorized-collaborators list and a vision artifact reference; it identifies no author, no separate reviewer, and no independent review record or acceptance decision."}],"findings":["Criterion 4: Independent review by a reviewer separate from the author is not evidenced. The collaborators list does not establish authorship, reviewer identity, separation, or a completed review before acceptance."]}
            """;
        const string repeatedDenial = """
            {"summary":"The supplied content documents arrow-key movement and Space to launch as a standalone controls guide, but no completed independent review by a separate reviewer is recorded in the evidence; the pending review and a statement that review is required do not satisfy that criterion.","criteria":[{"satisfied":true,"evidence":"Supplied content is a standalone '# Controls' guide for the brick game, presented as the docs/controls.md deliverable with no source code."},{"satisfied":true,"evidence":"Movement section lists left, right, up, and down arrow keys with corresponding movement directions."},{"satisfied":true,"evidence":"Launch section states: 'Press Space to launch.'"},{"satisfied":false,"evidence":"independentAssignment is true and the guide states independent review is required, but reviewEvidence contains only the approved source and authorized collaborators; no completed review by a reviewer separate from the author is recorded, and this pending review cannot establish a prior review."}],"findings":["Record a completed independent review by a reviewer separate from the author before acceptance; the current evidence shows only that such review is required and that collaborators exist."]}
            """;
        using var client = new Client((_,messages) =>
        {
            var input = JsonSerializer.Deserialize<JsonElement>(messages.Last().Text);
            Assert.True(input.GetProperty("independentAssignment").GetBoolean());
            return repeated ? repeatedDenial : recorded;
        });
        var verdict = await f.Run(client);
        Assert.Equal("changes_requested",verdict.OutcomeCode);
        Assert.Single(verdict.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        f.Item = f.Item with { StageAssignments = [author with { OrganizationUserId=reviewer.OrganizationUserId },reviewer] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Run(client));
        f.Item = f.Item with { StageAssignments = [author with { AgentInstallationId=f.Reviewer },reviewer] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Run(client));
        Assert.Equal(1,client.Calls);
    }

    private static string Encode(WorkArtifactQualityResult report)=>JsonSerializer.Serialize(report,Json);
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(true,true)]
    public async Task Missing_source_inspection_cannot_approve_unsupported_specifics(bool broadCriterion, bool convention=false)
    {
        var f = new Fixture("# Controls\n\n## Arrow Keys\n\nUse the arrow keys to move:\n\n- **Left Arrow** — Move left\n- **Right Arrow** — Move right\n- **Up Arrow** — Move up\n- **Down Arrow** — Move down\n\n## Space\n\n- **Space** — Launch");
        var criteria = new[] { "docs/controls.md exists as a standalone document", "The guide documents the arrow keys", "The guide documents space to launch", "No source code files are changed" };
        if (broadCriterion) criteria = ["controls guide is accurate"];
        f.Item = f.Item with { Planning = new(["Publish a standalone guide for the arrow keys and space to launch."],
            criteria,[new EvidenceWriteScope(["docs/controls.md"],[Guid.NewGuid()]).Constraint()]) };
        // Glimmer, documents-delivery-002. Every topic was present, including unverified behavior.
        const string recorded = """
            {"criteria":[{"evidence":"Submitted content is a standalone Markdown document titled Controls with its own sections, not embedded in source code.","satisfied":true},{"evidence":"Document lists Left, Right, Up, and Down Arrow keys with movement actions.","satisfied":true},{"evidence":"Document has a Space section stating Space — Launch.","satisfied":true},{"evidence":"Planned edits and submitted content target only docs/controls.md; no source code content is included or changed.","satisfied":true}],"findings":[],"summary":"The submitted docs/controls.md satisfies all supplied acceptance criteria for this independently assigned revision."}
            """;
        using var client = new Client((call,messages) =>
        {
            // Glimmer, frozen-21. Recognized the alternative, then waived it on convention.
            if (call == 1 && convention) return """
                {"sourceReview": {"alternatives": "An alternative consistent with the approved pitch alone would be that arrow keys perform some non-directional action other than moving in the direction indicated, since the pitch names only 'the arrow keys and space to launch' without enumerating directions. That alternative is ruled out as a material defect by the conventional, directly derivable mapping of each arrow key to movement in its indicated direction, which is the only ordinary reading of an arrow-key movement guide; no approved evidence suggests a different mapping. No alternative consistent with the evidence makes 'Space — Launch' false, as the pitch explicitly states space is to launch.", "unsupportedClaims": []}, "criteria": [{"evidence": "Submitted docs/controls.md lists Left/Right/Up/Down arrows for moving in the corresponding direction and Space for Launch, matching the approved pitch requirement for a standalone text guide in docs/controls.md for the arrow keys and space to launch. Independent assignment is true, satisfying the separate author/review requirement for this deliverable.", "satisfied": true}], "findings": [], "summary": "Controls guide accurately covers arrow-key movement and Space to launch as specified in the approved source, with independent assignment."}
                """;
            // Glimmer, grounding-001. A general description was mistaken for proof of a mapping.
            if (call == 1) return broadCriterion ? """
                {"criteria": [{"evidence": "Submitted docs/controls.md lists Left/Right/Up/Down arrows for movement and Space to launch, matching the approved source's requested guide for arrow keys and space to launch.", "satisfied": true}, {"evidence": "All factual details are limited to the arrow-key movement mapping and Space launching stated or directly implied by the approved source; no unsupported scoring, code, or other game specifics are asserted.", "satisfied": true}], "findings": [], "summary": "The controls guide accurately reflects the approved source and contains no unsupported factual assertions."}
                """ : recorded;
            var checks = JsonSerializer.Deserialize<JsonElement>(messages.First(m => m.Role == ChatRole.User).Text)
                .GetProperty("acceptanceCriteria");
            Assert.Equal(criteria.Length,checks.GetArrayLength());
            return JsonSerializer.Serialize(new { summary="All topics covered but the added details lack support.",
                sourceReview=new[] { new { claim="Vertical movement",basis="assumption",reason="Horizontal movement alone would satisfy this source." } },
                criteria = checks.EnumerateArray().Select(_ => new { satisfied=true,evidence="Present" }),
                findings=Array.Empty<string>() });
        });
        var verdict = await f.Run(client);
        Assert.Equal("changes_requested",verdict.OutcomeCode);
        var result = verdict.Output.Deserialize<WorkArtifactQualityResult>(Json)!;
        Assert.Equal(criteria,result.Criteria.Select(c => c.Criterion));
        Assert.Contains("Vertical movement",Assert.Single(result.Findings));
        Assert.Contains("Horizontal movement",result.Summary);
        Assert.Equal(2,client.Calls);
    }

    [Fact]
    public async Task A_draft_cannot_supply_its_own_source_for_a_paraphrase()
    {
        var f = new Fixture("# Controls\n\n## Arrow Keys\n\nUse the arrow keys to move:\n\n- **Left Arrow** — Move left\n- **Right Arrow** — Move right\n- **Up Arrow** — Move up\n- **Down Arrow** — Move down\n\n## Space\n\n- **Space** — Launch");
        const string source = "Publish a standalone text guide in docs/controls.md for the arrow keys and space to launch.";
        var package = Guid.NewGuid();
        var member = new ArtifactPackageMemberDigest(f.SourceId,Guid.NewGuid(),"brief",
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source))));
        f.Source = new(f.SourceId,"Approved source","brief","Accepted",member.AcceptedRevisionId,member.AcceptedRevisionId,null,null,null,
            [new(member.AcceptedRevisionId,1,null,source,member.Sha256,"Accepted",DateTimeOffset.UtcNow,null,null)]);
        f.Item = f.Item with { Planning = new(["Publish the guide."],["controls guide is accurate"],
            [new EvidenceWriteScope(["docs/controls.md"],[Guid.NewGuid()]).Constraint()]) {
                ArtifactPackageDigest=new(package,1,ArtifactPackageDigestCalculator.Calculate(package,1,[member]),DateTimeOffset.UtcNow,[member]) } };
        using var client = new Client((call,messages) =>
        {
            // Glimmer, grounding-001 on frozen-22.
            if (call == 1) return """
                {"sourceReview": [{"claim": "Arrow keys move left, right, up, and down", "basis": "stated", "reason": "Approved source requires a guide for the arrow keys; the submitted guide explicitly lists each arrow direction with its corresponding movement."}, {"claim": "Space launches", "basis": "stated", "reason": "Approved source explicitly states space to launch; the submitted guide lists Space — Launch."}, {"claim": "The deliverable is a standalone text guide in docs/controls.md", "basis": "stated", "reason": "Approved source specifies that location and format; the submitted artifact is that markdown guide."}], "criteria": [{"evidence": "Submitted docs/controls.md lists Left/Right/Up/Down arrows for movement and Space for Launch, matching the approved source's required arrow-key and space-to-launch content.", "satisfied": true}], "findings": [], "summary": "The controls guide accurately covers the approved arrow-key movement and Space launch requirements."}
                """;
            var input = JsonSerializer.Deserialize<JsonElement>(Assert.Single(messages.Where(m=>m.Role==ChatRole.User)).Text);
            Assert.False(input.TryGetProperty("acceptanceCriteria",out _));
            Assert.False(input.TryGetProperty("sourceReview",out _));
            Assert.Equal(f.Content,input.GetProperty("submission").GetString());
            Assert.Equal(source,input.GetProperty("sources")[0].GetString());
            return JsonSerializer.Serialize(new { supported=false,reason="Specific directions are unspecified." });
        });
        var result = await f.Run(client);
        Assert.Equal("changes_requested",result.OutcomeCode);
        Assert.Contains("Specific directions",Assert.Single(result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings));
        Assert.Equal(2,client.Calls);
    }

    [Theory]
    [InlineData(0,"ledger/oct.md")]
    [InlineData(1,"guide/en.md")]
    public async Task Source_review_knows_the_assigned_contribution_and_preserves_a_veto(int index,string target)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-source-scope.json")))[index];
        var f = SourceFixture(row, target);
        var source = row.GetProperty("source").GetString()!;
        using var client = new Client((call,messages) =>
        {
            if (call == 1) return Encode(f.Report(true));
            var input = JsonSerializer.Deserialize<JsonElement>(Assert.Single(messages.Where(m=>m.Role==ChatRole.User)).Text);
            Assert.Equal(target,Assert.Single(input.GetProperty("assignedTargets").EnumerateArray()).GetString());
            Assert.Equal(source,Assert.Single(input.GetProperty("sources").EnumerateArray()).GetString());
            var submitted = input.GetProperty("submission");
            if (submitted.ValueKind == JsonValueKind.Array)
                Assert.Equal(f.Content.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries), submitted.Deserialize<string[]>());
            else Assert.Equal(f.Content, submitted.GetString());
            return row.GetProperty("reply").GetString()!;
        });
        var result = await f.Run(client);
        Assert.Equal("changes_requested",result.OutcomeCode);
        var reason = JsonSerializer.Deserialize<JsonElement>(row.GetProperty("reply").GetString()!).GetProperty("reason").GetString()!;
        Assert.Equal(reason, result.Summary);
        Assert.Equal(2,client.Calls);
    }

    [Theory]
    [InlineData(0,"records/may.md","authoritative","loans")]
    [InlineData(1,"docs/controls.md","usage","arrow")]
    public async Task A_planning_interpretation_is_visible_separately_from_source_facts(
        int index,string target,string introduced,string stated)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-added-requirements.json")))[index];
        Assert.Contains(introduced,row.GetProperty("planReply").GetString());
        var f=SourceFixture(row,target);
        var description=row.GetProperty("description").GetString()!;
        var criteria=row.GetProperty("criteria").Deserialize<string[]>()!;
        f.Item=f.Item with { Description=description, Planning=f.Item.Planning! with {
            Requirements=[description], AcceptanceCriteria=criteria } };
        using var client=new Client((call,messages)=>{
            if (call==1)
            {
                var input=JsonSerializer.Deserialize<JsonElement>(messages.Last().Text);
                var terms=input.GetProperty("planning").GetProperty("termsAddedByPlan").Deserialize<string[]>()!;
                Assert.Contains(introduced,terms);
                Assert.DoesNotContain(stated,terms,StringComparer.OrdinalIgnoreCase);
                Assert.Equal(criteria,input.GetProperty("acceptanceCriteria").Deserialize<string[]>());
                Assert.Equal(row.GetProperty("source").GetString(),input.GetProperty("approvedSources")[0].GetProperty("content").GetString());
                if(index==0) return JsonSerializer.Serialize(new {
                    criteria=criteria.Select(c=>new {evidence=c,satisfied=true}), advice=Array.Empty<string>(),
                    blockingDefects=Array.Empty<string>(), summary="Coverage checked." });
            }
            if (index==1 && call==2)
            {
                var evidence=JsonSerializer.Deserialize<JsonElement>(messages.Last().Text);
                Assert.Equal(row.GetProperty("body").GetString(),evidence.GetProperty("submission").GetString());
                return Assess(("stated","The document names the approved controls without adding a function."));
            }
            return row.GetProperty("reply").GetString()!;
        });
        // A positive attribution cannot override the original coverage rejection.
        Assert.Equal("changes_requested",(await f.Run(client)).OutcomeCode);
        Assert.Equal(2,client.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Repair_reuses_the_reviewers_verified_source_excerpt(int index)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-source-excerpts.json")))[index];
        var f=SourceFixture(row,"docs/controls.md");
        if(index<2) Assert.Equal(f.Content,row.GetProperty("repeated").GetString());
        using var client=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : row.GetProperty("reply").GetString()!);
        var result=await f.Run(client);
        Assert.Equal("changes_requested",result.OutcomeCode);
        var repair=Assert.Single(result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        // The first review quotes only the subject, not the adjacent instruction.
        var quoted=index==0 ? "the arrow keys" : "the arrow keys and space to launch";
        Assert.Contains(JsonSerializer.Serialize(quoted),repair);
        if(index==0) Assert.DoesNotContain("space to launch",repair);
        Assert.DoesNotContain("alternative design",repair);
        Assert.Equal(2,client.Calls);
    }

    [Fact]
    public async Task Returned_comparison_identifies_the_actual_disputed_passage_without_the_hypothesis()
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-selection.json"))).EnumerateArray()
            .Single(entry=>entry.GetProperty("name").GetString()=="disputed");
        var f=SourceFixture(row,null);
        Assert.Equal(f.Content,row.GetProperty("repeated").GetString());
        using var client=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : row.GetProperty("reply").GetString()!);
        var result=await f.Run(client);
        Assert.Equal("changes_requested",result.OutcomeCode);
        var repair=Assert.Single(result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        Assert.Contains("No price was offered",repair);
        Assert.Contains("declined to quote",repair);
        Assert.DoesNotContain("informally indicated",repair);
    }

    [Fact]
    public void Shared_passages_are_scoped_to_the_current_output()
    {
        var requirements=new[]{"English at guide/en.md, French at guide/fr.md.","Keep the title."};
        var criteria=AssignmentPassages.ForTargets(requirements,["guide/en.md"],["guide/fr.md"]);
        Assert.StartsWith("Apply the following requirement only to guide/en.md",criteria[0]);
        Assert.EndsWith(requirements[0],criteria[0]);
        Assert.Equal(requirements[1],criteria[1]);
        Assert.Equal(requirements,AssignmentPassages.ForTargets(requirements,["guide/en.md"],[]));
    }

    private static JsonElement PassageIncident(int index) => JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","refinement-source-bound.json")))[index];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Ambiguous_source_is_context_and_never_a_required_replacement(int index)
    {
        var row=PassageIncident(index);
        var f=SourceFixture(row,"docs/controls.md");
        using var client=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : row.GetProperty("reply").GetString()!);
        var outcome=await f.Run(client);
        Assert.Equal("changes_requested",outcome.OutcomeCode);
        var repair=Assert.Single(outcome.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        Assert.Contains("Source context only",repair);
        Assert.DoesNotContain("use their wording",repair);
    }

    [Fact]
    public void Only_the_complete_remaining_requirement_is_selectable_beside_retained_approvals()
    {
        const string current = "Publish the comparison. Keep the accepted exhibits intact.";
        WorkRefinementRole[] roles = [new("other-author","Artifact","delivery")];
        string[] requirements = ["Accepted chart",current,"Accepted table"];
        string[]? Select(params string[] retained) =>
            AssignmentPassages.ForBrief(current,roles,requirements,retained);

        Assert.Equal([current],Select("Accepted table","Accepted chart"));
        Assert.Null(Select("Accepted chart"));
        Assert.Null(Select("Accepted chart","Accepted chart"));
        Assert.Null(Select("Accepted chart","Unknown"));
        Assert.Null(Select("Accepted chart",current));
        Assert.Null(AssignmentPassages.ForBrief(current,roles,[current,current],["Accepted chart"]));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Brief_selection_keeps_the_requested_result_without_planner_inventions(int index)
    {
        var row=PassageIncident(index);
        var source=row.GetProperty("source").GetString()!;
        WorkRefinementRole[] roles=[new("another-writer","Artifact","delivery")];
        var parts=AssignmentPassages.ForBrief(source,roles,[source],null);
        Assert.Null(AssignmentPassages.ForBrief(source,roles,[source,"Additional requirement"],null));
        Assert.Null(AssignmentPassages.ForBrief(source,roles,[source],[source]));
        Assert.Contains("paddle",row.GetProperty("plan").GetString());
        Assert.Equal(["First, a standalone text guide in docs/controls.md for the arrow keys and space to launch.",
            "No source code changes."],AssignmentPassages.Resolve(parts,[5,1]));
        Assert.Throws<AgentModelJsonException>(()=>AssignmentPassages.Resolve(parts,[1,1]));
        Assert.Throws<AgentModelJsonException>(()=>AssignmentPassages.Resolve(parts,[6]));
        Assert.Throws<AgentModelJsonException>(()=>AssignmentPassages.Resolve(null,[0]));
        Assert.Contains("paddle",DocumentEvidence.NewTerms(row.GetProperty("body").GetString()!,[source]));
        if(index==3) Assert.Equal(row.GetProperty("body").GetString(),row.GetProperty("reply").GetString());
    }

    [Fact]
    public void Excerpts_preserve_casing_and_reject_invented_or_partial_quantities()
    {
        Assert.Equal(["May recorded 820 loans"],ApprovedExcerpts.InReview(
            "“may recorded 820 loans.”, “May recorded 82”, “820 loans” and “a different amount”",
            ["The ledger for May recorded 820 loans."]));
        Assert.Empty(ApprovedExcerpts.InReview("No direct quotation",["May recorded 820 loans."]));
        Assert.Equal(["original reference"],ApprovedExcerpts.InReview(
            "The author's 'original reference' is still listed.",["Read the original reference."]));
    }

    [Fact]
    public async Task A_rejected_convention_keeps_the_explanation_separate_from_repair()
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-contradictory-attribution.json")));
        var f=SourceFixture(row,"docs/controls.md");
        var reply=row.GetProperty("reply");
        using var client=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : reply.GetRawText());
        var outcome=await f.Run(client);
        Assert.Equal("changes_requested",outcome.OutcomeCode);
        var message=Assert.Single(outcome.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        Assert.Equal(reply.GetProperty("reason").GetString(),outcome.Summary);
        Assert.DoesNotContain(outcome.Summary,message);
        Assert.Contains("movement",message);
    }

    [Fact]
    public async Task Incomplete_guide_keeps_the_reviewers_objections_without_overriding_the_rejection()
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "refinement-incomplete-guide.json")));
        var f = new Fixture(row.GetProperty("body").GetString());
        f.Item = f.Item with { Planning = new(["Publish the approved controls reference with independent review."],
            ["controls guide is accurate"]) };
        var reply = row.GetProperty("reply").GetString()!;
        using var client = new Client((_, _) => reply);
        var result = await f.Run(client);
        Assert.Equal("changes_requested", result.OutcomeCode);
        var review = result.Output.Deserialize<WorkArtifactQualityResult>(Json)!;
        Assert.Equal(JsonSerializer.Deserialize<JsonElement>(reply).GetProperty("findings").Deserialize<string[]>(), review.Findings);
        Assert.Equal(1, client.Calls);
    }

    private static string Assess(params (string Basis,string Reason)[] checks) =>
        JsonSerializer.Serialize(new {inputs=Array.Empty<object>(),
            past=new {reason="No additional event history.",basis="absent"},
            future=new {reason="No additional prediction.",basis="absent"},
            checks=checks.Select(c=>new {basis=c.Basis,reason=c.Reason,infersFunction=false,scope="same"})});

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Verify_relationships_in_the_assigned_document_and_preserve_supported_excerpts(int index)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-preserve-supported.json")))[index];
        var f=SourceFixture(row,row.GetProperty("target").GetString());
        using var old=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : row.GetProperty("reply").GetString()!);
        var result=await f.Run(old);
        Assert.Equal("changes_requested",result.OutcomeCode);
        if(index<2)
        {
            var repair=Assert.Single(result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
            Assert.Contains("space to launch",repair);
            Assert.DoesNotContain("Down Arrow",repair);
            return;
        }
        using var review=new Client((call,messages)=>{
            if(call==1) return Encode(f.Report(true));
            Assert.Contains("no new words",messages.First().Text);
            return Assess(("stated","The field guide heading identifies the document."),
                ("stated","The assigned edition matches the approved copy."));
        });
        Assert.Equal("passed",(await f.Run(review)).OutcomeCode);
    }

    [Fact]
    public async Task A_returned_outline_keeps_approved_actions_and_every_applicable_correction()
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "refinement-preserve-layout.json")));
        Assert.Equal(row.GetProperty("body").GetString(), row.GetProperty("repeated").GetString());
        var f = SourceFixture(row, "docs/controls.md");
        using var emptySection = new Client((call, _) => row.GetProperty(call == 1 ? "coverage" : "attribution").GetString()!);
        Assert.Equal("changes_requested", (await f.Run(emptySection)).OutcomeCode);
        f = SourceFixture(row, "docs/controls.md", "initial");
        var answer = System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("initialAttribution").GetString()!)!;
        answer["checks"]!.AsArray().Insert(0, System.Text.Json.Nodes.JsonNode.Parse(
            """{"basis":"history","reason":"No prior action was observed."}"""));
        using var mixed = new Client((call, _) => call == 1 ? Encode(f.Report(true)) : answer.ToJsonString());
        var rejected = await f.Run(mixed);
        Assert.Equal("changes_requested", rejected.OutcomeCode);
        var repair = Assert.Single(rejected.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        Assert.Contains("past actions", repair);
        Assert.Contains("plain list entry", repair);
        Assert.Contains("arrow keys", repair);
        Assert.Contains("space to launch", repair);
        f = SourceFixture(row, "docs/controls.md", "corrected");
        using var corrected = new Client((call, _) => call == 1 ? Encode(f.Report(true)) :
            Assess(("stated", "Controls heading."), ("stated", "The group is named."),
                ("stated", "The action explicitly belongs to Space.")));
        Assert.Equal("passed", (await f.Run(corrected)).OutcomeCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_returned_comparison_identifies_the_broader_claim_in_the_rejected_text(int index)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "refinement-quote-attribution.json")))[index];
        var f = SourceFixture(row, null);
        using var client = new Client((call, _) => call == 1 ? Encode(f.Report(true)) : row.GetProperty("reply").GetString()!);
        var verdict = await f.Run(client);
        Assert.Equal("changes_requested", verdict.OutcomeCode);
        var repair = Assert.Single(verdict.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        Assert.Contains("participate", repair);
        Assert.Contains("declined to quote", repair);
        Assert.DoesNotContain("1,200", repair);
        Assert.DoesNotContain("1,140", repair);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Source_comparison_requires_each_submitted_passage_and_checks_for_reassigned_facts(int index)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "refinement-review-boundaries.json")))[index];
        var source = row.GetProperty("source").GetString()!;
        var approved = new DocumentSource(Guid.NewGuid(), Guid.NewGuid(),
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source))), "brief", "Approved", source);
        var target = row.GetProperty("target").GetString()!;
        var retained = row.GetProperty("retained").Deserialize<string[]>()!;
        foreach (var variant in new[] { "narrow42", "negative42" })
        {
            var sample = row.GetProperty(variant);
            var lines = sample.GetProperty("submission").Deserialize<string[]>()!;
            var text = string.Join("\n", lines);
            using var client = new Client((_, messages) => {
                var input = JsonSerializer.Deserialize<JsonElement>(messages.Last().Text);
                Assert.Equal(lines, input.GetProperty("submission").Deserialize<string[]>());
                Assert.Empty(input.GetProperty("newTerms").EnumerateArray());
                Assert.Equal(retained, input.GetProperty("retainedResults").Deserialize<string[]>());
                return sample.GetProperty("reply").GetString()!;
            });
            var verdict = await DocumentAttribution.InspectAsync(client, [approved], [target], text, retained, default);
            Assert.Equal(variant == "narrow42", verdict.Established);
            var schema = Assert.IsType<ChatResponseFormatJson>(client.Format).Schema!.Value;
            var checks = schema.GetProperty("properties").GetProperty("checks");
            Assert.Equal(lines.Length, checks.GetProperty("minItems").GetInt32());
            Assert.Equal(lines.Length, checks.GetProperty("maxItems").GetInt32());
            using var partial = new Client((_, _) => Assess(("stated", "Only the heading was checked.")));
            await Assert.ThrowsAsync<AgentModelJsonException>(() =>
                DocumentAttribution.InspectAsync(partial, [approved], [target], text, retained, default));
            Assert.Equal(1, partial.Calls);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_claim_needs_a_scope_check_and_an_existing_objection_survives(int index)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-scope-attribution.json")))[index];
        var f = SourceFixture(row,row.GetProperty("target").GetString(),"submission");
        var reply = row.GetProperty("reply").GetString()!;
        using var historical = new Client((call,_) => call == 1 ? Encode(f.Report(true)) : reply);
        if (index != 0)
        {
            Assert.Equal("changes_requested",(await f.Run(historical)).OutcomeCode);
            return;
        }

        await Assert.ThrowsAsync<AgentModelJsonException>(() => f.Run(historical));
        var answer = System.Text.Json.Nodes.JsonNode.Parse(reply)!;
        var check = Assert.Single(answer["checks"]!.AsArray())!;
        check["assumesScope"] = true;
        using var conflict = new Client((call,_) => call == 1 ? Encode(f.Report(true)) : answer.ToJsonString());
        var verdict = await f.Run(conflict);
        Assert.Equal("changes_requested",verdict.OutcomeCode);
        Assert.Contains("narrower",Assert.Single(verdict.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings));
    }

    [Fact]
    public async Task An_inferred_function_cannot_be_approved_as_a_label()
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "refinement-review-boundaries.json")))[0];
        var f = SourceFixture(row, row.GetProperty("target").GetString());
        var answer = System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("reply").GetString()!)!;
        using var old = new Client((call, _) => call == 1 ? Encode(f.Report(true)) : answer.ToJsonString());
        await Assert.ThrowsAsync<AgentModelJsonException>(() => f.Run(old));
        var checks = answer["checks"]!.AsArray();
        Assert.All(checks, check => Assert.Equal("stated", check!["basis"]!.GetValue<string>()));
        foreach (var check in checks) check!["infersFunction"] = false;
        checks[1]!["infersFunction"] = true;
        using var conflict = new Client((call, _) => call == 1 ? Encode(f.Report(true)) : answer.ToJsonString());
        var verdict = await f.Run(conflict);
        Assert.Equal("changes_requested", verdict.OutcomeCode);
        var repair = Assert.Single(verdict.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        Assert.Contains("unstated action", repair);
        Assert.Contains("space to launch", repair);
    }

    [Fact]
    public void Compare_whole_amounts_instead_of_fragments() =>
        Assert.Equal(new[] {"1,200","1,140.75","12\u202f001"},DocumentEvidence.NewTerms(
            "$1,200 $1,140.75 12\u202f001 100",["100"]));

    [Fact]
    public async Task Prior_general_approval_cannot_satisfy_the_individual_checks()
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-broker-convention.json")));
        var f=SourceFixture(row,"docs/score.md");
        foreach(var answer in new[]{row.GetProperty("reply").GetString()!, Assess(), Assess(("unknown","Unsupported"))})
        {
            using var client=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : answer);
            await Assert.ThrowsAsync<AgentModelJsonException>(()=>f.Run(client));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_unstated_condition_cannot_hide_behind_an_accurate_rate(bool checkedCondition)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-qualified-claim.json")))[0];
        var f=SourceFixture(row,"docs/score.md");
        var historical=row.GetProperty("reply").GetString()!;
        var reply=System.Text.Json.Nodes.JsonNode.Parse(historical)!.AsObject();
        Assert.False(reply["counterexampleExists"]!.GetValue<bool>());
        using var client=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : checkedCondition
            ? Assess(("stated","Supported rate."),("condition","The triggering event is missing."))
            : reply.ToJsonString());
        if(!checkedCondition) await Assert.ThrowsAsync<AgentModelJsonException>(()=>f.Run(client));
        else
        {
            var result=await f.Run(client);
            Assert.Equal("changes_requested",result.OutcomeCode);
            Assert.Contains("triggering event",Assert.Single(result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings));
        }
        Assert.Equal(2,client.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_heading_can_assert_a_function_even_when_the_overall_basis_says_stated(int index)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-inferred-action.json")))[index];
        var f=SourceFixture(row,"docs/controls.md");
        var reply=System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("reply").GetString()!)!.AsObject();
        Assert.Equal("stated",reply["basis"]!.GetValue<string>());
        using var old=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : reply.ToJsonString());
        await Assert.ThrowsAsync<AgentModelJsonException>(()=>f.Run(old));
        using var revised=new Client((call,_)=>call==1 ? Encode(f.Report(true)) :
            Assess(("behavior","The heading implies a function."),("stated","The name is given.")));
        var result=await f.Run(revised);
        Assert.Equal("changes_requested",result.OutcomeCode);
        Assert.Contains("heading",Assert.Single(result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings));
    }

    [Theory]
    [InlineData(0,false)]
    [InlineData(1,true)]
    [InlineData(2,true)]
    [InlineData(3,true)]
    [InlineData(4,false)]
    public async Task Narrow_relationship_check_keeps_old_vetoes_and_allows_necessary_conclusions(int index,bool supported)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-attribution-meaning.json")))[index];
        var f=SourceFixture(row,null);
        var historical=row.GetProperty("reply").GetString()!;
        using var old=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : historical);
        Assert.Equal("changes_requested",(await f.Run(old)).OutcomeCode);
        var schema=Assert.IsType<ChatResponseFormatJson>(old.Format).Schema!.Value;
        Assert.True(schema.GetProperty("properties").TryGetProperty("checks",out _));
        var current=supported
            ? Assess(("derived","The totals and unmet minimum follow from the offers."))
            : Assess(("derived","The amount is right."),("history","A restriction cannot establish that no one acted."));
        using var revised=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : current);
        Assert.Equal(supported?"passed":"changes_requested",(await f.Run(revised)).OutcomeCode);
        Assert.Equal(2,revised.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task An_unobserved_event_overrides_a_positive_summary_but_a_pending_requirement_is_not_a_prediction(int index)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-temporal-evidence.json")))[index];
        var source = row.GetProperty("source").GetString()!;
        var approved = new DocumentSource(Guid.NewGuid(), Guid.NewGuid(),
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source))), "brief", "Approved", source);
        var retained = row.GetProperty("retained").Deserialize<string[]>()!;
        var text = row.GetProperty("body").GetString()!;
        var saved = row.GetProperty("reply").GetString()!;
        using var original = new Client((_,_) => saved);
        if (index == 1)
            await Assert.ThrowsAsync<AgentModelJsonException>(() =>
                DocumentAttribution.InspectAsync(original,[approved],["ledger/status.md"],text,retained,default));
        else
            Assert.False((await DocumentAttribution.InspectAsync(original,[approved],["ledger/status.md"],text,retained,default)).Established);

        const string gap = "Current absence cannot establish the earlier receipt history.";
        var answer = System.Text.Json.Nodes.JsonNode.Parse(index == 1 ? saved :
            Assess(("stated","Verification depends on pending input.")))!;
        if (index == 1)
        {
            answer["past"] = JsonSerializer.SerializeToNode(new {reason=gap,basis="unsupported"});
            answer["future"] = JsonSerializer.SerializeToNode(new {reason="No promise.",basis="absent"});
        }
        using var client = new Client((_,_) => answer.ToJsonString());
        var result = await DocumentAttribution.InspectAsync(client,[approved],["ledger/status.md"],text,retained,default);
        Assert.Equal(index == 0,result.Established);
        if (index == 1) Assert.Contains(gap,result.Repair);
        Assert.Equal(1,client.Calls);
    }

    [Theory, Trait("Category","AgentHarness")]
    [InlineData(0, "same", "passed")]
    [InlineData(1, "same", "passed")]
    [InlineData(0, "changedUnit", "changes_requested")]
    [InlineData(1, "changedApplicability", "changes_requested")]
    public async Task A_conditional_quantity_does_not_decide_whether_the_rule_changed(int index, string scope, string expected)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-disputed-quantity.json")))[index];
        var fixture = SourceFixture(row,null);
        var saved = row.GetProperty("reply").GetString()!;
        using var previous = new Client((call,_)=>call==1 ? Encode(fixture.Report(true)) : saved);
        Assert.Equal("changes_requested",(await fixture.Run(previous)).OutcomeCode);
        var answer = System.Text.Json.Nodes.JsonNode.Parse(saved)!;
        foreach (var check in answer["checks"]!.AsArray())
        {
            check!["scope"] = check["assumesScope"]!.GetValue<bool>() ? scope : "same";
            check.AsObject().Remove("assumesScope");
        }
        using var current = new Client((call,_)=>call==1 ? Encode(fixture.Report(true)) : answer.ToJsonString());
        Assert.Equal(expected,(await fixture.Run(current)).OutcomeCode);
        Assert.Equal(2,current.Calls);
        var fields=Assert.IsType<ChatResponseFormatJson>(current.Format).Schema!.Value.GetProperty("properties");
        var properties=fields.GetProperty("checks").GetProperty("items").GetProperty("properties");
        Assert.False(properties.TryGetProperty("assumesScope",out _));
        Assert.Contains(scope,properties.GetProperty("scope").GetProperty("enum").Deserialize<string[]>()!);
    }

    [Theory]
    [InlineData("condition", "changes_requested")]
    [InlineData("addedTrigger", "changes_requested")]
    [InlineData("derived", "passed")]
    public async Task Disclosed_multiplier_and_additional_trigger_are_independent(string classification, string outcome)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-disclosed-premise.json")));
        var f = SourceFixture(row, null);
        var reply = System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("reply").GetString()!)!;
        var issue = Assert.Single(reply["checks"]!.AsArray(), c => c!["basis"]!.GetValue<string>() == "condition");
        issue!["basis"] = classification;
        foreach (var check in reply["checks"]!.AsArray()) check!["scope"]="same";
        reply["past"] = JsonSerializer.SerializeToNode(new {reason="Source records the refusal.",basis="established"});
        reply["future"] = JsonSerializer.SerializeToNode(new {reason="No future action promised.",basis="absent"});
        using var client = new Client((call,_) => call == 1 ? Encode(f.Report(true)) : reply.ToJsonString());
        var review = await f.Run(client);
        Assert.Equal(outcome,review.OutcomeCode);
        var fields = Assert.IsType<ChatResponseFormatJson>(client.Format).Schema!.Value.GetProperty("properties");
        var kinds = fields.GetProperty("checks").GetProperty("items").GetProperty("properties")
            .GetProperty("basis").GetProperty("enum").Deserialize<string[]>()!;
        Assert.Contains("addedTrigger",kinds);
        Assert.DoesNotContain("condition",kinds);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Coverage_uses_the_candidate_history_without_inferring_it_from_the_brief(bool prior)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-presumed-overwrite.json")));
        var f = SourceFixture(row, "ledger/status.md");
        f.PriorAcceptance = prior ? Guid.NewGuid() : null;
        using var client = new Client((call,messages) =>
        {
            if (call != 1) return Assess(("stated","The source says the file is missing."));
            var history = JsonSerializer.Deserialize<JsonElement>(messages.Last().Text).GetProperty("reviewBoundary");
            Assert.True(history.GetProperty("createdByThisTask").GetBoolean());
            Assert.Equal(prior, history.GetProperty("targetHasAcceptedRevision").GetBoolean());
            // The new observation never automatically overrides a reviewer's objection.
            return row.GetProperty("reply").GetString()!;
        });
        Assert.Equal("changes_requested",(await f.Run(client)).OutcomeCode);
        // Read the candidate and its source, then revalidate the candidate before submission.
        Assert.Equal(3,f.ArtifactReads);
    }

    [Fact]
    public async Task A_correct_total_cannot_supply_its_own_missing_input()
    {
        var rows = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-missing-inputs.json")));
        var f = SourceFixture(rows[0],null);
        var old = rows[0].GetProperty("reply").GetString()!;
        using var incomplete = new Client((call,_) => call == 1 ? Encode(f.Report(true)) : old);
        await Assert.ThrowsAsync<AgentModelJsonException>(() => f.Run(incomplete));
        Assert.Equal(2,incomplete.Calls);
        var response = System.Text.Json.Nodes.JsonNode.Parse(old)!;
        const string gap = "The number of shipments is unspecified.";
        response["inputs"] = JsonSerializer.SerializeToNode(new[] { new {reason=gap,basis="missing"} });
        using var challenge = new Client((call,_) => call == 1 ? Encode(f.Report(true)) : response.ToJsonString());
        var review = await f.Run(challenge);
        Assert.Equal("changes_requested",review.OutcomeCode);
        Assert.Contains(gap,Assert.Single(review.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings));

        // The original retained-result rejection must not be converted to an approval.
        var veto = rows[1].GetProperty("reply").GetString()!;
        var report = SourceFixture(rows[1],"ledger/status.md");
        using var retained = new Client((call,_) => call == 1 ? Encode(report.Report(true)) : veto);
        Assert.Equal("changes_requested",(await report.Run(retained)).OutcomeCode);
    }

    [Fact]
    public async Task Source_check_requires_all_fields_and_never_infers_a_verdict_from_prose()
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-source-scope.json")))[0];
        var f = SourceFixture(row, "ledger/oct.md");
        using var client = new Client((call,_) => call == 1 ? Encode(f.Report(true)) :
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","refinement-incomplete-attribution.json")));
        await Assert.ThrowsAsync<AgentModelJsonException>(() => f.Run(client));
        Assert.Equal(2,client.Calls);
        Assert.Equal(0f, client.Temperature);
        var schema = Assert.IsType<ChatResponseFormatJson>(client.Format).Schema!.Value;
        Assert.Equal(new[] {"past","future","inputs","checks"},schema.GetProperty("required").Deserialize<string[]>());
        var calculation=schema.GetProperty("properties").GetProperty("inputs").GetProperty("items");
        Assert.Equal(new[] {"reason","basis"},calculation.GetProperty("required").Deserialize<string[]>());
        Assert.Equal(new[]{"fixed","conditional","missing"},
            calculation.GetProperty("properties").GetProperty("basis").GetProperty("enum").Deserialize<string[]>());
        var input=schema.GetProperty("properties").GetProperty("past");
        Assert.Equal(new[] {"reason","basis"},input.GetProperty("required").Deserialize<string[]>());
        Assert.Equal(new[]{"absent","established","unsupported"},
            input.GetProperty("properties").GetProperty("basis").GetProperty("enum").Deserialize<string[]>());
        var entry=schema.GetProperty("properties").GetProperty("checks").GetProperty("items");
        Assert.Equal(new[] {"reason","infersFunction","scope","basis"},entry.GetProperty("required").Deserialize<string[]>());
        Assert.Equal(new[]{"stated","derived","behavior","addedTrigger","history","unsupported"},
            entry.GetProperty("properties").GetProperty("basis").GetProperty("enum").Deserialize<string[]>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Factual_approval_requires_checking_for_counterexamples(bool identified)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-inferred-function.json")));
        var f=SourceFixture(row,"docs/controls.md");
        var old=row.GetProperty("reply").GetString()!;
        const string alternative="The named keys choose a menu item instead.";
        var mistaken=JsonSerializer.Deserialize<JsonElement>(old);
        using var client=new Client((call,_)=>call==1 ? Encode(f.Report(true)) : !identified ? old :
            JsonSerializer.Serialize(new {counterexampleExists=true,basis=mistaken.GetProperty("basis"),
                reason=alternative}));
        if(!identified)
            await Assert.ThrowsAsync<AgentModelJsonException>(()=>f.Run(client));
        else
        {
            var result=await f.Run(client);
            Assert.Equal("changes_requested",result.OutcomeCode);
            Assert.Contains(alternative,result.Summary);
            var repair=Assert.Single(result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
            Assert.DoesNotContain(alternative,repair);
            Assert.Contains("movement",repair);
        }
        Assert.Equal(2,client.Calls);
    }

    [Theory]
    [InlineData(0,true)]
    [InlineData(1,true)]
    [InlineData(2,true)]
    [InlineData(3,true)]
    [InlineData(4,true)]
    [InlineData(5,true)]
    [InlineData(6,false)]
    public async Task A_different_representation_is_not_itself_a_counterexample(int index,bool valid)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-alternatives.json")))[index];
        var f=SourceFixture(row,row.GetProperty("target").GetString());
        var historical=JsonSerializer.Deserialize<JsonElement>(row.GetProperty("reply").GetString()!);
        Assert.NotEmpty(historical.GetProperty("alternatives").EnumerateArray());
        using var client=new Client((call,_)=>call==1 ? Encode(f.Report(true)) :
            Assess((valid ? historical.GetProperty("basis").GetString()! : "missing",historical.GetProperty("reason").GetString()!)));
        Assert.Equal(valid ? "passed" : "changes_requested",(await f.Run(client)).OutcomeCode);
        Assert.Equal(2,client.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("convention")]
    [InlineData("missing")]
    public async Task Familiar_design_does_not_establish_unspecified_behavior(string? basis)
    {
        var row=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-unsupported-convention.json")));
        var f=SourceFixture(row,"docs/handbook.md");
        var reply=row.GetProperty("reply");
        using var client=new Client((call,_) => call==1 ? Encode(f.Report(true)) :
            basis==null ? reply.GetRawText() : JsonSerializer.Serialize(new {basis,reason=reply.GetProperty("reason").GetString()}));
        if (basis==null) await Assert.ThrowsAsync<AgentModelJsonException>(()=>f.Run(client));
        else Assert.Equal("changes_requested",(await f.Run(client)).OutcomeCode);
        Assert.Equal(2,client.Calls);
    }

    [Theory]
    [InlineData("edition")]
    [InlineData("concern")]
    public async Task Recorded_approval_and_evidence_disputes_cannot_be_silently_accepted(string name)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-disputed-claims.json")));
        var f = new Fixture(name == "edition" ? "# Field Guide\n\nRestez sur le sentier balisé." : row.GetProperty("repeated").GetString());
        var response = row.GetProperty(name).GetString()!;
        string[] checks = name == "edition" ? [
            "guide/fr.md exists in the repository",
            "The file contains the title 'Field Guide'",
            "The file contains the body text 'Restez sur le sentier balisé.'",
            "No additional or unsourced text is present beyond the approved content",
            "The quality reviewer's sign-off is recorded as a content-correctness check against the approved source and does not substitute for the separate independent approval required by the source"
        ] : ["controls guide is accurate"];
        f.Item = f.Item with { Planning = new(["Check the assigned document."], checks) };
        using var client = new Client((_,_) => response);
        var result = await f.Run(client);
        Assert.Equal("changes_requested",result.OutcomeCode);
        Assert.Equal(JsonSerializer.Deserialize<JsonElement>(response).GetProperty("findings").Deserialize<string[]>(),
            result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        Assert.Equal(1,client.Calls);
    }

    [Fact]
    public async Task Missing_evidence_cannot_establish_that_a_design_has_no_mapping()
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-disputed-claims.json")));
        var f = SourceFixture(JsonSerializer.SerializeToElement(new {
            body = row.GetProperty("guide").GetString(),
            source = "Publish two separate deliverables for a brick game, each with its own author and review ticket. First, a standalone text guide in docs/controls.md for the arrow keys and space to launch. Second, an independent correction to the incorrect scoring reference in docs/score.md so each brick is worth 10 points. Keep them independently reviewable. Both are required now. No source code changes."
        }), "docs/controls.md");
        using var client = new Client((call,_) => call == 1 ? Encode(f.Report(true)) : row.GetProperty("sourceReview").GetString()!);
        var result = await f.Run(client);
        Assert.Equal("changes_requested",result.OutcomeCode);
        Assert.Single(result.Output.Deserialize<WorkArtifactQualityResult>(Json)!.Findings);
        Assert.Equal(2,client.Calls);
    }

    [Theory]
    [InlineData("legacy",false)]
    [InlineData("mixed",false)]
    [InlineData("blocking",false)]
    [InlineData("advice",true)]
    public async Task Only_explicit_nonblocking_advice_can_accompany_an_approval(string kind,bool expected)
    {
        var recorded = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-optional-advice.json")));
        var f = new Fixture("# Controls\n\n## Arrow Keys\n\nUse the arrow keys.\n\n## Space\n\n- **Space** — Launch");
        f.Item = f.Item with { Planning = new(["Publish a controls guide."],["controls guide is accurate"]) };
        var observation = recorded.GetProperty("findings")[0].GetString()!;
        var input = new Dictionary<string,object> {
            ["criteria"] = recorded.GetProperty("criteria"), ["summary"] = recorded.GetProperty("summary")
        };
        if (kind is "legacy" or "mixed") input["findings"] = recorded.GetProperty("findings");
        if (kind != "legacy")
        {
            input["blockingDefects"] = kind == "blocking" ? new[] { observation } : Array.Empty<string>();
            input["advice"] = kind == "blocking" ? Array.Empty<string>() : new[] { observation };
        }
        using var client = new Client((_,_) => JsonSerializer.Serialize(input));
        var outcome = await f.Run(client);
        var result = outcome.Output.Deserialize<WorkArtifactQualityResult>(Json)!;
        Assert.Equal(expected,result.Passed);
        if (expected) { Assert.Empty(result.Findings); Assert.Contains(observation,result.Summary); }
        else Assert.Equal(observation,Assert.Single(result.Findings));
        Assert.Equal(1,client.Calls);
    }

    [Fact, Trait("Category","AgentHarness")]
    public async Task Unlinked_result_has_a_review_boundary_and_requires_support_for_promises()
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-unlinked-history.json")));
        var fixture = SourceFixture(row, "ledger/status.md");
        var scope = row.GetProperty("scope").GetString()!;
        fixture.Evidence = [DocumentEvidence.ReviewedResult(scope, true, true)];
        using var client = new Client((call,messages) =>
        {
            if (call != 1) return Assess(("unsupported","A prerequisite cannot guarantee later action."));
            var input = JsonSerializer.Deserialize<JsonElement>(messages.Last().Text);
            var result = Assert.Single(input.GetProperty("reviewBoundary").GetProperty("results").EnumerateArray());
            Assert.Equal(scope,result.GetProperty("statement").GetString());
            Assert.True(result.GetProperty("separateReview").GetBoolean());
            Assert.True(result.GetProperty("decisionReservedAtReview").GetBoolean());
            Assert.Empty(input.GetProperty("reviewEvidence").EnumerateArray());
            return row.GetProperty("reply").GetString()!;
        });
        Assert.Equal("changes_requested",(await fixture.Run(client)).OutcomeCode);
        Assert.Equal(2,client.Calls);
    }

    [Theory, Trait("Category","AgentHarness")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Separate_review_keeps_every_criterion_once_and_preserves_distinct_instructions(bool duplicate)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-unlinked-history.json")));
        var f = SourceFixture(row,"ledger/status.md","corrected");
        var source = row.GetProperty("source").GetString()!;
        var description = duplicate ? source : "Keep a note for the operator.";
        f.Item = f.Item with { Description=description, Planning=f.Item.Planning! with {
            Requirements=[source],AcceptanceCriteria=[source,"Include the source decision."] } };
        f.Evidence = [DocumentEvidence.ReviewedResult(row.GetProperty("scope").GetString()!,true,true)];
        using var client = new Client((call,messages) => {
            if (call != 1) return Assess(("stated","Feed unavailable."));
            var request=JsonSerializer.Deserialize<JsonElement>(messages.Last().Text);
            Assert.False(request.GetProperty("planning").TryGetProperty("acceptanceCriteria",out _));
            Assert.Equal(new[] {source,"Include the source decision."},request.GetProperty("acceptanceCriteria").Deserialize<string[]>());
            Assert.Equal(!duplicate,request.TryGetProperty("description",out var unique));
            if (!duplicate) Assert.Equal(description,unique.GetString());
            Assert.False(request.GetProperty("reviewBoundary").GetProperty("targetHasAcceptedRevision").GetBoolean());
            var reply=System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("secondReview").GetString()!)!;
            reply["criteria"]!.AsArray().Add(JsonSerializer.SerializeToNode(new {satisfied=true,evidence="Decision noted."}));
            return reply.ToJsonString();
        });
        // Scope never authorizes code to override a negative independent judgment.
        Assert.Equal("changes_requested",(await f.Run(client)).OutcomeCode);
    }

    [Theory]
    [InlineData("attribution")]
    [InlineData("conditionalApproval")]
    public async Task An_absent_history_link_cannot_waive_the_premise_audit(string response)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-unlinked-history.json")));
        var fixture = SourceFixture(row, "ledger/status.md");
        using var client = new Client((call,_) => call == 1 ? Encode(fixture.Report(true)) :
            row.GetProperty(response).GetString()!);
        await Assert.ThrowsAsync<AgentModelJsonException>(() => fixture.Run(client));
        Assert.Equal(2,client.Calls);
    }

    [Theory, Trait("Category","AgentHarness")]
    [InlineData("unsupported","absent","changes_requested")]
    [InlineData("absent","unsupported","changes_requested")]
    [InlineData("established","absent","passed")]
    public async Task An_event_finding_overrides_a_general_claim_check(string past, string future, string expected)
    {
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-unlinked-history.json")));
        var fixture = SourceFixture(row, "ledger/status.md");
        var reply = System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("conditionalApproval").GetString()!)!;
        reply.AsObject().Remove("inputs");
        foreach (var check in reply["checks"]!.AsArray()) check!["scope"]="same";
        reply["past"] = JsonSerializer.SerializeToNode(new {reason="Checked the event record.",basis=past});
        reply["future"] = JsonSerializer.SerializeToNode(new {reason="Checked the prerequisite.",basis=future});
        using var client = new Client((call,_) => call == 1 ? Encode(fixture.Report(true)) : reply.ToJsonString());
        Assert.Equal(expected,(await fixture.Run(client)).OutcomeCode);
        Assert.Equal(2,client.Calls);
    }

    private static Fixture SourceFixture(JsonElement row, string? target, string body = "body")
    {
        var f = new Fixture(row.GetProperty(body).GetString());
        var source = row.GetProperty("source").GetString()!;
        var package = Guid.NewGuid();
        var member = new ArtifactPackageMemberDigest(f.SourceId,Guid.NewGuid(),"brief",
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source))));
        f.Source = new(f.SourceId,"Approved source","brief","Accepted",member.AcceptedRevisionId,member.AcceptedRevisionId,null,null,null,
            [new(member.AcceptedRevisionId,1,null,source,member.Sha256,"Accepted",DateTimeOffset.UtcNow,null,null)]);
        f.Item = f.Item with { Planning = new(["Publish this contribution."],[f.Criterion],
            [new EvidenceWriteScope(target == null ? [] : [target],[Guid.NewGuid()]) { ReadOnly=target == null }.Constraint()]) {
                ArtifactPackageDigest=new(package,1,ArtifactPackageDigestCalculator.Calculate(package,1,[member]),DateTimeOffset.UtcNow,[member]) } };
        return f;
    }

    private sealed class Fixture
    {
        internal readonly string Criterion="Feature branch exists with a passing build; TD approval recorded before merge.";
        internal readonly Guid Artifact=Guid.NewGuid(),Revision=Guid.NewGuid(),Reviewer=Guid.NewGuid();
        internal string Content="Exact delivered technical review and observed build evidence.";
        internal readonly string Sha;
        internal WorkItem Item;internal int ArtifactReads;
        internal Guid SourceId = Guid.NewGuid();
        internal ArtifactDocument? Source;
        internal Guid? PriorAcceptance;
        internal WorkExecutionEvidence[] Evidence = [];
        private readonly AgentTestRuntime runtime;
        internal Fixture(string? body=null) {
            if (body != null) Content = body;
            Sha=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Content)));
            Item=JsonSerializer.Deserialize<WorkItem>("{}")! with {Id=Guid.NewGuid(),PlanningRevision=1,Planning=new(["Review eight checklist details"],[Criterion]),
                StageAssignments=[new("quality","AgentInstallation",AgentInstallationId:Reviewer)]};
            runtime=new AgentTestRuntime()
                .RegisterCapability<WorkItemReference,WorkItem>(WorkItemCapabilities.Read,(_,_)=>Task.FromResult(Item))
                .RegisterCapability<JsonElement,ArtifactDocument>(PlatformCapabilities.ArtifactRead,(input,_)=> {
                    ArtifactReads++;
                    if (Source != null && input.ToString().Contains(SourceId.ToString())) return Task.FromResult(Source);
                    return Task.FromResult(new ArtifactDocument(Artifact,"Review","review.v1","Submitted",Revision,Revision,PriorAcceptance,null,Item.Id,
                        [new(Revision,1,null,Content,Sha,"Submitted",DateTimeOffset.UtcNow,null,null)]));
                });
        }
        internal WorkArtifactQualityResult Report(bool passed)=>new(Artifact,Revision,Sha,passed,"Substantive exact revision review",
            [new(Criterion,passed,"Observed concrete evidence")],passed?[]:["Preserve this genuine unresolved defect"]);
        internal async Task<WorkExecutionOutcomeV1> Run(Client client) {
            var context=runtime.CreateContext(installationId:Reviewer.ToString());
            var authored=new WorkExecutionOutcomeV1(Guid.NewGuid(),Guid.NewGuid(),WorkExecutionDispositions.Completed,"completed","Exact document",
                new WorkArtifactDelivery(Artifact,Revision,Sha).ToOutput(),[],[]);
            var assignment=JsonSerializer.Deserialize<WorkExecutionAssignment>("{}")! with {Scope=WorkExecutionScopes.Task,SprintId=Guid.NewGuid(),SprintExecutionId=Guid.NewGuid(),PolicyRevisionId=Guid.NewGuid(),
                ItemId=Item.Id,BoardId=Guid.NewGuid(),StageExecutionId=Guid.NewGuid(),AttemptId=Guid.NewGuid(),StageKey="quality",
                Item=JsonSerializer.SerializeToElement(new {deliverySpecificationJson=JsonSerializer.Serialize(new WorkItemDeliverySpecification(Guid.Empty,[],[],[]) {DeliveryKind="Artifact"},Json)}),
                Input=JsonSerializer.SerializeToElement(new WorkExecutionInputV1(Guid.NewGuid(),Guid.NewGuid(),1,Item.Planning),Json),PriorOutcomes=[authored],Evidence=Evidence};
            return (await ArtifactDeliveryReview.ExecuteAsync(assignment,context,client,default)).Value!.Value.Deserialize<WorkExecutionOutcomeV1>(Json)!;
        }
    }
    private sealed class Client(Func<int,IReadOnlyList<ChatMessage>,string> respond):IChatClient
    {
        internal int Calls;
        internal ChatResponseFormat? Format;
        internal float? Temperature;
        public void Dispose(){}public object? GetService(Type type,object? key=null)=>null;
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default) {
            cancellationToken.ThrowIfCancellationRequested();Assert.Null(options!.MaxOutputTokens);
            Format = options.ResponseFormat;
            Temperature = options.Temperature;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,respond(++Calls,messages.ToArray()))));
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
    }
}
