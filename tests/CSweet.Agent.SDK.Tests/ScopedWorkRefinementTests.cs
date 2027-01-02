using System.Text.Json;
using CSweet.WorkManagement.Contracts;
namespace CSweet.Agent.SDK.Tests;

public sealed class ScopedWorkRefinementTests
{
    [Theory]
    [InlineData("roleKey","Unavailable role")]
    [InlineData("title","Empty title")]
    [InlineData("prerequisiteIndexes","Self-dependency")]
    [InlineData("prerequisiteIndexes","Container")]
    [InlineData("prerequisiteIndexes","Dependency cycle")]
    public void Invalid_field_names_the_offending_reference_before_publication(string field, string reason)
    {
        var draft = Draft();
        var items = draft.Items.ToArray();
        if (field == "roleKey") items[2] = items[2] with { RoleKey = "unavailable" };
        else if (field == "title") items[2] = items[2] with { Title = " " };
        else if (reason == "Self-dependency") items[2] = items[2] with { PrerequisiteIndexes = [2] };
        else if (reason == "Container") items[2] = items[2] with { PrerequisiteIndexes = [1] };
        else items = [items[0], items[1],items[2] with { PrerequisiteIndexes = [3] },items[2] with { PrerequisiteIndexes = [2] }];
        var error = Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(draft with { Items = items }, Request()));
        Assert.Contains($"items[2].{field}",error.Message);
        Assert.Contains(reason,error.Message);
    }

    [Theory]
    [InlineData("foreign-role")]
    [InlineData("parent")]
    [InlineData("lost-criterion")]
    public void InvalidRefinementCannotRewriteResponsibilitiesOrChooseAnUnavailableRole(string condition)
    {
        var input = Request(); var draft = Draft();
        var items = draft.Items.ToArray();
        if (condition == "foreign-role") items[2] = items[2] with { RoleKey = "invented-specialist" };
        if (condition == "parent") items[2] = items[2] with { ParentIndex = 0 };
        if (condition == "lost-criterion") items[2] = items[2] with { AcceptanceCriteria = ["Weakened check"] };
        Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(draft with { Items = items }, input));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InterruptedPublicationReplaysTheSameAdditiveWorkAndSourceChangesStopTheNextEffect(bool upgrade)
    {
        var input = Request(); var draft = Draft(); var manager = Guid.NewGuid(); var source = input.Source.RevisionId;
        var created = new Dictionary<string,WorkItem>(); var lost = true;
        var states = new Dictionary<string,AgentOperatingStateResponse>();
        var commands = new List<string>();
        var pin = new WorkItemProposalProvenance(Guid.NewGuid(), "reviewed", "intent");
        var runtime = new AgentTestRuntime()
            .RegisterCapability<AgentOperatingStateReadRequest, AgentOperatingStateReadResponse>(PlatformCapabilities.AgentOperatingStateRead,
                (r, _) => Task.FromResult(new AgentOperatingStateReadResponse(states.GetValueOrDefault(r.StateKey))))
            .RegisterCapability<AgentOperatingStateWriteRequest, AgentOperatingStateResponse>(PlatformCapabilities.AgentOperatingStateWrite,
                (r, _) => Task.FromResult(states[r.StateKey] = new(Guid.NewGuid(),r.StateKey,"test",1,"Active",new Dictionary<string,string>(),[],
                    "test",[],Guid.NewGuid(),r.Payload,1,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow)))
            .RegisterCapability<WorkBoardReference,WorkBoardDetail>(WorkItemCapabilities.Read, (_,_) => Task.FromResult(
                JsonSerializer.Deserialize<WorkBoardDetail>("{}")! with { Board = JsonSerializer.Deserialize<WorkBoardSummary>("{}")! with {
                    Id = input.BoardId, WorkstreamId = input.WorkstreamId, ManagerOrganizationUserId = manager }, Items = created.Values.ToArray() }))
            .RegisterCapability<object,ArtifactDocument>(PlatformCapabilities.ArtifactRead, (_,_) => Task.FromResult(
                new ArtifactDocument(input.Source.DocumentId,"Approved game","scope","Accepted",source,null,source,null,null,
                    [new(input.Source.RevisionId,1,null,"Approved player outcome and accessibility constraint",input.Source.Digest,"Accepted",DateTimeOffset.UtcNow,null,null)]) { WorkstreamId = input.WorkstreamId }))
            .RegisterCapability<CreateWorkItemRequest,WorkItem>(WorkItemCapabilities.Create, (r,_) => {
                Assert.True(states.ContainsKey(RefinementPublication.Key("approved-proposal")));
                commands.Add(r.IdempotencyKey);
                if (!created.TryGetValue(r.IdempotencyKey, out var item)) created[r.IdempotencyKey] = item = JsonSerializer.Deserialize<WorkItem>("{}")! with {
                    Id = Guid.NewGuid(), Kind = r.Kind, Title = r.Title, Description = r.Description, TypeKey = r.TypeKey,
                    ProposalProvenance = r.ProposalProvenance, ParentItemId = r.ParentItemId, Planning = r.Planning, Status = "Backlog" };
                if (lost) { lost = false; throw new IOException("Lost response after the first platform acceptance"); }
                return Task.FromResult(item);
            });
        var context = runtime.CreateContext(identity: new(manager.ToString(),"Owner",null,null,null,[],null,null,null));
        await Assert.ThrowsAsync<IOException>(() => ScopedWorkRefinement.PublishAsync(input,draft,"approved-proposal",context,default,pin));
        Assert.False(RefinementPublication.Complete(created.Values.Single(), created.Values.ToArray()));
        var restarted = runtime.CreateContext(identity: new(manager.ToString(),"Owner",null,null,null,[],null,null,null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ScopedWorkRefinement.PublishReviewedAsync(input,draft,
            "approved-proposal",restarted,default,pin,() => Task.FromResult(false)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ScopedWorkRefinement.PublishAsync(input,draft with { Rationale = "changed" },
            "approved-proposal",restarted,default,pin));
        Assert.Single(commands);
        var original = Assert.Single(created.Values);
        var manifest = states[RefinementPublication.Key("approved-proposal")];
        var inventory = new WorkOutcomePage(input.WorkstreamId,new(1,0,"approved-source"),null,
            [new("approved","Approved behavior works","outcome",manager,1,null,[],null,0,"Unverified",[],[])],null,[],false,1);
        var admissions = new HashSet<string>();
        runtime.RegisterCapability<ReadWorkOutcomesRequest,WorkOutcomePage>(PlatformCapabilities.WorkstreamOutcomesRead,
            (_,_)=>Task.FromResult(inventory))
            .RegisterCapability<ReconcileWorkOutcomesRequest,WorkOutcomeReceipt>(PlatformCapabilities.WorkstreamOutcomesReconcile,
                (r,_)=>{
                    Assert.True(upgrade);
                    var proposal = Assert.IsType<WorkProposalReview>(r.Proposal);
                    Assert.Contains(proposal.Items,i=>i.Key==original.ProposalProvenance!.ProposalItemKey);
                    WorkProposalAdmission.Validate(proposal,inventory,r.Expected);
                    admissions.Add(r.IdempotencyKey);
                    return Task.FromResult(new WorkOutcomeReceipt(input.WorkstreamId,r.Expected,true,[])
                        { ReviewedProposalDigest=WorkProposalAdmission.Digest(proposal) });
                });
        Task<IReadOnlyList<Guid>> Resume(AgentRuntimeContext owner) => upgrade
            ? ScopedWorkRefinement.PublishMappedAsync(input,draft,"approved-proposal",owner,default,pin,
                () => Task.FromResult(true),inventory.Basis,
                [new(AgentOperatingStateKey.Create("result",source),"Approved behavior works",["approved"],
                    [RefinementPublication.ItemKey("approved-proposal",2)],true)])
            : ScopedWorkRefinement.PublishAsync(input,draft,"approved-proposal",owner,default,pin);
        var ids = await Resume(restarted);
        Assert.Equal(3, created.Count); Assert.Equal(3, ids.Distinct().Count());
        Assert.Equal(original.Id,ids[0]);
        Assert.Equal(ids, await Resume(context));
        Assert.Same(manifest,states[RefinementPublication.Key("approved-proposal")]);
        Assert.Equal(upgrade ? 1 : 0,admissions.Count);
        Assert.Equal(3, commands.Count);
        Assert.All(created.Values, item => Assert.True(RefinementPublication.Complete(item, created.Values.ToArray())));
        Assert.Equal(ids[0], created.Values.Single(i => i.Kind == "Story").ParentItemId);
        source = Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidOperationException>(() => ScopedWorkRefinement.PublishAsync(input,draft,"next-proposal",context,default));
        Assert.Equal(3, created.Count);
    }
    [Fact]
    public void Every_finding_has_one_authorized_destination_including_for_an_alternate_contributor()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var request = Request() with { FindingIds = [a,b], ReviewOwnerId = Guid.NewGuid() };
        var next = new FindingDisposition(a,"next","Approved change",2);
        var register = new RefinementRegister([next,new(b,"duplicate","Same observation",DuplicateOf:a)],[],["docs/check.md"],[]);
        var draft = Draft() with { Register = register };
        ScopedWorkRefinement.Validate(draft, request);
        foreach (var broken in new FindingDisposition[][] {
            [next], [next,next], [next,new(b,"existing","Foreign",ExistingId:Guid.NewGuid())],
            [next,new(b,"retained","Invalid index",99)], [next,new(b,"duplicate","Loop",DuplicateOf:b)],
            [next,new(b,"excluded","No approval",DecisionId:Guid.NewGuid())],
            [next,new(b,"clarify","Wrong owner",OwnerId:Guid.NewGuid())] })
            Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(
                draft with { Register = register with { Findings = broken } },request));
        Assert.Throws<AgentModelJsonException>(()=>ScopedWorkRefinement.Validate(Draft(), request));
    }

    [Fact]
    public void Approved_edit_boundaries_are_explicit_and_read_only_for_other_evidence()
    {
        var constraint = new EvidenceWriteScope(["docs/report.md"],[Guid.NewGuid()]).Constraint();
        var scope = Assert.IsType<EvidenceWriteScope>(EvidenceWriteScope.Read([constraint]));
        scope.VerifyChanges(["docs/report.md"]);
        Assert.False(scope.ConflictsWith("Inspect DOCS/report.md"));
        Assert.Throws<InvalidOperationException>(()=>scope.VerifyChanges(["docs/report.md","docs/baseline.md"]));
        Assert.Throws<InvalidOperationException>(()=>scope.VerifyChanges(["../docs/report.md"]));
        Assert.Null(EvidenceWriteScope.Read(["Planned edits: docs/report.md"]));
    }

    [Fact]
    public void Zero_requires_complete_current_links_and_never_authorizes_an_empty_plan()
    {
        var id = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var finding = Guid.NewGuid();
        var request = Request() with { FindingIds = [finding], ReviewOwnerId = owner };
        var existing = JsonSerializer.Deserialize<WorkItem>("{}")! with { Id=id, PlanningRevision=2, Status="Ready", Kind="Task" };
        var draft = new WorkRefinementDraft("The existing investigation owns this", []) {
            Register = new([new(finding,"existing","Follow investigation",ExistingId:id)],[],[],[id]) {
                LinkedRevisions = new Dictionary<Guid,long> { [id] = 2 } } };
        ScopedWorkRefinement.Validate(draft, request);
        RefinementRecovery.Validate(request,draft,[existing]);
        Assert.Throws<AgentModelJsonException>(()=>RefinementRecovery.Validate(request,draft,[existing with { PlanningRevision=3 }]));
        Assert.Throws<AgentModelJsonException>(()=>RefinementRecovery.Validate(request,draft,[existing with { Status="Completed" }]));
        Assert.Throws<AgentModelJsonException>(()=>ScopedWorkRefinement.Validate(draft with { Register=null },request));
        Assert.Throws<AgentModelJsonException>(()=>ScopedWorkRefinement.Validate(draft with { Register=null },Request()));
    }

    [Fact]
    public void Independent_increments_use_distinct_types_dependencies_findings_and_resources()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var request = Request() with { FindingIds = [a,b], ReviewOwnerId = Guid.NewGuid(),
            Kinds=[.. Request().Kinds,new("Bug","bug",true,"Story")] };
        var items = Draft().Items.ToArray();
        items[2] = items[2] with { PlannedEdits=["docs/results.md"] };
        var second = items[2] with { Title="Repair", Kind="Bug", PrerequisiteIndexes=[2], PlannedEdits=["src/game.ts"] };
        var draft = Draft() with { Items=[.. items,second], Register=new([new(a,"next","Report",2),new(b,"next","Repair",3)],
            [],["docs/results.md","src/game.ts"],[]) };
        ScopedWorkRefinement.Validate(draft,request);
        Assert.Throws<AgentModelJsonException>(()=>ScopedWorkRefinement.Validate(draft with { Items=[.. items,
            second with { PlannedEdits=["docs/results.md"] }] },request));
        Assert.Throws<AgentModelJsonException>(()=>ScopedWorkRefinement.Validate(draft with { Items=[.. items,
            second with { PrerequisiteIndexes=[3] }] },request));
    }

    [Fact]
    public void Resource_identity_separates_readers_branches_and_repositories_and_checks_both_rename_paths()
    {
        var repository = Guid.NewGuid();
        var file = new WorkResourceClaim("file", repository, "src/game.ts", ResourceAccess.Write, "main");
        var writer = new EvidenceWriteScope([],[]) { Claims=[file] };
        Assert.True(writer.ConflictsWith(writer));
        foreach (var access in new[] {ResourceAccess.Read, ResourceAccess.Propose, ResourceAccess.Verify})
            Assert.False(writer.ConflictsWith(writer with { Claims=[file with { Access=access }] }));
        Assert.False(writer.ConflictsWith(writer with { Claims=[file with { IntegrationTarget="next" }] }));
        Assert.False(writer.ConflictsWith(writer with { Claims=[file with { ResourceId=Guid.NewGuid() }] }));
        writer.VerifyChanges(["src/game.ts"],repository,"main");
        Assert.Throws<InvalidOperationException>(()=>writer.VerifyChanges(["src/game.ts","src/renamed.ts"],repository,"main"));
        Assert.Throws<InvalidOperationException>(()=>writer.VerifyChanges(["src/game.ts"],repository,"other"));
        var doc = new WorkResourceClaim("document", Guid.NewGuid(), Guid.NewGuid().ToString(), ResourceAccess.Write, PriorRevisionId:Guid.NewGuid());
        Assert.True(doc.CompetesWith(doc with { PriorRevisionId=Guid.NewGuid() }));
        Assert.False((doc with { PriorRevisionId=null }).Valid);
        Assert.True(new WorkResourceClaim("output",repository,"baseline",ResourceAccess.Write).Valid);
        foreach (var path in new[] { "src/../game.ts", "src./game.ts", "src/NUL.txt", "src/.GIT/config", "src//game.ts", "src/game.ts " })
            Assert.False(EvidenceWriteScope.ValidTarget(path));
    }

    internal static WorkRefinementRequest Request() => new(Guid.NewGuid(), Guid.NewGuid(), "Deliver the remaining approved outcome",
        new(Guid.NewGuid(), Guid.NewGuid(), "approved-source"), [new("Epic","general.epic.v1",false,null),new("Story","general.story.v1",false,"Epic"),new("Task","general.task.v1",true,"Story")],
        [new("third-party-capable-author","Artifact","author")], ["Preserve the approved exclusions"]);
    internal static WorkRefinementDraft Draft() => new("Add the missing approved outcome without rewriting completed history", [
        new("Epic","Outcome","Approved future outcome",["Approved behavior works"],null,[],null),
        new("Story","Approaching outcome","A coherent independently verifiable increment",["Approved behavior works"],0,[],null),
        new("Task","Deliver outcome","Implementation and exact platform evidence",["Approved behavior works"],1,[],"third-party-capable-author")]);
}
