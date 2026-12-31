using System.Text.Json;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK.Tests;

public sealed class WorkAvailabilityContextTests
{
    [Fact]
    public async Task AvailabilityUsesOwnCommitmentsAndCalendarAcrossBoardsWithoutCountingProposedWorkTwice()
    {
        var f = new Fixture();
        var context = await WorkAvailabilityContext.ReadAsync(f.Board, f.Owner, f.Installation, [f.Proposed], f.Context);
        var material = context.Facts.GetProperty("material");
        Assert.Equal("Own investigation", Assert.Single(material.GetProperty("personalCommitments").EnumerateArray()).GetProperty("Title").GetString());
        Assert.Equal("Other committed work", Assert.Single(material.GetProperty("competingAssignments").EnumerateArray()).GetProperty("Title").GetString());
        Assert.Equal("Own booking", Assert.Single(material.GetProperty("calendar").EnumerateArray()).GetProperty("Title").GetString());
        Assert.DoesNotContain("Another person's", context.Facts.GetRawText());
        var unchanged = await WorkAvailabilityContext.ReadAsync(f.Board, f.Owner, f.Installation, [f.Proposed], f.Context);
        Assert.Equal(context.Fingerprint, unchanged.Fingerprint);
        f.CalendarRevision++;
        var changed = await WorkAvailabilityContext.ReadAsync(f.Board, f.Owner, f.Installation, [f.Proposed], f.Context);
        Assert.NotEqual(context.Fingerprint, changed.Fingerprint);
    }

    [Fact]
    public async Task AssignedAgentCoversAllEffortAcrossProjectsAndCalendarChangesDoNotInvalidateIt()
    {
        var f = new Fixture();
        var input = JsonSerializer.SerializeToElement(new { f.BoardId, RoleKey = "operations-analyst", PlanningRevision = 1,
            PlanningDigest = "accepted", RequestFingerprint = "request", WorkItems = new[] { new { WorkItemId = f.Proposed, outcome = "Research note" },
                new { WorkItemId = Guid.NewGuid(), outcome = "Verify findings" } } });
        var oldKey = WorkPlanningJudgments.EstimateStateKey("request", input);
        f.States[oldKey] = f.State(oldKey, JsonSerializer.SerializeToElement(new WorkPlanningJudgments.Assessment([new(8, "medium", "Research"), new(13, "low", "Verification")], 0, ["No calendar allocation supplied"], [])));
        using var client = new Replies();
        var first = await WorkPlanningJudgments.EstimateAsync(input, "request", f.Context, client, null, default);
        var replay = await WorkPlanningJudgments.EstimateAsync(input, "request", f.Context, client, null, default);
        Assert.Equal(1, client.Calls);
        Assert.Equal(21, WorkCapacityAssessment.FromEvidence(first.Artifact!.Payload, 21).OfferedPoints);
        Assert.Equal(first.Artifact.Payload.GetRawText(), replay.Artifact!.Payload.GetRawText());
        f.CalendarRevision++;
        var changed = await WorkPlanningJudgments.EstimateAsync(input, "request", f.Context, client, null, default);
        Assert.Equal(1, client.Calls);
        Assert.Equal(21, changed.Artifact!.Payload.GetProperty("AvailableSprintCapacity").GetDecimal());
        Assert.Equal(first.Artifact.Payload.GetProperty("AssessmentStateKey").GetString(), changed.Artifact.Payload.GetProperty("AssessmentStateKey").GetString());
        Assert.True(f.States.ContainsKey(oldKey));
        Assert.DoesNotContain("Own booking", client.LastInput);
        Assert.DoesNotContain("Other committed work", client.LastInput);
        Assert.DoesNotContain("Another person's", client.LastInput);
    }

