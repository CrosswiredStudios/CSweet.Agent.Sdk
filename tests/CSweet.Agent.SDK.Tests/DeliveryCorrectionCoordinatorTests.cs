using System.Text.Json;
using CSweet.WorkManagement.Contracts;
using CSweet.Agent.Testing;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK.Tests;

public sealed class DeliveryCorrectionCoordinatorTests
{
    [EvidencePolicyTests.LocalFact, Trait("Category","LocalInference")]
    public async Task Live_planning_groups_same_failure_and_keeps_distinct_repairs()
    {
        var f = new Fixture();
        var plan = f.Plans[0];
        var reports = new[] { "Scaffold starts with a blank page on clean launch", "Clean first launch of scaffold shows no content", "Scaffold verification script imports an untracked helper" }
            .Select((summary, i) => plan.Findings[0] with { Id = new Guid(i + 1, 0, 0, new byte[8]), Summary = summary }).ToArray();
        f.Plans[0] = plan with { Findings = reports, Corrections = [plan.Corrections[0] with { FindingIds = reports.Select(x => x.Id).ToArray() }] };
        var prepared = new List<WorkCorrectionPreparation>();
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => new EvidencePolicyTests.Inference(),
            (request, _) => { prepared.Add(request); return Task.CompletedTask; }, default);
        Assert.True(prepared.Count == 1 && prepared[0].TaskIds.Count == 1, f.Plans[0].Corrections[0].WaitingReason);
        var task = f.Created.Values.Single(x => x.Id == Assert.Single(prepared[0].TaskIds));
        Assert.Equal(f.Source.Planning!.AcceptanceCriteria.Count + 2, task.Planning!.AcceptanceCriteria.Count);
        Assert.Contains(task.Planning.AcceptanceCriteria, c => c.Contains("untracked helper"));
    }

    [Fact]
    public async Task Equivalent_findings_preserve_ids_without_repeating_acceptance_criteria()
    {
        var f = new Fixture();
        var plan = f.Plans[0];
        var reports = new[] { "Displayed amount stale after refund", "Refund leaves the old amount visible", "Refund sent twice" }
            .Select((summary, i) => plan.Findings[0] with { Id = new Guid(i + 1, 0, 0, new byte[8]), Summary = summary }).ToArray();
        f.Plans[0] = plan with { Findings = reports, Corrections = [plan.Corrections[0] with { FindingIds = reports.Select(x => x.Id).ToArray() }] };
        using var client = new SelectionClient("""
            {"equivalentGroups":[[0,1]]}
            """);
        var prepared = new List<WorkCorrectionPreparation>();
        Task Prepare(WorkCorrectionPreparation request, CancellationToken _) { prepared.Add(request); return Task.CompletedTask; }
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, Prepare, default);
        var id = Assert.Single(Assert.Single(prepared).TaskIds);
        var task = f.Created.Values.Single(x => x.Id == id);
        Assert.Equal(f.Source.Planning!.AcceptanceCriteria.Count + 2, task.Planning!.AcceptanceCriteria.Count);
        Assert.Equal(3, f.Plans[0].Corrections[0].FindingIds.Count);
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => throw new InvalidOperationException(), Prepare, default);
        Assert.Equal(3, f.Created.Count);
        Assert.Equal(id, Assert.Single(prepared.Last().TaskIds));
        Assert.Throws<AgentModelJsonException>(() => DeliveryCorrectionCoordinator.Representatives([0,1,2], [[0,1],[1,2]]));
        Assert.Throws<AgentModelJsonException>(() => DeliveryCorrectionCoordinator.Representatives([0,1], [[0,2]]));
    }

    [Fact]
    public async Task SeveralSourcesUseIndexedJudgmentsAndOneRetainedWorkflowWithNormalSprintPreparation()
    {
        var f=new Fixture {Ambiguous=true};var old=f.Plans[0];var first=old.Findings[0];
        var second=first with {Id=Guid.NewGuid(),Summary="A separate retained implementation defect"};
        f.Plans[0]=old with {Findings=[first,second],Corrections=[old.Corrections[0] with {FindingIds=[first.Id,second.Id]}]};
        // Findings are sorted by their code-owned identity before indexes are supplied.
        using var client=new SelectionClient("{\"disposition\":\"repair\",\"rationale\":\"Two implementation boundaries need repair\",\"repairs\":[{\"sourceIndex\":0,\"findingIndexes\":[0],\"rationale\":\"First source owns this behavior\"},{\"sourceIndex\":1,\"findingIndexes\":[1],\"rationale\":\"Second source owns this behavior\"}]}");
        var prepared=new List<WorkCorrectionPreparation>();
        Task Prepare(WorkCorrectionPreparation request,CancellationToken _){prepared.Add(request);return Task.CompletedTask;}
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),()=>client,Prepare,default);
        Assert.Equal(2,Assert.Single(prepared).TaskIds.Count);Assert.Equal(2,f.Plans[0].Corrections[0].SourceItemIds!.Count);
        Assert.Equal(4,f.Created.Count);Assert.Equal(0,f.Starts);Assert.Equal(1,client.Calls);
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),()=>throw new InvalidOperationException("Replay must not infer again"),Prepare,default);
        Assert.Equal(4,f.Created.Count);Assert.Equal(2,prepared.Count);
    }

    [Fact]
    public async Task ArtifactCorrectionRetainsDocumentDeliveryAndUsesTheManagersOrdinaryPreparationCallback()
    {
        var f=new Fixture();
        f.Source=f.Source with {Delivery=f.Source.Delivery! with {RepositoryId=Guid.Empty,DeliveryKind="Artifact",BaseBranch=""}};
        var root=f.Plans[0];
        var execution=root.Executions.Single();
        f.Plans[0]=root with {Branches=[],Executions=[execution with {Candidate=execution.Candidate! with {
            Repositories=[],Documents=[new(f.Source.Id,Guid.NewGuid(),Guid.NewGuid(),"document")]}}]};
        var prepared=new List<WorkCorrectionPreparation>();
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),()=>throw new InvalidOperationException("A sole source needs no model"),
            (request,_)=>{prepared.Add(request);return Task.CompletedTask;},default);
        Assert.Single(prepared);Assert.Equal(0,f.Starts);
        Assert.Equal("Artifact",f.Created.Values.Single(i=>i.Delivery is not null).Delivery!.DeliveryKind);
        Assert.Empty(f.Plans.Single(p=>p.Id!=root.Id).Branches);
        Assert.Equal(root.Scopes.Single(s=>s.Scope=="Release").TicketWorkflow!.Steps,
            f.Plans.Single(p=>p.Id!=root.Id).Scopes.Single(s=>s.Scope=="Release").TicketWorkflow!.Steps);
    }

    [Fact]
    public async Task Lost_create_response_and_cold_restart_reuse_one_corrective_task_and_start_a_separate_sprint_without_a_model()
    {
        var f=new Fixture { LoseCreateResponse=true };
        await Assert.ThrowsAsync<IOException>(()=>DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),default));
        Assert.Single(f.Created.Where(x=>x.Key.EndsWith(":task")));
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),default);
        Assert.Single(f.Created.Where(x=>x.Key.EndsWith(":task")));
        Assert.Equal("Completed",f.Source.Status);Assert.Equal(f.OriginalSprint,f.Source.SprintId);
        Assert.NotEqual(f.OriginalSprint,f.Sprint!.Id);Assert.Equal("Active",f.Sprint.Status);
        Assert.Equal(1,f.Starts);Assert.Equal("Paused",f.Plans[0].Status);
        var follow=Assert.Single(f.Plans.Where(p=>p.Id!=f.OriginalPlan));
        Assert.Equal("Active",follow.Status);
        Assert.Equal(f.Plans[0].Scopes.Single(s=>s.Scope=="Release").TicketWorkflow!.Steps.Select(s=>s.Key),follow.Scopes.Single(s=>s.Scope=="Release").TicketWorkflow!.Steps.Select(s=>s.Key));
        Assert.Equal(f.Plans[0].Scopes.Single(s=>s.Scope=="Release").Planning.AcceptanceCriteria,
            follow.Scopes.Single(s=>s.Scope=="Release").Planning.AcceptanceCriteria);
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),default);
        Assert.Equal(1,f.Starts);Assert.Equal(3,f.Created.Count);Assert.Equal("Open",f.Plans[0].Findings[0].Status);
    }

    [Fact]
    public async Task Interrupted_sprint_start_resumes_bound_work_instead_of_replanning_or_claiming_acceptance()
    {
        var f=new Fixture { DenyStart=true };
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),default);
        Assert.Contains("preflight",Assert.Single(f.Plans[0].Corrections).WaitingReason);
        Assert.Equal(3,f.Created.Count);Assert.Equal(0,f.Starts);
        f.DenyStart=false;
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),default);
        Assert.Equal(1,f.Starts);Assert.Equal(3,f.Created.Count);
    }

    [Fact]
    public async Task Multiple_implementation_owners_require_an_owned_selection_without_creating_speculative_work()
    {
        var f=new Fixture();f.Ambiguous=true;
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project,f.Context(),default);
        Assert.Empty(f.Created);Assert.Equal(0,f.Starts);
        var c=Assert.Single(f.Plans[0].Corrections);Assert.Equal(f.Manager,c.OwnerOrganizationUserId);
        // With no planning model the owner chooses which task's owner fixes it.
        Assert.Contains("Waiting for the owner to choose",c.WaitingReason);
        var decision=Assert.Single(f.Decisions);
        Assert.Equal(DeliveryCorrectionCoordinator.SourceDecisionType,decision.TypeKey);
        Assert.Equal(new[]{"source:"+f.Source.Id.ToString("N"),"source:"+f.OtherSource!.Id.ToString("N"),DeliveryCorrectionCoordinator.KeepWaitingOption},
            decision.Options.Select(o=>o.Id));
    }

    // QFN Games, 2026-11-12: the model answered NeedsPlanning; its rationale differed every call, so each wait write looked
    // new, woke the manager and asked the model again about every 45 seconds.
    [Fact]
    public async Task Needs_planning_asks_the_model_once_and_the_owner_once_however_often_the_manager_wakes()
    {
        var f = PrismCase();
        using var client = new SelectionClient(NeedsPlanning());
        for (var wake = 0; wake < 4; wake++)
            await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Equal(1, client.Calls);
        Assert.Single(f.Decisions);
        Assert.Equal(1, f.WaitWrites);
        Assert.Empty(f.Created);
        Assert.Contains("Waiting for the owner to choose", f.Plans[0].Corrections[0].WaitingReason);
    }

    [Fact]
    public async Task Owner_choice_assigns_the_correction_and_creates_corrective_work_without_another_model_call()
    {
        var f = PrismCase();
        using var client = new SelectionClient(NeedsPlanning());
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        f.Decisions[0] = f.Decisions[0] with { Status = DecisionStatuses.Decided, SelectedOptionId = "source:" + f.Source.Id.ToString("N") };
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Equal(1, client.Calls);
        Assert.Equal(f.Source.Id, f.Plans[0].Corrections[0].SourceItemId);
        Assert.Equal(3, f.Created.Count);
        Assert.Equal(1, f.Starts);
    }

    [Fact]
    public async Task Owner_keeping_the_increment_waiting_creates_nothing_and_stops_asking()
    {
        var f = PrismCase();
        using var client = new SelectionClient(NeedsPlanning());
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        f.Decisions[0] = f.Decisions[0] with { Status = DecisionStatuses.Decided, SelectedOptionId = DeliveryCorrectionCoordinator.KeepWaitingOption };
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Equal(1, client.Calls);
        Assert.Single(f.Decisions);
        Assert.Empty(f.Created);
        Assert.Contains("keep this increment waiting", f.Plans[0].Corrections[0].WaitingReason);
        Assert.Equal(2, f.WaitWrites);
    }

    [Fact]
    public async Task Without_decision_access_the_stable_marker_still_stops_repeat_model_calls()
    {
        var f = PrismCase();
        f.DenyDecisions = true;
        using var client = new SelectionClient(NeedsPlanning());
        for (var wake = 0; wake < 3; wake++)
            await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Equal(1, client.Calls);
        Assert.Equal(1, f.WaitWrites);
        Assert.Contains("[selection ", f.Plans[0].Corrections[0].WaitingReason);
    }

    // QFN Games, 2026-11-12: build readiness asked a dependency-pin increment for a runnable test package.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task A_no_runnable_package_finding_reruns_acceptance_only_when_every_task_declared_no_browser_output(bool declaredNone, bool recovers)
    {
        var f = PrismCase();
        f.NoRunnablePackageCase(declaredNone);
        using var client = new SelectionClient(NeedsPlanning());
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Equal(recovers ? 1 : 0, f.Recoveries.Count);
        Assert.Equal(recovers ? 0 : 1, client.Calls);
        Assert.Empty(f.Created);
        if (recovers) Assert.Equal(f.Plans[0].Executions[0].Id, f.Recoveries[0].ExecutionId);
    }

    [Fact]
    public async Task Two_source_prism_case_selects_scene_scope_before_creating_work_and_starts_corrective_sprint()
    {
        var f = PrismCase();
        using var client = new SelectionClient(f.ChooseScene());
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);

        Assert.Equal(1, client.Calls);
        Assert.Contains("Out of scope: scene code", client.Input);
        Assert.Contains("SAMPLE_POINTS.brickExplosive", client.Input);
        var correction = Assert.Single(f.Plans[0].Corrections);
        Assert.Equal(f.Source.Id, correction.SourceItemId);
        Assert.NotNull(correction.FollowUpPlanId);
        Assert.Equal(3, f.Created.Count);
        Assert.Equal("Active", f.Sprint!.Status);
        Assert.Equal(1, f.Starts);
        Assert.Equal(new[] { "select", "create", "create", "create", "bind" }, f.Effects);
        Assert.Equal("Completed", f.Source.Status);
        Assert.Equal("Completed", f.OtherSource!.Status);
        Assert.Equal(f.OriginalSprint, f.Source.SprintId);
        Assert.Equal("Open", f.Plans[0].Findings[0].Status);

        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(),
            () => throw new InvalidOperationException("Saved selection must not ask the model again"), default);
        Assert.Equal(3, f.Created.Count);
        Assert.Equal(1, f.Starts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saved_multi_source_selection_survives_lost_selection_or_task_response(bool loseSelection)
    {
        var f = PrismCase();
        f.LoseSelectionResponse = loseSelection;
        f.LoseCreateResponse = !loseSelection;
        using var client = new SelectionClient(f.ChooseScene());
        await Assert.ThrowsAsync<IOException>(() => DeliveryCorrectionCoordinator.ReconcileProjectAsync(
            f.Project, f.Context(), () => client, default));
        Assert.Equal(f.Source.Id, f.Plans[0].Corrections[0].SourceItemId);
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(),
            () => throw new InvalidOperationException("Cold restart must reuse persisted source"), default);
        Assert.Equal(1, client.Calls);
        Assert.Equal(3, f.Created.Count);
        Assert.Equal(1, f.Starts);
    }

    [Theory]
    [InlineData("outside")]
    [InlineData("fabricated-scope")]
    [InlineData("fabricated-finding")]
    [InlineData("shared-scope")]
    [InlineData("missing-finding")]
    [InlineData("duplicate-finding")]
    [InlineData("mixed-sources")]
    [InlineData("malformed")]
    [InlineData("uncertain")]
    [InlineData("null-choice")]
    public async Task Unsupported_or_ambiguous_selection_retains_manager_wait_without_mutations(string scenario)
    {
        var f = PrismCase();
        var finding = f.Plans[0].Findings[0];
        object Choice(Guid source, string scope = "Implement the placeholder scene and its sample mapping", string? findingEvidence = null) =>
            new { findingId = finding.Id, sourceItemId = source, scopeEvidence = scope, findingEvidence = findingEvidence ?? finding.Summary };
        var choices = scenario switch
        {
            "outside" => new[] { Choice(Guid.NewGuid()) },
            "fabricated-scope" => new[] { Choice(f.Source.Id, "A fabricated implementation scope") },
            "fabricated-finding" => new[] { Choice(f.Source.Id, findingEvidence: "A fabricated validation result") },
            "shared-scope" => new[] { Choice(f.Source.Id, "Preserve all accepted project constraints") },
            "missing-finding" => Array.Empty<object>(),
            "duplicate-finding" => new[] { Choice(f.Source.Id), Choice(f.Source.Id) },
            "mixed-sources" => new[] { Choice(f.Source.Id), Choice(f.OtherSource!.Id) },
            _ => new[] { Choice(f.Source.Id) }
        };
        var response = scenario == "malformed" ? "{" : scenario == "null-choice" ?
            "{\"disposition\":\"Select\",\"choices\":[null],\"reason\":\"Choose the scene\"}" : JsonSerializer.Serialize(new {
            disposition = scenario == "uncertain" ? "NeedsPlanning" : "Select", choices,
            reason = "Scope evidence does not establish one responsible implementation." });
        using var client = new SelectionClient(response);
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Empty(f.Created);
        Assert.Equal(0, f.Starts);
        Assert.Null(f.Plans[0].Corrections[0].SourceItemId);
        Assert.Equal("NeedsPlanning", f.Plans[0].Corrections[0].Status);
        Assert.NotEmpty(f.Plans[0].Corrections[0].WaitingReason!);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("competing-source")]
    [InlineData("plan")]
    [InlineData("denied")]
    [InlineData("timeout")]
    [InlineData("provider")]
    public async Task Changed_or_unavailable_selection_never_starts_speculative_work(string scenario)
    {
        var f = PrismCase();
        using var client = new SelectionClient(f.ChooseScene(), () => {
            if (scenario == "source") f.Source = f.Source with { Revision = f.Source.Revision + 1 };
            if (scenario == "competing-source") f.OtherSource = f.OtherSource! with { Revision = f.OtherSource.Revision + 1 };
            if (scenario == "plan") f.Plans[0] = f.Plans[0] with { Revision = f.Plans[0].Revision + 1 };
            if (scenario == "denied") f.DenySelection = true;
            if (scenario == "timeout") throw new OperationCanceledException();
            if (scenario == "provider") throw new HttpRequestException("Unavailable");
        });
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Empty(f.Created);
        Assert.Equal(0, f.Starts);
        Assert.Null(f.Plans[0].Corrections[0].SourceItemId);
        Assert.Equal("NeedsPlanning", f.Plans[0].Corrections[0].Status);
    }

    [Fact]
    public async Task Caller_cancellation_propagates_without_saving_a_planning_wait()
    {
        var f = PrismCase();
        using var cancellation = new CancellationTokenSource();
        using var client = new SelectionClient(f.ChooseScene(), () => {
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DeliveryCorrectionCoordinator.ReconcileProjectAsync(
            f.Project, f.Context(), () => client, cancellation.Token));
        Assert.Empty(f.Effects);
        Assert.Empty(f.Created);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_finding_requires_coverage_and_cross_source_findings_are_not_merged_into_one_repair(bool split)
    {
        var f = PrismCase();
        var first = f.Plans[0].Findings[0];
        var second = first with { Id = Guid.NewGuid(), Summary = split ? "The exact Phaser dependency lockfile is invalid." : "Another placeholder scene sample selects the wrong colour." };
        f.Plans[0] = f.Plans[0] with { Findings = [first, second], Corrections = [f.Plans[0].Corrections[0] with { FindingIds = [first.Id, second.Id] }] };
        var answer = JsonSerializer.Serialize(new { disposition = "Select", reason = "Map the retained findings to their original implementation scopes.", choices = new[] {
            new { findingId = first.Id, sourceItemId = f.Source.Id, scopeEvidence = "Implement the placeholder scene and its sample mapping", findingEvidence = first.Summary },
            new { findingId = second.Id, sourceItemId = split ? f.OtherSource!.Id : f.Source.Id,
                scopeEvidence = split ? "Pin the Phaser dependency and commit its deterministic lockfile." : "Implement the placeholder scene and its sample mapping", findingEvidence = second.Summary }
        } });
        using var client = new SelectionClient(answer);
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Equal(split ? 0 : 1, f.Starts);
        Assert.Equal(split ? 0 : 3, f.Created.Count);
        if (split) Assert.Null(f.Plans[0].Corrections[0].SourceItemId);
        else Assert.Equal(f.Source.Id, f.Plans[0].Corrections[0].SourceItemId);
    }

    [Fact]
    public async Task Source_selection_retains_decision_evidence_beyond_old_prompt_clipping_limits()
    {
        var f = PrismCase();
        const string scope = "The exact explosive brick sample must match its documented red colour.";
        const string findingTail = "Explosive brick sample is purple instead of the documented red.";
        f.Source = f.Source with { Planning = new([new string('x', 9000), scope],
            [new string('y', 4000), "Explosive brick sample is red"]) };
        var finding = f.Plans[0].Findings[0] with { Summary = new string('z', 4000) + findingTail };
        f.Plans[0] = f.Plans[0] with { Findings = [finding] };
        var answer = JsonSerializer.Serialize(new { disposition = "Select", reason = "The full accepted scope matches the exact finding.",
            choices = new[] { new { findingId = finding.Id, sourceItemId = f.Source.Id,
                scopeEvidence = scope, findingEvidence = findingTail } } });
        using var client = new SelectionClient(answer);
        await DeliveryCorrectionCoordinator.ReconcileProjectAsync(f.Project, f.Context(), () => client, default);
        Assert.Contains(scope, client.Input);
        Assert.Contains(findingTail, client.Input);
        Assert.Contains("Explosive brick sample is red", client.Input);
        Assert.Equal(1, f.Starts);
        Assert.Equal(f.Source.Id, f.Plans[0].Corrections[0].SourceItemId);
    }

    private static string NeedsPlanning() => JsonSerializer.Serialize(new { disposition = "NeedsPlanning", choices = Array.Empty<object>(),
        reason = "The finding is outside every supplied source: " + Guid.NewGuid() });

    private static Fixture PrismCase()
    {
        var f = new Fixture { Ambiguous = true };
        f.Source = f.Source with { Title = "[chromium-static-scaffold] Create Chromium static scaffold and placeholder scene",
            Planning = new(["Implement the placeholder scene and its sample mapping", "Preserve all accepted project constraints"], ["Scene sample points match documented colours"]) };
        f.OtherSource = f.Source with { Id = f.OtherSource!.Id, Title = "[dependency-pin-phaser] Pin Phaser version and commit lockfile",
            Planning = new(["Pin the Phaser dependency and commit its deterministic lockfile. Out of scope: scene code.",
                "Preserve all accepted project constraints"], ["Installed metadata matches the exact Phaser pin"]) };
        f.Plans[0] = f.Plans[0] with { Findings = [f.Plans[0].Findings[0] with {
            Summary = "SAMPLE_POINTS.brickExplosive maps to brickTough purple while SAMPLE_COLORS.brickExplosive documents red." }] };
        return f;
    }

    private sealed class SelectionClient(string response, Action? onCall = null) : IChatClient
    {
        public int Calls;
        public string Input = "";
        public void Dispose() { }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            Assert.Empty(options!.Tools!);
            Assert.Null(options.MaxOutputTokens);
            Input = messages.Last().Text;
            onCall?.Invoke();
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, response)));
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class RepairManager(Guid project, IChatClient client, List<WorkCorrectionPreparation> preparations) : CSweetAgentBase
    {
        public override string AgentId => "fixture.repair-manager";
        public override string Version => "1.0.0";
        public override Task HandleEventAsync(AgentEventEnvelope message, AgentRuntimeContext context, CancellationToken ct) =>
            message.EventType == WorkDeliveryCapabilities.Changed
                ? DeliveryCorrectionCoordinator.ReconcileProjectAsync(project, context, () => client, (prepared, _) =>
                  { preparations.Add(prepared); return Task.CompletedTask; }, ct)
                : base.HandleEventAsync(message, context, ct);
    }

    [Theory, Trait("Category", "AgentHarness")]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(false, "changed-digest")]
    [InlineData(false, "changed-revision")]
    [InlineData(false, "changed-content")]
    public async Task Rejected_document_refreshes_its_consumer_after_restart_without_duplicate_work(
        bool compound, string? mismatch = null)
    {
        var f = new Fixture { Ambiguous = true };
        WorkItem Document(WorkItem item, params Guid[] inputs) => item with {
            Planning = item.Planning! with { DeliveryKind = "Artifact", DependencyItemIds = inputs },
            Delivery = item.Delivery! with { RepositoryId = Guid.Empty, DeliveryKind = "Artifact",
                BaseBranch = "", DependencyItemIds = inputs },
            StageAssignments = item.StageAssignments.Where(a => a.StageKey is "development" or "quality").ToArray()
        };
        f.Source = Document(f.Source);
        f.OtherSource = Document(f.OtherSource!, f.Source.Id);
        var plan = f.Plans[0];
        var rejected = plan.Executions.Single();
        const string draft = "Draft source for review";
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(draft)));
        var candidate = rejected.Candidate! with {
            Repositories = [], Documents = new[] { f.Source.Id, f.OtherSource.Id }.Select(id =>
                new WorkDeliveryDocumentCandidate(id, Guid.NewGuid(), Guid.NewGuid(), digest)).ToArray()
        };
        f.Plans[0] = plan with { Branches = [], Executions = [rejected with { Candidate = candidate }] };
        var reads = 0;
        f.Platform.RegisterCapability<ReadWorkDeliveryEvidenceRequest, WorkDeliveryEvidenceResponse>(
            WorkDeliveryCapabilities.Evidence, (r, _) => {
                Assert.Equal(plan.Id, r.PlanId);
                Assert.Equal(rejected.Id, r.ExecutionId);
                reads++;
                return Task.FromResult(new WorkDeliveryEvidenceResponse(
                    mismatch == "changed-digest" ? candidate with { Digest = "changed" } : candidate,
                    candidate.Documents.Select(d => new WorkDeliveryDocumentContent(d.ArtifactId,
                        mismatch == "changed-revision" ? Guid.NewGuid() : d.RevisionId, d.Sha256,
                        mismatch == "changed-content" ? "Changed" : draft)).ToArray()));
            });
        if (compound)
        {
            // Retain the previous model's refinement, with project identifiers removed.
            var correction = plan.Corrections.Single();
            var key = AgentOperatingStateKey.Create("correction-planning:v1", new { correction.Id, correction.CandidateDigest });
            const string reason = """No unambiguous repair is supported by the retained evidence alone. The conflicts require accountable choices among competing exact values that cannot be invented or inferred: draft A proposes multiball cap 5/no timed duration and slow ball 10s, while the integrated sections specify multiball cap 4/12.0s and slow ball 8s; D-01/D-02 leave the serve/minimum baseline and +12 px/s paddle-return interaction with progression-baseline changes unresolved; and D-03/D-04 leave widen-paddle carrier bricks in layout Steps 1-3, multiball falling-item generation, and numeric pickup fall speeds for all three power-ups unspecified. The integrated source must preserve sibling sections verbatim, add only traceability, and fail closed rather than author new gameplay, power-up, or difficulty values or invent values outside the design gate. The owning sibling sources each exclude the other power-ups, layout, or core values, so a single repair assignment cannot legitimately resolve the compound spawn/baseline issues. Refinement is required from an accountable decision-maker to select one baseline and one set of exact values, or to explicitly supersede/flag the conflicting draft, before upstream authors revise and the integrated document is refreshed. No approval, waiver, or evidence is invented here.""";
            await DurableWorkHandoff.GetOrCreateAsync(key, "work.correction.planning.v1",
                () => Task.FromResult(new { Repairs = Array.Empty<object>(), Rationale = reason }), f.Context(), default);
        }
        var client = new SelectionClient(compound ?
            """{"disposition":"repair","rationale":"Use the reviewed section for every reference.","repairs":[{"sourceIndex":0,"findingIndexes":[0],"rationale":"Draft the rule."},{"sourceIndex":1,"findingIndexes":[0],"rationale":"Update the cross-reference."}]}""" :
            """{"disposition":"repair","rationale":"Use the reviewed section for every reference.","repairs":[{"sourceIndex":0,"findingIndexes":[0],"rationale":"Owns the rule."}]}""");
        var prepared = new List<WorkCorrectionPreparation>();
        var eventId = Guid.NewGuid();
        for (int i = 0; i < 2; i++)
        {
            var host = new AgentTestHost(new RepairManager(f.Project, client, prepared), f.Platform, f.Context().Identity);
            var result = await host.DeliverEventAsync(WorkDeliveryCapabilities.Changed, new { plan.Id }, eventId);
            Assert.True(result.Succeeded, result.Error);
            if (mismatch is not null)
            {
                Assert.Empty(f.Created);
                Assert.Single(f.Plans);
                Assert.Equal(0, client.Calls);
                Assert.NotEmpty(prepared);
                Assert.All(prepared, p => Assert.False(string.IsNullOrWhiteSpace(p.RefinementReason)));
                continue;
            }
            var repairs = f.Created.Values.Where(i => i.Delivery != null).ToArray();
            Assert.Equal(2, repairs.Length);
            var section = Assert.Single(repairs, i => i.Delivery!.DependencyItemIds.SequenceEqual([f.Source.Id]));
            var integration = Assert.Single(repairs, i => i.Id != section.Id);
            Assert.Equal(new[] { f.OtherSource.Id, section.Id }, integration.Delivery!.DependencyItemIds);
            Assert.Equal(integration.Planning!.DependencyItemIds, integration.Delivery.DependencyItemIds);
            Assert.Equal(2, f.Plans.Count);
            Assert.Equal(1, client.Calls);
            Assert.Equal(1, reads);
            Assert.Contains(draft, client.Input);
            if (compound)
                Assert.Contains(integration.Planning.Requirements, r => r.Contains("Update the cross-reference."));
            Assert.Equal(prepared[0].TaskIds, prepared.Last().TaskIds);
        }
    }

    [Theory, Trait("Category","AgentHarness")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_retained_or_overlapping_request_does_not_hide_independent_successors(bool retained)
    {
        var f = new Fixture();
        var root = f.Plans[0];
        var left = root.Corrections.Single() with { Id=new Guid(1,0,0,new byte[8]),
            Status="Assigned", FollowUpPlanId=Guid.NewGuid(), RemediationTaskIds=[Guid.NewGuid()] };
        var right = left with { Id=new Guid(2,0,0,new byte[8]), FindingIds=[Guid.NewGuid()],
            FollowUpPlanId=Guid.NewGuid(), RemediationTaskIds=[Guid.NewGuid()] };
        f.Plans[0] = root with { Corrections=[left, right, left with { Id=new Guid(3,0,0,new byte[8]) }] };
        foreach (var successor in new[] { left,right })
            f.Plans.Add(root with { Id=successor.FollowUpPlanId!.Value, Status="Active", Corrections=[] });
        var calls = new List<Guid>();
        await DeliveryCorrectionCoordinator.ReconcileAvailableAsync(f.Project,f.Context(),()=>throw new InvalidOperationException(),
            (preparation,_) => { calls.Add(preparation.CorrectionId); return Task.CompletedTask; },
            retained ? new HashSet<Guid> { left.Id } : new HashSet<Guid>(), default);
        Assert.Equal(retained ? new[] { right.Id } : new[] { left.Id, right.Id }, calls);
        Assert.Empty(f.Created);
    }

    private sealed class Fixture
    {
        public Guid Project=Guid.NewGuid(),Board=Guid.NewGuid(),Manager=Guid.NewGuid(),OriginalPlan=Guid.NewGuid(),OriginalSprint=Guid.NewGuid();
        public WorkItem Source;
        public WorkItem? OtherSource;
        public List<WorkDeliveryPlanResponse> Plans=[];
        public Dictionary<string,WorkItem> Created=[];
        public WorkSprint? Sprint;
        public int Starts;
        public bool LoseCreateResponse,DenyStart,Ambiguous;
        public bool LoseSelectionResponse, DenySelection;
        public List<string> Effects = [];
        public List<DecisionRecord> Decisions = [];
        public List<RecoverWorkDeliveryRequest> Recoveries = [];
        public bool DenyDecisions;
        public int WaitWrites;
        private readonly Guid otherSource=Guid.NewGuid();
        private readonly AgentTestRuntime runtime;
        public AgentTestRuntime Platform => runtime;
        private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
        public Fixture()
        {
            var story=Guid.NewGuid();var repo=Guid.NewGuid();var finding=Guid.NewGuid();var execution=Guid.NewGuid();
            WorkStageAssignment Assign(string key)=>new(key,"Human",key=="manager-review"?Manager:Guid.NewGuid());
            var prep=new WorkDeliveryTicketStep("source-preparation","completion",Assign("source-preparation"));
            var steps=new[]{new WorkDeliveryTicketStep("quality","quality",Assign("quality")),new("technical-review","review",Assign("technical-review")),new("manager-review","acceptance",Assign("manager-review"))};
            var planning=new WorkItemPlanningSpecification(["Implement the scaffold"],["Scaffold and technical compatibility evidence are correct"]);
            Source=JsonSerializer.Deserialize<WorkItem>("{}",Json)! with {Id=Guid.NewGuid(),Title="Static scaffold",Kind="Task",TypeKey="code-task",Status="Completed",
                ParentItemId=story,SprintId=OriginalSprint,Revision=1,PlanningRevision=1,Planning=planning,
                Delivery=new(repo,planning.Requirements,planning.AcceptanceCriteria){DeliveryKind="Code",DeliveryPlanId=OriginalPlan},
                StageAssignments=[Assign("development"),Assign("technical-review"),Assign("quality"),new("task-integration","PlatformAction",PlatformAction:"source-control.task.integrate.v1")]};
            OtherSource = Source with { Id = otherSource };
            var c=new WorkDeliveryCorrection(Guid.NewGuid(),execution,new string('a',64),Board,Manager,"Pending",1,[finding]);
            var scope=new WorkDeliveryScopeSnapshot("Story",story,Board,1,[Source.Id,otherSource],planning,[prep.Assignment]) {
                TicketWorkflow=new(Guid.NewGuid(),[prep]){Scope="Story",ScopeItemId=story,EvidenceItemIds=[Source.Id],PromoteOnCompletion=true} };
            var release=new WorkDeliveryScopeSnapshot("Release",null,Board,1,[],planning,steps.Select(s=>s.Assignment).ToArray()) {
                TicketWorkflow=new(Guid.NewGuid(),steps){Scope="Release",PromoteOnCompletion=true} };
            Plans.Add(new(OriginalPlan,Project,"Increment",Manager,"Active",1,1,[],[new(repo,"Story",story,"story","release"),new(repo,"Release",null,"release","integration")],
                [scope,release],[new(execution,"Release",null,Board,"Blocked","quality",1,new(new string('a',64),1,[new(repo,"release","integration","a","b","c")],[]),"Wrong sample",[],[])],DateTimeOffset.UtcNow,DateTimeOffset.UtcNow) {
                Corrections=[c],Findings=[new(finding,execution,c.CandidateDigest,"Explosive sample selects the tough brick","Open",[],null)] });
            var states=new Dictionary<string,AgentOperatingStateResponse>();
            runtime=new AgentTestRuntime()
                .RegisterCapability<AgentOperatingStateReadRequest,AgentOperatingStateReadResponse>(PlatformCapabilities.AgentOperatingStateRead,(r,_)=>Task.FromResult(new AgentOperatingStateReadResponse(states.GetValueOrDefault(r.StateKey))))
                .RegisterCapability<AgentOperatingStateWriteRequest,AgentOperatingStateResponse>(PlatformCapabilities.AgentOperatingStateWrite,(r,_)=> {
                    var now=DateTimeOffset.UtcNow;var value=new AgentOperatingStateResponse(Guid.NewGuid(),r.StateKey,r.SchemaId,r.SchemaVersion,r.Status,r.SourceRevisions,r.ConditionCodes,r.DecisionFingerprint,r.OpenCommitmentCorrelations,r.AttentionReviewId,r.Payload,1,now,now);
                    states[r.StateKey]=value;return Task.FromResult(value);
                })
                .RegisterCapability<ReadWorkDeliveryPlansRequest,IReadOnlyList<WorkDeliveryPlanResponse>>(WorkDeliveryCapabilities.Read,(r,_)=>Task.FromResult<IReadOnlyList<WorkDeliveryPlanResponse>>(Plans.Where(p=>r.PlanId is null||r.PlanId==p.Id).ToArray()))
                .RegisterCapability<JsonElement,JsonElement>(WorkItemCapabilities.Read,(r,_)=>{
                    if (r.TryGetProperty("itemId",out var id)) return Task.FromResult(JsonSerializer.SerializeToElement(id.GetGuid()==Source.Id?Source:id.GetGuid()==otherSource?OtherSource:Created.Values.Single(i=>i.Id==id.GetGuid()),Json));
                    return Task.FromResult(JsonSerializer.SerializeToElement(JsonSerializer.Deserialize<WorkBoardDetail>("{}",Json)! with {
                        Board=JsonSerializer.Deserialize<WorkBoardSummary>("{}",Json)! with {Id=Board,WorkstreamId=Project,ManagerOrganizationUserId=Manager},
                        Items=Ambiguous?[Source,OtherSource!]:[Source,..Created.Values] },Json));})
                .RegisterCapability<CreateWorkItemRequest,WorkItem>(WorkItemCapabilities.Create,(r,_)=>{
                    Assert.NotNull(Plans[0].Corrections[0].SourceItemId);
                    if (!Created.ContainsKey(r.IdempotencyKey)) Effects.Add("create");
                    if(!Created.TryGetValue(r.IdempotencyKey,out var item)) Created[r.IdempotencyKey]=item=Source with {Id=Guid.NewGuid(),Title=r.Title,Planning=r.Planning,
                        ParentItemId=r.ParentItemId,Delivery=null,StageAssignments=[],Status="Ready",SprintId=null,TypeKey=r.TypeKey};
                    if(LoseCreateResponse){LoseCreateResponse=false;throw new IOException("Persisted task, response lost");}
                    return Task.FromResult(item);})
                .RegisterCapability<ConfigureWorkDeliveryPlanRequest,WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Configure,(r,_)=>{
                    var result=Plans[0] with {Id=Guid.NewGuid(),Name=r.Name,Status="Draft",Corrections=[],Findings=[],Executions=[],Branches=r.Branches,
                        Scopes=r.TicketWorkflows.Select(w=>new WorkDeliveryScopeSnapshot(w.Scope,w.ScopeItemId,Board,1,w.EvidenceItemIds,
                            Created.Values.Single(i=>i.Id==w.TicketId).Planning!,w.Steps.Select(s=>s.Assignment).ToArray()){TicketWorkflow=w}).ToArray()};
                    Plans.Add(result);return Task.FromResult(result);})
                .RegisterCapability<FinalizeWorkItemDeliveryRequest,WorkItem>(WorkItemCapabilities.FinalizeDelivery,(r,_)=>{
                    var key=Created.Single(i=>i.Value.Id==r.ItemId).Key;return Task.FromResult(Created[key]=Created[key] with {Delivery=r.Delivery,StageAssignments=r.StageAssignments});})
                .RegisterCapability<CoordinateWorkDeliveryCorrectionRequest,WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Correct,(r,_)=>{
                    if (DenySelection && r.SourceItemId.HasValue) throw new PlatformCapabilityException(WorkDeliveryCapabilities.Correct, PlatformCapabilityErrorCode.Denied, "Current manager grant revoked");
                    var current=Plans[0].Corrections[0];Assert.Equal(current.Revision,r.ExpectedRevision);
                    if (r.SourceItemId.HasValue) Effects.Add(r.FollowUpPlanId.HasValue ? "bind" : "select");
                    if (!r.SourceItemId.HasValue && !r.FollowUpPlanId.HasValue && r.WaitingReason is not null) WaitWrites++;
                    Plans[0]=Plans[0] with {Revision=Plans[0].Revision+1,Status=r.FollowUpPlanId.HasValue?"Paused":Plans[0].Status,Corrections=[current with {
                        Revision=current.Revision+1,SourceItemId=r.SourceItemId??current.SourceItemId,SourceItemIds=r.SourceItemIds??current.SourceItemIds,FollowUpPlanId=r.FollowUpPlanId??current.FollowUpPlanId,
                        RemediationTaskIds=r.RemediationTaskIds??current.RemediationTaskIds,WaitingReason=r.WaitingReason,Status=r.FollowUpPlanId.HasValue?"Assigned":"NeedsPlanning"}]};
                    if (LoseSelectionResponse && r.SourceItemId.HasValue && !r.FollowUpPlanId.HasValue) { LoseSelectionResponse=false;throw new IOException("Persisted selection, response lost"); }
                    return Task.FromResult(Plans[0]);})
                .RegisterCapability<ControlWorkDeliveryPlanRequest,WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Control,(r,_)=>{
                    var index=Plans.FindIndex(p=>p.Id==r.PlanId);return Task.FromResult(Plans[index]=Plans[index] with {Status="Active"});})
                .RegisterCapability<WorkBoardReference,IReadOnlyList<WorkSprint>>(WorkSprintCapabilities.Read,(_,_)=>Task.FromResult<IReadOnlyList<WorkSprint>>(Sprint is null?[]:[Sprint]))
                .RegisterCapability<CreateWorkSprintRequest,WorkSprint>(WorkSprintCapabilities.Create,(r,_)=>Task.FromResult(Sprint??=new(Guid.NewGuid(),Board,r.Name,r.Goal!,"Planned",null,null,null,null,null,1,0,0,0,1)))
                .RegisterCapability<SetWorkItemSprintRequest,WorkItem>(WorkSprintCapabilities.ManageScope,(r,_)=>{var key=Created.Single(i=>i.Value.Id==r.ItemId).Key;return Task.FromResult(Created[key]=Created[key] with {SprintId=r.SprintId});})
                .RegisterCapability<StartWorkSprintExecutionRequest,WorkSprintPreflightResult>(WorkOrchestrationCapabilities.Preflight,(r,_)=>Task.FromResult(new WorkSprintPreflightResult(!DenyStart,Board,r.SprintId,null,DenyStart?[new("staffing","Engineer unavailable")]:[])))
                .RegisterCapability<ReadDecisionRequest,IReadOnlyList<DecisionRecord>>(PlatformCapabilities.DecisionRead,(_,_)=>DenyDecisions
                    ? throw new PlatformCapabilityException(PlatformCapabilities.DecisionRead,PlatformCapabilityErrorCode.Denied,"No decision grant")
                    : Task.FromResult<IReadOnlyList<DecisionRecord>>(Decisions.ToArray()))
                .RegisterCapability<DecisionRequest,DecisionRecord>(PlatformCapabilities.DecisionRequest,(r,_)=>{
                    var decision=new DecisionRecord(Guid.NewGuid(),r.WorkstreamId,r.TypeKey,r.Summary,r.AuthorityRuleKey,r.Options,r.RecommendedOptionId,
                        null,DecisionStatuses.Pending,null,r.Evidence,null,null,r.DueAt,1,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow,r.TypeData);
                    Decisions.Add(decision);return Task.FromResult(decision);})
                .RegisterCapability<RecoverWorkDeliveryRequest,WorkDeliveryPlanResponse>(WorkDeliveryCapabilities.Recover,(r,_)=>{
                    Recoveries.Add(r);return Task.FromResult(Plans[0]);})
                .RegisterCapability<StartWorkSprintExecutionRequest,WorkSprintExecutionResponse>(WorkOrchestrationCapabilities.Start,(r,_)=>{Starts++;Sprint=Sprint! with {Status="Active"};return Task.FromResult(JsonSerializer.Deserialize<WorkSprintExecutionResponse>("{}",Json)!);});
        }
        public void NoRunnablePackageCase(bool declaredNone)
        {
            var plan=Plans[0];
            var story=plan.Scopes.Single(x=>x.Scope=="Story");
            var release=plan.Scopes.Single(x=>x.Scope=="Release") with { ChildIds=[story.TicketWorkflow!.TicketId] };
            Plans[0]=plan with { Scopes=[story,release], Findings=[plan.Findings[0] with { Summary=DeliveryComputeTest.NoRunnablePackage }] };
            Source=Source with { Planning=Source.Planning! with { Verifications=declaredNone?[]:null } };
            OtherSource=OtherSource! with { Planning=OtherSource.Planning! with { Verifications=declaredNone?[]:null } };
        }
        public AgentRuntimeContext Context()=>runtime.CreateContext(identity:new(Manager.ToString(),"Producer",null,null,null,[],null,null,null));
        public string ChooseScene() => JsonSerializer.Serialize(new { disposition="Select", reason="The scene sample defect belongs to scaffold implementation; dependency-only work excludes scene code.",
            choices=new[] {new {findingId=Plans[0].Findings[0].Id,sourceItemId=Source.Id,
                scopeEvidence="Implement the placeholder scene and its sample mapping",findingEvidence=Plans[0].Findings[0].Summary}} });
    }
}