    [Fact]
    public async Task Reviewed_estimate_uses_the_authorized_package_and_rejects_a_changed_revision()
    {
        foreach (var name in new[] { "guide","reordered" })
        {
            var recorded = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,"Fixtures",$"refinement-glimmer-{name}-estimate.json")));
            Assert.NotEmpty(recorded.GetProperty("blockers").EnumerateArray());
        }
        var f = new Fixture();
        var project = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        var member = new ArtifactPackageMemberDigest(Guid.NewGuid(),Guid.NewGuid(),"brief",new string('d',64));
        var digest = ArtifactPackageDigestCalculator.Calculate(packageId,1,[member]);
        var group = RefinementPublication.Group(["one"]);
        var input = JsonSerializer.SerializeToElement(new { f.BoardId, RoleKey="analyst", PlanningRevision=1,
            PlanningDigest="accepted", RequestFingerprint="request", WorkItems=new[] { new {
                WorkItemId=f.Proposed, Title="Publish guide", ArtifactPackageDigest=digest,
                DependencyWorkItemIds=Array.Empty<Guid>(), Constraints=new[] { group } } } });
        var data = new WorkItemPlanningSpecification(["Publish"],["Review"],[group]) {
            ArtifactPackageDigest=new(packageId,1,digest,DateTimeOffset.UtcNow,[member]) };
        f.Current = new(new(f.Board,"Board","",false,false,1,[]) { WorkstreamId=project },[],
            [new(f.Proposed,Guid.NewGuid(),null,null,"Task","Guide","","Ready","High",null,1,1,null) { Planning=data }]);
        f.Source = new(member.ArtifactId,"Guide","brief","Accepted",member.AcceptedRevisionId,null,
            member.AcceptedRevisionId,null,null,[new(member.AcceptedRevisionId,1,null,"Approved bilingual copy",
                member.Sha256,"Accepted",DateTimeOffset.UtcNow,null,null)]) { WorkstreamId=project };
        using var client = new Replies();
        f.Source = f.Source with { AcceptedRevisionId=Guid.NewGuid() };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            WorkPlanningJudgments.EstimateAsync(input,"request",f.Context,client,null,default));
        Assert.Equal(0,client.Calls);
        f.Source = f.Source with { AcceptedRevisionId=member.AcceptedRevisionId };
        await WorkPlanningJudgments.EstimateAsync(input,"request",f.Context,client,null,default);
        Assert.Contains("Approved bilingual copy",client.LastInput);
        Assert.DoesNotContain(member.ArtifactId.ToString(),client.LastInput);
        Assert.Equal(1,client.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Equivalent_assignments_rebuild_the_same_judgment_without_swapping_the_receipts(bool dependent)
    {
        async Task<string> Run(bool reverse)
        {
            var f = new Fixture();
            var first = f.Proposed;
            var second = Guid.NewGuid();
            var group = RefinementPublication.Group([first.ToString(), second.ToString()]);
            var work = new[] { "Audit", "Verify" }.Select((title,i) => new {
                WorkItemId = i == 0 ? first : second, Title=title, ArtifactPackageDigest=Guid.NewGuid().ToString(),
                AssignmentDecisionFingerprint=Guid.NewGuid().ToString(), DependencyWorkItemIds=dependent && i == 1 ? new[] {first} : [],
                Constraints = new[] { group, "Preserve the original" }
            }).ToArray();
            var input = JsonSerializer.SerializeToElement(new { f.BoardId, RoleKey = "analyst", PlanningRevision = 1,
                PlanningDigest = "accepted", RequestFingerprint = "request", WorkItems = reverse ? work.Reverse() : work });
            using var client = new Replies();
            var result = await WorkPlanningJudgments.EstimateAsync(input,"request",f.Context,client,null,default);
            var points = result.Artifact!.Payload.GetProperty("Estimates").EnumerateArray()
                .ToDictionary(e=>e.GetProperty("WorkItemId").GetGuid(),e=>e.GetProperty("EstimatePoints").GetInt32());
            Assert.Equal(8,points[first]);
            Assert.Equal(13,points[second]);
            Assert.Contains("Preserve the original",client.LastInput);
            Assert.DoesNotContain(first.ToString(),client.LastInput);
            if (dependent)
            {
                var offered = JsonSerializer.Deserialize<JsonElement>(client.LastInput).GetProperty("work");
                Assert.Equal(0,Assert.Single(offered[1].GetProperty("prerequisiteIndexes").EnumerateArray()).GetInt32());
                Assert.Empty(offered[0].GetProperty("prerequisiteIndexes").EnumerateArray());
            }
            return client.LastInput;
        }
        Assert.Equal(await Run(false),await Run(true));
    }

    [Fact]
    public async Task Estimate_preserves_references_to_prerequisites_outside_the_current_offer()
    {
        var f = new Fixture();
        var previous = Guid.NewGuid();
        var group = RefinementPublication.Group([f.Proposed.ToString(),previous.ToString()]);
        var input = JsonSerializer.SerializeToElement(new { f.BoardId, RoleKey="analyst", PlanningRevision=1,
            PlanningDigest="accepted", RequestFingerprint="request", WorkItems=new[] {
                new { WorkItemId=f.Proposed, Title="Verify", DependencyWorkItemIds=new[] { previous },
                    Constraints=new[] { group } } } });
        using var client = new Replies();
        await WorkPlanningJudgments.EstimateAsync(input,"request",f.Context,client,null,default);
        var offered = Assert.Single(JsonSerializer.Deserialize<JsonElement>(client.LastInput).GetProperty("work").EnumerateArray());
        Assert.Equal(previous,Assert.Single(offered.GetProperty("DependencyWorkItemIds").EnumerateArray()).GetGuid());
        Assert.False(offered.TryGetProperty("prerequisiteIndexes",out _));
    }

    [Fact]
    public async Task Changing_one_candidate_preserves_current_effort_and_does_not_reuse_the_request()
    {
        var f = new Fixture();
        using var client = new Replies();
        var other = Guid.NewGuid();
        Task<AgentCoordinationTurnResult> Run(string key, string criterion) => WorkPlanningJudgments.EstimateAsync(
            JsonSerializer.SerializeToElement(new { f.BoardId, RoleKey = "writer", PlanningRevision = 1,
                PlanningDigest = "stable", RequestFingerprint = key, WorkItems = new[] {
                    new { WorkItemId = f.Proposed, criterion = "Publish report" },
                    new { WorkItemId = other, criterion } } }), key, f.Context, client, null, default);
        await Run("a", "Check report");
        var second = await Run("b", "Check additional section");
        Assert.Equal(2, client.Calls);
        Assert.DoesNotContain("Publish report", client.LastInput);
        Assert.Contains("Check additional section", client.LastInput);
        Assert.Equal(2, second.Artifact!.Payload.GetProperty("Estimates").GetArrayLength());
        await Run("c", "Check additional section");
        Assert.Equal(2, client.Calls);
    }

    private sealed class Fixture
    {
        public Guid Board { get; } = Guid.NewGuid();
        public Guid BoardId => Board;
        public Guid Owner { get; } = Guid.NewGuid();
        public Guid Installation { get; } = Guid.NewGuid();
        public Guid Proposed { get; } = Guid.NewGuid();
        private Guid OtherBoard { get; } = Guid.NewGuid();
        private Guid OtherOwner { get; } = Guid.NewGuid();
        private Guid Booking { get; } = Guid.NewGuid();
        public long CalendarRevision { get; set; } = 1;
        public Dictionary<string, AgentOperatingStateResponse> States { get; } = [];
        public AgentRuntimeContext Context { get; }
        public WorkBoardDetail? Current { get; set; }
        public ArtifactDocument? Source { get; set; }

        public Fixture()
        {
            WorkBoardSummary BoardSummary(Guid id) => new(id, "Operations", "", false, false, 1, []);
            WorkItem Work(Guid id, Guid owner, string title) => new(id, Guid.NewGuid(), null, null, "Task", title, "", "Running", "High", 3, 1, 1, null,
                AssignedEmployeeId: owner);
            PersonalTodoItem Todo(Guid owner, string title) => JsonSerializer.Deserialize<PersonalTodoItem>("{}")! with {
                Id = Guid.NewGuid(), OwnerOrganizationUserId = owner, Title = title, Status = "Running", IsExecutable = true };
            var own = Todo(Owner, "Own investigation"); var other = Todo(OtherOwner, "Another person's investigation");
            var agenda = new PersonalTodoDirectory([new(Guid.NewGuid(), Owner, "Owner", null, null, 1, [own]),
                new(Guid.NewGuid(), OtherOwner, "Other", null, null, 1, [other])], Owner);
            var runtime = new AgentTestRuntime()
                .RegisterCapability<WorkBoardListRequest, IReadOnlyList<WorkBoardSummary>>(WorkBoardCapabilities.Read,
                    (_, _) => Task.FromResult<IReadOnlyList<WorkBoardSummary>>([BoardSummary(Board), BoardSummary(OtherBoard)]))
                .RegisterCapability<object,ArtifactDocument>(PlatformCapabilities.ArtifactRead,(_,_)=>Task.FromResult(Source!))
                .RegisterCapability<WorkBoardReference, WorkBoardDetail>(WorkItemCapabilities.Read, (r, _) => Task.FromResult(Current ?? new WorkBoardDetail(BoardSummary(r.BoardId), [],
                    r.BoardId == Board ? [Work(Proposed, Owner, "Proposed work")] : [Work(OtherBoard, Owner, "Other committed work"), Work(OtherOwner, OtherOwner, "Another person's assignment")])))
                .RegisterCapability<object, PersonalTodoDirectory>(PersonalTodoCapabilities.Read, (_, _) => Task.FromResult(agenda))
                .RegisterCapability<CalendarQuery, BusinessCalendarView>(CalendarCapabilities.Read, (r, _) => {
                    Assert.True(r.To > r.From);
                    CalendarOccurrence Occurrence(Guid id, Guid owner, string title) {
                        var input = new CalendarEventInput(title, r.From.UtcDateTime.AddHours(1), r.From.UtcDateTime.AddHours(2));
                        return new(id, input.StartLocal, r.From.AddHours(1), r.From.AddHours(2), new(id, CalendarRevision, owner, input, false, true), input);
                    }
                    return Task.FromResult(new BusinessCalendarView("UTC", CalendarRevision, Owner, true, true, [],
                        [Occurrence(Booking, Owner, "Own booking"), Occurrence(OtherOwner, OtherOwner, "Another person's booking")]));
                })
                .RegisterCapability<AgentOperatingStateReadRequest, AgentOperatingStateReadResponse>(PlatformCapabilities.AgentOperatingStateRead,
                    (r, _) => Task.FromResult(new AgentOperatingStateReadResponse(States.GetValueOrDefault(r.StateKey))))
                .RegisterCapability<AgentOperatingStateWriteRequest, AgentOperatingStateResponse>(PlatformCapabilities.AgentOperatingStateWrite,
                    (r, _) => Task.FromResult(States[r.StateKey] = State(r.StateKey, r.Payload)));
            Context = runtime.CreateContext(installationId: Installation.ToString(), identity: new(Owner.ToString(), "Owner", null, null, null, [], null, null, null));
        }

        public AgentOperatingStateResponse State(string key, JsonElement payload) => new(Guid.NewGuid(), key, "test", 1, "Active", new Dictionary<string, string>(), [], "test", [],
            Guid.NewGuid(), payload, 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
    }

    private sealed class Replies : IChatClient
    {
        public int Calls { get; private set; }
        public string LastInput { get; private set; } = "";
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            LastInput = messages.Last().Text!;
            Calls++;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(new {
                estimates = new[] { new { points = 8, confidence = "medium", rationale = "Research uncertainty" },
                    new { points = 13, confidence = "low", rationale = "Integration and verification" } }.Take(JsonDocument.Parse(LastInput).RootElement.GetProperty("work").GetArrayLength()),
                assumptions = Array.Empty<string>(), blockers = Array.Empty<string>() }))));
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
