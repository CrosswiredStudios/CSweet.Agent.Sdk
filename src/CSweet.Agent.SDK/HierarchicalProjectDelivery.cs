using System.Security.Cryptography;
using System.Text;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Manager-owned setup of a revision-pinned hierarchy, independent staffing and shared release branches.</summary>
public static class HierarchicalProjectDelivery
{
    /// <summary>The platform's limit on a delivery plan name (WorkDeliveryService.ConfigureTicketsAsync).</summary>
    internal const int MaxPlanNameLength = 160;

    /// <summary>A release waiting for independent verification may coexist with work in a
    /// different increment. This predicate never establishes acceptance or promotion.</summary>
    public static bool IsValidatingRelease(WorkDeliveryPlanResponse plan, Guid boardId)
    {
        if (plan.Status != "Active" || plan.Executions is not { Count: > 1 } ||
            plan.Scopes is not { Count: > 1 } || plan.Scopes.Any(s => s.BoardId != boardId ||
                s.TicketWorkflow?.ProjectCompletionSource != null) ||
            plan.Findings.Any(f => f.Status == "Open") || plan.Corrections.Any(c => c.Status != "Completed")) return false;
        var releases = plan.Executions.Where(e => e.Scope == WorkExecutionScopes.Release).ToArray();
        return releases is [{ Status: "WaitingForEvidence" or "Running", CurrentStageKey: "build-readiness" or "compute-test" or "quality",
                   Candidate: not null }] &&
            plan.Executions.All(e => e.BoardId == boardId && (e.Scope == WorkExecutionScopes.Release || e.Status == "Completed")) &&
            plan.Scopes.All(s => plan.Executions.Count(e => e.Scope == s.Scope && e.ItemId == s.ItemId) == 1);
    }

    // Only a terminal review of a fixed candidate can coexist with independently scoped additions.
    // Its failed evidence and original workflow remain pinned.
    public static bool HasUnboundReview(WorkDeliveryPlanResponse plan, Guid boardId) =>
        plan.Status == "Active" && plan.Scopes.Count > 0 &&
        plan.Scopes.All(s => s.BoardId == boardId && s.TicketWorkflow?.ProjectCompletionSource == null) &&
        plan.Executions.All(e => e.BoardId == boardId && (e.Scope == WorkExecutionScopes.Release || e.Status == "Completed")) &&
        plan.Executions.Where(e => e.Scope == WorkExecutionScopes.Release).ToArray() is [{ Status: "Blocked", Candidate: { } candidate } release] &&
        plan.Corrections.Where(c => c.Status != "Completed").ToArray() is [{ Status: "NeedsPlanning", SourceItemId: null,
            FollowUpPlanId: null, FindingIds.Count: > 0 } correction] && correction.ExecutionId == release.Id &&
        correction.BoardId == boardId && correction.OwnerOrganizationUserId == plan.ManagerOrganizationUserId &&
        correction.CandidateDigest == candidate.Digest && candidate.ScopeRevision == plan.ScopeRevision &&
        correction.SourceItemIds is not { Count: > 0 } && correction.RemediationTaskIds is not { Count: > 0 } &&
        correction.FindingIds.All(id => plan.Findings.Any(f => f.Id == id && f.ExecutionId == release.Id &&
            f.Status == "Open" && f.CandidateDigest == candidate.Digest));

    private static bool IndependentSelection(WorkDeliveryPlanResponse plan, IReadOnlyList<WorkItem> items,
        IReadOnlySet<Guid>? selectedEpics, IReadOnlySet<Guid>? selectedStories)
    {
        var targets = items.Where(x => selectedStories?.Contains(x.Id) ?? selectedEpics?.Contains(x.Id) == true).ToArray();
        if (targets.Length == 0) return false;
        var selected = targets.Select(t => t.Id).ToHashSet();
        foreach (var t in targets)
            if (t.ParentItemId.HasValue) selected.Add(t.ParentItemId.Value);
        if (plan.EpicItemIds.Any(selected.Contains)) return false;
        // Include descendants and their transitive input dependencies. Missing references
        // cannot establish independence. Never reuse an active release's workflow tickets.
        for (int depth = 0; depth < 2; depth++)
            selected.UnionWith(items.Where(i => i.ParentItemId is Guid parent && selected.Contains(parent)).Select(i => i.Id).ToArray());
        var byId = items.ToDictionary(i => i.Id);
        var queue = new Queue<Guid>(selected);
        while (queue.TryDequeue(out var id))
        {
            if (!byId.TryGetValue(id, out var item)) return false;
            foreach (var dep in item.Planning?.DependencyItemIds ?? [])
                if (selected.Add(dep)) queue.Enqueue(dep);
        }
        return !plan.EpicItemIds.Any(selected.Contains) && !plan.Scopes.Any(s =>
            s.ItemId is Guid id && selected.Contains(id) || s.ChildIds.Any(selected.Contains) ||
            s.TicketWorkflow is { } workflow && selected.Contains(workflow.TicketId));
    }

    /// <summary>
    /// Names an increment within the platform's limit. Agent-written epic titles can be long, and a
    /// name over the limit is rejected on every retry. The plan's epics are identified by
    /// EpicItemIds; the name is only for people, so it may be shortened.
    /// </summary>
    internal static string IncrementPlanName(IReadOnlyList<string> epicTitles)
    {
        const string prefix = "Increment: ";
        var titles = epicTitles.Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
        if (titles.Length == 0) return "Increment";
        var full = prefix + string.Join(", ", titles);
        if (full.Length <= MaxPlanNameLength) return full;
        var suffix = titles.Length > 1 ? $" (+{titles.Length - 1} more)" : "";
        var name = prefix + titles[0];
        var budget = MaxPlanNameLength - suffix.Length;
        if (name.Length > budget)
        {
            var cut = budget - 1;
            if (char.IsHighSurrogate(name[cut - 1])) cut--;
            name = name[..cut].TrimEnd() + "\u2026";
        }
        return name + suffix;
    }

    internal static WorkAssignmentRequirements BuildReadinessRequirements(string role) => new(role, [], [],
        role == "game-build-release-engineer" ? [WorkManagementCapabilityNames.ExecutionRun] :
            [WorkManagementCapabilityNames.ExecutionRun, DeliveryBuildReadiness.ExecutionCapability]);

    internal static string SelectBuildReadinessRole(AgentTeamContext roster) =>
        new[] { "game-build-release-engineer", "game-technical-director", "software-developer" }
            .FirstOrDefault(role => RoleTaxonomy.SelectAssignment(roster.Members, BuildReadinessRequirements(role)) is not null)
        ?? throw new DeliveryStaffingException("Build readiness needs an eligible Build Release Engineer, Technical Director, or Developer with canonical execution and build-readiness support. Exact candidate evidence is still required.");

    public static async Task<WorkDeliveryPlanResponse> PrepareAsync(Guid projectId, Guid boardId,
        Guid managerId, AgentTeamContext roster, Guid repositoryId, string defaultBranch,
        string profileDigest, bool software, AgentRuntimeContext context, CancellationToken ct, string? technicalRoleOverride = null)
    {
        try
        {
            return await PrepareCoreAsync(projectId, boardId, managerId, roster, repositoryId, defaultBranch,
                profileDigest, software, context, ct, technicalRoleOverride);
        }
        catch (PlatformCapabilityException error) when (DeliveryConflictReason(error) is not null)
        {
            throw new DeliveryStaffingException("Delivery planning needs attention: " + DeliveryConflictReason(error))
                { RejectedByPlatform = IsRequestRejection(error) };
        }
    }

    /// <summary>Prepare explicitly selected complete increments while retaining future board scope outside this delivery plan.</summary>
    public static async Task<WorkDeliveryPlanResponse> PrepareIncrementAsync(Guid projectId, Guid boardId,
        Guid managerId, AgentTeamContext roster, Guid repositoryId, string defaultBranch, string profileDigest,
        bool software, IReadOnlyCollection<Guid> epicItemIds, AgentRuntimeContext context, CancellationToken ct)
    {
        if (epicItemIds.Count == 0 || epicItemIds.Contains(Guid.Empty) || epicItemIds.Distinct().Count() != epicItemIds.Count)
            throw new ArgumentException("Select at least one distinct real increment epic.", nameof(epicItemIds));
        try
        {
            return await PrepareCoreAsync(projectId, boardId, managerId, roster, repositoryId, defaultBranch,
                profileDigest, software, context, ct, null, epicItemIds.ToHashSet());
        }
        catch (PlatformCapabilityException error) when (DeliveryConflictReason(error) is not null)
        {
            throw new DeliveryStaffingException("Increment delivery planning needs attention: " + DeliveryConflictReason(error))
                { RejectedByPlatform = IsRequestRejection(error) };
        }
    }

    /// <summary>Prepare a delivery plan for selected Stories. Sibling Stories and their parent roadmap Epics remain available for later increments.</summary>
    public static Task<WorkDeliveryPlanResponse> PrepareStoryIncrementAsync(Guid projectId, Guid boardId,
        Guid managerId, AgentTeamContext roster, Guid repositoryId, string defaultBranch, string profileDigest,
        bool software, IReadOnlyCollection<Guid> storyItemIds, AgentRuntimeContext context, CancellationToken ct,
        bool completeFullyDefinedEpics = false) =>
        PrepareStoryIncrementAsync(projectId, boardId, managerId, roster, repositoryId, defaultBranch, profileDigest,
            software, storyItemIds, context, ct, completeFullyDefinedEpics, usePlannedReview: false);

    public static async Task<WorkDeliveryPlanResponse> PrepareStoryIncrementAsync(Guid projectId, Guid boardId,
        Guid managerId, AgentTeamContext roster, Guid repositoryId, string defaultBranch, string profileDigest,
        bool software, IReadOnlyCollection<Guid> storyItemIds, AgentRuntimeContext context, CancellationToken ct,
        bool completeFullyDefinedEpics, bool usePlannedReview)
    {
        if (storyItemIds.Count == 0 || storyItemIds.Contains(Guid.Empty) || storyItemIds.Distinct().Count() != storyItemIds.Count)
            throw new ArgumentException("Select distinct board Story identities.", nameof(storyItemIds));
        try
        {
            return await PrepareCoreAsync(projectId, boardId, managerId, roster, repositoryId, defaultBranch,
                profileDigest, software, context, ct, null, selectedStories: storyItemIds.ToHashSet(), completeFullyDefinedEpics: completeFullyDefinedEpics, usePlannedReview: usePlannedReview);
        }
        catch (PlatformCapabilityException error) when (DeliveryConflictReason(error) is not null)
        {
            throw new DeliveryStaffingException("Story increment planning needs attention: " + DeliveryConflictReason(error))
                { RejectedByPlatform = IsRequestRejection(error) };
        }
    }

    /// <summary>
    /// A rejected plan configuration fails the same way on every retry. The platform marks only
    /// revision races as retryable; platforms that predate that flag report every conflict as
    /// non-retryable, so a race may be reported as a rejection there.
    /// </summary>
    internal static bool IsRequestRejection(PlatformCapabilityException error) =>
        error.Capability == WorkDeliveryCapabilities.Configure && error.Retryable != true;

    internal static string? DeliveryConflictReason(PlatformCapabilityException error)
    {
        if (error.Capability is not (WorkDeliveryCapabilities.Configure or WorkDeliveryCapabilities.Control or WorkManagementCapabilityNames.ItemFinalizeDelivery)) return null;
        var reason = error.Message;
        var conflict = error.Code == PlatformCapabilityErrorCode.Conflict;
        if (reason.TrimStart().StartsWith('{'))
        {
            try
            {
                using var envelope = System.Text.Json.JsonDocument.Parse(reason);
                conflict |= envelope.RootElement.TryGetProperty("code", out var code) && code.GetString() == "Conflict";
                if (envelope.RootElement.TryGetProperty("message", out var message) && message.ValueKind == System.Text.Json.JsonValueKind.String)
                    reason = message.GetString()!;
            }
            catch (System.Text.Json.JsonException) { }
        }
        return conflict ? reason[..Math.Min(reason.Length, 2000)] : null;
    }

    private static bool Same(object? left, object? right)
    {
        object? Stable(object? value) => value is IEnumerable<WorkStageAssignment> stages
            ? stages.OrderBy(stage => stage.StageKey, StringComparer.Ordinal).Select(stage => stage with { SelectionEvidence = stage.SelectionEvidence is { } evidence
                ? evidence with { SelectedAt = DateTimeOffset.UnixEpoch } : null }).ToArray() : value;
        return System.Text.Json.JsonSerializer.Serialize(Stable(left)) == System.Text.Json.JsonSerializer.Serialize(Stable(right));
    }

    private static async Task<WorkDeliveryPlanResponse> PrepareCoreAsync(Guid projectId, Guid boardId,
        Guid managerId, AgentTeamContext roster, Guid repositoryId, string defaultBranch,
        string profileDigest, bool software, AgentRuntimeContext context, CancellationToken ct, string? technicalRoleOverride,
        IReadOnlySet<Guid>? selectedEpics = null, IReadOnlySet<Guid>? selectedStories = null, bool completeFullyDefinedEpics = false, bool usePlannedReview = false)
    {
        if (profileDigest.Length != 64 || profileDigest.Any(x => !Uri.IsHexDigit(x)))
            profileDigest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(profileDigest)));
        var allPlans = await context.Platform.Work.ReadDeliveryPlansAsync(new(projectId), ct);
        var pending = allPlans.Where(x => x.Status is not ("Cancelled" or "Completed")).ToArray();
        bool CanSeparate(WorkDeliveryPlanResponse plan) => IsValidatingRelease(plan, boardId) ||
            selectedStories is { Count: > 0 } && HasUnboundReview(plan, boardId);
        WorkBoardDetail? selection = null;
        if ((selectedEpics != null || selectedStories != null) && pending.Any(CanSeparate))
            selection = await context.Platform.Work.ReadBoardAsync(boardId, ct);
        var existing = pending.Where(p => selection is null || p.ManagerOrganizationUserId != managerId ||
            !CanSeparate(p) || !IndependentSelection(p, selection.Items, selectedEpics, selectedStories)).ToArray();
        if (existing.Length > 1) throw new InvalidOperationException("Select the existing release explicitly; project setup cannot choose between multiple delivery plans.");
        if (selectedStories is not null && existing.SingleOrDefault() is { } pinned &&
            (pinned.ManagerOrganizationUserId != managerId || pinned.Scopes.Any(s => s.BoardId != boardId) || pinned.Branches.Any(b => b.RepositoryId != repositoryId) ||
            !selectedStories.SetEquals(pinned.Scopes.Where(s => s.Scope == WorkExecutionScopes.Story && s.ItemId.HasValue)
                .Select(s => s.ItemId!.Value))))
            throw new DeliveryStaffingException("The existing plan covers different Stories. Reconcile its pinned scope first.");
        if (existing.SingleOrDefault() is { Status: "Active" or "Paused" } active)
        {
            if (selectedEpics is not null && !selectedEpics.SetEquals(active.EpicItemIds))
                throw new DeliveryStaffingException("The active delivery plan covers a different increment; complete its independent acceptance before starting a successor.");
            return active;
        }
        var draft = existing.SingleOrDefault();
        if (draft is not null && (draft.ManagerOrganizationUserId != managerId || draft.Scopes.Any(x => x.BoardId != boardId) || draft.Branches.Any(x => x.RepositoryId != repositoryId)))
            throw new DeliveryStaffingException("The existing draft belongs to another manager or board; reconcile its scope explicitly.");
        var board = selection ?? await context.Platform.Work.ReadBoardAsync(boardId, ct);
        if (selectedStories is not null)
        {
            var requested = board.Items.Where(x => selectedStories.Contains(x.Id)).ToArray();
            if (requested.Length != selectedStories.Count || requested.Any(x => x.Kind != "Story" ||
                x.ExecutionMode != WorkItemExecutionModes.Container || x.ParentItemId is null || x.Status is "Completed" or "Done" or "Cancelled") ||
                allPlans.Where(x => x.Status == "Completed").SelectMany(x => x.Scopes)
                    .Any(s => s.Scope == WorkExecutionScopes.Story && s.ItemId is Guid id && selectedStories.Contains(id)))
                throw new InvalidOperationException("Each selected Story must be local, unfinished and outside completed plans.");
            selectedEpics = requested.Select(x => x.ParentItemId!.Value).ToHashSet();
        }
        if (selectedEpics is null && board.Items.Where(x => x.ExecutionMode == WorkItemExecutionModes.Executable && x.Status != "Cancelled")
            .All(x => x.Status is "Done" or "Completed") && allPlans.Where(x => x.Status == "Completed")
            .OrderByDescending(x => x.UpdatedAt).FirstOrDefault() is { } completed) return completed;
        var acceptedEpics = allPlans.Where(x => x.Status == "Completed").SelectMany(x => x.EpicItemIds).ToHashSet();
        if (selectedEpics is not null && selectedEpics.Any(id => (selectedStories is null && acceptedEpics.Contains(id)) || !board.Items.Any(x => x.Id == id && x.Kind == "Epic" &&
            x.ExecutionMode == WorkItemExecutionModes.Container && x.Status is not ("Done" or "Completed" or "Cancelled"))))
            throw new InvalidOperationException("Every selected increment must be a current board-local unfinished Epic.");
        if (selectedEpics is not null && draft is not null && !selectedEpics.SetEquals(draft.EpicItemIds))
            throw new DeliveryStaffingException("The existing draft covers a different increment; reconcile it explicitly rather than replacing scope.");
        var scopedEpics = existing.SingleOrDefault()?.EpicItemIds.ToHashSet() ?? selectedEpics?.ToHashSet() ?? board.Items
            .Where(x => x.Kind == "Epic" && x.ExecutionMode == WorkItemExecutionModes.Container &&
                x.Status is not ("Done" or "Completed" or "Cancelled") && !acceptedEpics.Contains(x.Id)).Select(x => x.Id).ToHashSet();
        var scopedStories = selectedStories?.ToHashSet() ?? board.Items.Where(x => x.Kind == "Story" && x.ParentItemId.HasValue && scopedEpics.Contains(x.ParentItemId.Value)).Select(x => x.Id).ToHashSet();
        if (selectedEpics is not null && selectedEpics.Any(epic => !board.Items.Any(story => story.ParentItemId == epic && scopedStories.Contains(story.Id))))
            throw new InvalidOperationException("Every selected increment needs at least one detailed Story.");
        if (selectedEpics is not null && scopedStories.Any(story => !board.Items.Any(x => x.ParentItemId == story &&
            x.ExecutionMode == WorkItemExecutionModes.Executable && x.Status != "Cancelled")))
            throw new InvalidOperationException("Detail every Story within the selected increment before configuring its delivery; future increments remain outside this plan.");
        var tasks = board.Items.Where(x => x.Status != "Cancelled" && x.ExecutionMode == WorkItemExecutionModes.Executable &&
            x.ParentItemId.HasValue && scopedStories.Contains(x.ParentItemId.Value)).ToArray();
        if (tasks.Length == 0) throw new InvalidOperationException("Plan at least one executable task within a story and epic before activating delivery.");
        foreach (var task in tasks)
        {
            if (WorkItemVerifications.VerificationGap(task.Planning) is string gap)
                throw new InvalidOperationException($"Review verification for {task.Title}. {gap}");
            var story = board.Items.SingleOrDefault(x => x.Id == task.ParentItemId && x.Kind == "Story" && x.ExecutionMode == WorkItemExecutionModes.Container);
            if (task.Planning is null || task.Planning.AcceptanceCriteria.Count == 0 || story is null ||
                !board.Items.Any(x => x.Id == story.ParentItemId && x.Kind == "Epic" && x.ExecutionMode == WorkItemExecutionModes.Container))
                throw new InvalidOperationException("Every project task needs accepted criteria and a board-local story and epic, including small fixes.");
        }
        // Parent criteria are recorded before plan scope pins child planning revisions.
        foreach (var parent in board.Items.Where(x => scopedStories.Contains(x.Id) || scopedEpics.Contains(x.Id)).OrderBy(x => x.Kind == "Story" ? 0 : 1))
        {
            if (parent.Planning?.AcceptanceCriteria.Count > 0) continue;
            board = await context.Platform.Work.ReadBoardAsync(boardId, ct);
            var children = board.Items.Where(x => x.ParentItemId == parent.Id && x.Status != "Cancelled").ToArray();
            if (children.Length == 0 || children.Any(x => x.Planning?.AcceptanceCriteria.Count is null or 0))
                throw new InvalidOperationException("Every scoped story and epic needs nonempty, agreed child work and acceptance criteria.");
            var planning = new WorkItemPlanningSpecification(children.SelectMany(x => x.Planning!.Requirements).Distinct().ToArray(),
                children.SelectMany(x => x.Planning!.AcceptanceCriteria).Distinct().ToArray());
            await context.Platform.Work.RevisePlanningAsync(new(boardId, parent.Id, parent.Title, parent.Description,
                parent.ParentItemId, planning, parent.Revision, parent.PlanningRevision, $"delivery-parent:{parent.Id:N}:{parent.PlanningRevision}"), ct);
        }
        board = await context.Platform.Work.ReadBoardAsync(boardId, ct);
        tasks = board.Items.Where(x => x.Status != "Cancelled" && x.ExecutionMode == WorkItemExecutionModes.Executable &&
            x.ParentItemId.HasValue && scopedStories.Contains(x.ParentItemId.Value)).ToArray();
        var selected = new Dictionary<Guid, (WorkStageAssignment Author, WorkStageAssignment Qa, WorkStageAssignment? Technical, bool Code, bool QaEvidence)>();
        var qaRole = software ? "software-qa" : "game-quality-assurance";
        var technicalRole = technicalRoleOverride ?? (software ? "software-architect" : "game-technical-director");
        foreach (var task in tasks)
        {
            var authorKey = software ? "development" : "specialist-execution";
            var recommendation = task.Planning!.DelegationRecommendations.FirstOrDefault(x => x.StageKey == authorKey);
            var prior = task.StageAssignments.FirstOrDefault(x => x.StageKey == authorKey);
            var authorRole = recommendation?.RequiredRoleKey ?? prior?.Requirements?.RequiredRoleKey ??
                (software ? "software-developer" : "game-engineer");
            var authorRequirements = recommendation is null ? prior?.Requirements : new WorkAssignmentRequirements(authorRole,
                recommendation.RequiredSpecializationKeys, recommendation.PreferredSpecializationKeys, recommendation.RequiredCapabilityKeys);
            var author = Select(authorKey, authorRole, [], prior?.AgentInstallationId, requestedRequirements: authorRequirements);
            var code = PlannedDeliveryReview.DeliversCode(task, authorRole);
            var qaEvidence = DeliveryReviewIndependence.IsQaEvidenceArtifact(task.Delivery?.DeliveryKind ?? task.Planning.DeliveryKind, authorRole);
            // QA owns test plans/reports; the board manager checks their evidence. This is
            // distinct from independent QA of the implementation under test.
            var managerReview = usePlannedReview && !PlannedDeliveryReview.NeedsSpecialist(task, authorRole) &&
                author.OrganizationUserId != managerId;
            var qa = qaEvidence || managerReview
                ? Select("quality", "manager", [author.OrganizationUserId!.Value], requiredEmployee: managerId, subject: task.Title)
                : Select("quality", qaRole, [author.OrganizationUserId!.Value], subject: task.Title);
            var technical = code ? Select("technical-review", technicalRole, [author.OrganizationUserId!.Value]) : null;
            selected.Add(task.Id, (author, qa, technical, code, qaEvidence));
        }
        var productAuthors = selected.Values.Where(x => !x.QaEvidence).Select(x => x.Author.OrganizationUserId!.Value).Distinct().ToArray();
        var codeAuthors = selected.Values.Where(x => x.Code).Select(x => x.Author.OrganizationUserId!.Value).Distinct().ToArray();
        var scopes = new List<WorkDeliveryScopeAssignment>();
        var branches = new List<WorkDeliveryBranchBinding>();
        var releaseScopeKey = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(selectedStories is null ? string.Join("|", scopedEpics.Order()) : "stories:" + string.Join("|", selectedStories.Order()))))[..16];
        var releaseBranch = $"csweet/release/{projectId:N}/{releaseScopeKey}";
        foreach (var story in board.Items.Where(x => scopedStories.Contains(x.Id)))
        {
            var childIds = tasks.Where(x => x.ParentItemId == story.Id).Select(x => x.Id).ToArray();
            scopes.Add(new(WorkExecutionScopes.Story, story.Id, boardId,
                [ManagerAssignment("source-preparation")]));
            if (childIds.Any(id => selected[id].Code)) branches.Add(new(repositoryId, WorkExecutionScopes.Story, story.Id,
                $"csweet/story/{story.Id:N}", releaseBranch));
        }
        var epics = board.Items.Where(x => scopedEpics.Contains(x.Id)).ToArray();
        foreach (var epic in epics) scopes.Add(new(WorkExecutionScopes.Epic, epic.Id, boardId,
            [ManagerAssignment("collect-evidence")]));
        var computeReviewer = RoleTaxonomy.SelectAssignment(roster.Members,
            new WorkAssignmentRequirements("game-technical-director", [], [],
                [WorkManagementCapabilityNames.ExecutionRun, DeliveryComputeTest.ExecutionCapability]))?.Teammate;
        var retainedRelease = draft?.Branches.SingleOrDefault(x => x.Scope == WorkExecutionScopes.Release);
        var useComputeTest = !software && branches.Count > 0 && (retainedRelease is not null
            ? retainedRelease.ReadinessMode == "compute-test" : computeReviewer is not null);
        var managerReviewsDocuments = usePlannedReview && selected.Values.All(s => s.Qa.OrganizationUserId == managerId) &&
            !productAuthors.Contains(managerId);
        var releaseStages = new List<WorkStageAssignment> {
            managerReviewsDocuments ? Select("quality", "manager", productAuthors, requiredEmployee: managerId)
                : Select("quality", qaRole, productAuthors)
        };
        if (!managerReviewsDocuments || tasks.Any(t => t.Planning!.DelegationRecommendations.Any(d => d.StageKey == "technical-review")))
            releaseStages.Add(Select("technical-review", technicalRole, codeAuthors));
        if (!software && branches.Count > 0)
        {
            // Certified builds are mechanical evidence, not independent product review.
            // Prefer the release specialist; updated technical/development agents can own this gate too.
            var role = useComputeTest ? "game-technical-director" : SelectBuildReadinessRole(roster);
            releaseStages.Add(Select("build-readiness", role, [], additionalCapabilities:
                useComputeTest ? [DeliveryComputeTest.ExecutionCapability] : role == "game-build-release-engineer" ? [] : [DeliveryBuildReadiness.ExecutionCapability]));
        }
        // Technical compatibility/package evidence must exist before QA is asked to assess it.
        releaseStages = releaseStages.OrderBy(s => s.StageKey == "build-readiness" ? 0 : s.StageKey == "technical-review" ? 1 : 2).ToList();
        releaseStages.Add(ManagerAssignment("manager-review"));
        scopes.Add(new(WorkExecutionScopes.Release, null, boardId, releaseStages));
        if (branches.Count > 0)
        {
            if (repositoryId == Guid.Empty || string.IsNullOrWhiteSpace(defaultBranch)) throw new InvalidOperationException("Code delivery needs an authorized repository and default branch.");
            WorkDeliveryBuildSpecification? build = retainedRelease?.Build;
            // Only retained, explicit legacy bindings need a certified provider. New builds
            // use the team's declaration, independently from compute-only review.
            var readiness = useComputeTest ? "compute-test" : build != null || software ? "certified-build" : "repository-build";
            // Accepted increments accumulate on a project integration branch. Product release
            // remains a separate plan with its own exact-candidate reviews and default target.
            var targetBranch = selectedEpics is null ? defaultBranch : $"csweet/integration/{projectId:N}";
            branches.Add(new(repositoryId, WorkExecutionScopes.Release, null, releaseBranch, targetBranch) {
                TargetBaseBranch = selectedEpics is null ? null : defaultBranch,
                Build = build, ReadinessMode = readiness });
        }
        // Retain explicitly selected branch/build topology when refreshing a draft.
        if (draft is not null)
            branches = branches.Select(branch => draft.Branches.SingleOrDefault(x => x.Scope == branch.Scope &&
                x.ItemId == branch.ItemId && x.RepositoryId == branch.RepositoryId) ?? branch).ToList();
        // Workflow evidence uses the children supplied here. Keep sibling Stories out of every
        // preparation, acceptance and dependency declaration for an explicitly selected increment.
        var workflowItems = selectedStories is null ? board.Items : board.Items.Where(item =>
            item.ParentItemId is not Guid parent || !scopedEpics.Contains(parent) || selectedStories.Contains(item.Id)).ToArray();
        var storyPlanning = selectedStories is null ? null : new WorkItemPlanningSpecification(
            board.Items.Where(i => selectedStories.Contains(i.Id)).SelectMany(i => i.Planning!.Requirements).Distinct().ToArray(),
            board.Items.Where(i => selectedStories.Contains(i.Id)).SelectMany(i => i.Planning!.AcceptanceCriteria).Distinct().ToArray())
        {
            Constraints = board.Items.Where(i => selectedStories.Contains(i.Id)).SelectMany(i => i.Planning!.Constraints ?? []).Distinct().ToArray()
        };
        var completionContainers = selectedStories?.ToHashSet();
        if (completionContainers is not null && completeFullyDefinedEpics)
        {
            var acceptedStories = allPlans.Where(p => p.Status == "Completed").SelectMany(p => p.Scopes)
                .Where(s => s.Scope == WorkExecutionScopes.Story && s.ItemId.HasValue).Select(s => s.ItemId!.Value).ToHashSet();
            foreach (var epic in epics.Where(e => board.Items.Where(i => i.ParentItemId == e.Id && i.Status != "Cancelled")
                         .All(i => i.Kind == "Story" && (selectedStories!.Contains(i.Id) || acceptedStories.Contains(i.Id)))))
                completionContainers.Add(epic.Id);
        }
        var scopeChanged = draft is not null && draft.Scopes.Any(scope =>
            scope.ItemId is { } itemId && board.Items.SingleOrDefault(x => x.Id == itemId)?.PlanningRevision != scope.PlanningRevision ||
            scope.ChildPlanningRevisions.Any(child => board.Items.SingleOrDefault(x => x.Id == child.Key)?.PlanningRevision != child.Value) ||
            !scope.ChildIds.Select(id => draft.Scopes.SingleOrDefault(s => s.TicketWorkflow?.TicketId == id)?.ItemId ?? id).Order().SequenceEqual((scope.Scope == WorkExecutionScopes.Release ? epics.Select(x => x.Id) :
                workflowItems.Where(x => x.ParentItemId == scope.ItemId).Select(x => x.Id)).Order()));
        var assignmentsChanged = draft is not null && scopes.Any(scope => !draft.Scopes.Any(x =>
            x.Scope == scope.Scope && x.ItemId == scope.ItemId && Same(x.Stages, scope.Stages)));
        var plan = draft is not null && !scopeChanged && !assignmentsChanged ? draft : await TicketWorkflowPlanning.ConfigureAsync(new(projectId,
            draft?.Name ?? (selectedEpics is null ? "Initial release" : IncrementPlanName(epics.Select(x => x.Title).ToArray())), managerId,
            epics.Select(x => x.Id).ToArray(), branches, scopes, $"delivery-plan:{projectId:N}:{releaseScopeKey}:{profileDigest}:{draft?.Revision ?? 0}:{roster.Revision}")
            {
                PlanId = draft?.Id, ExpectedRevision = draft?.Revision ?? 0,
                ReleasePlanning = draft?.Scopes.SingleOrDefault(x => x.Scope == WorkExecutionScopes.Release)?.Planning ?? storyPlanning,
                TaskAssignments = tasks.Select(task => new WorkDeliveryTaskAssignment(task.Id,
                    new[] { selected[task.Id].Author, selected[task.Id].Qa })).ToArray()
            }, workflowItems, context, ct, completionContainers);
        foreach (var task in tasks)
        {
            var assignment = selected[task.Id];
            var stages = new List<WorkStageAssignment> { assignment.Author, assignment.Qa };
            if (assignment.Technical is not null)
            {
                stages.Add(assignment.Technical);
                stages.Add(new("task-integration", "PlatformAction", PlatformAction: "source-control.task.integrate.v1"));
            }
            var planning = task.Planning!;
            var delivery = new WorkItemDeliverySpecification(assignment.Code ? repositoryId : Guid.Empty,
                planning.Requirements, planning.AcceptanceCriteria, planning.Constraints)
            {
                DeliveryPlanId = plan.Id, DeliveryKind = assignment.Code ? "Code" : "Artifact",
                BaseBranch = assignment.Code ? plan.Branches.Single(x => x.Scope == WorkExecutionScopes.Story && x.ItemId == task.ParentItemId && x.RepositoryId == repositoryId).SourceBranch : "",
                DependencyItemIds = planning.DependencyItemIds
            };
            var current = await context.Platform.Work.ReadItemAsync(new(boardId, task.Id), ct);
            if (Same(current.Delivery, delivery) && Same(current.StageAssignments, stages)) continue;
            await context.Platform.Work.FinalizeItemDeliveryAsync(new(boardId, task.Id, delivery,
                assignment.Author.OrganizationUserId!.Value, stages, current.Revision,
                $"delivery-task:{plan.Id:N}:{task.Id:N}:{task.PlanningRevision}:{roster.Revision}:{current.Revision}"), ct);
        }
        plan = (await context.Platform.Work.ReadDeliveryPlansAsync(new(projectId, plan.Id), ct)).Single();
        return await context.Platform.Work.ControlDeliveryPlanAsync(new(plan.Id, plan.Revision, "activate", $"delivery-activate:{plan.Id:N}:{plan.Revision}"), ct);

        WorkStageAssignment ManagerAssignment(string key)
        {
            var member = roster.Members.FirstOrDefault(m=>m.EmployeeId==managerId.ToString());
            if(member?.EmployeeType=="Human") return new(key,"Human",managerId);
            if(member?.AgentInstallationId is {} installation) return new(key,"AgentInstallation",managerId,installation);
            if(context.Identity?.EmployeeId==managerId.ToString() && Guid.TryParse(context.InstallationId,out var self))
                return new(key,"AgentInstallation",managerId,self);
            throw new DeliveryStaffingException("Read the exact manager identity before declaring its workflow assignment.");
        }

        WorkStageAssignment Select(string stage, string role, IReadOnlyList<Guid> excluded, Guid? preferred = null, Guid? requiredEmployee = null, string? subject = null, IReadOnlyList<string>? additionalCapabilities = null, WorkAssignmentRequirements? requestedRequirements = null)
        {
            var requirements = new WorkAssignmentRequirements(role, requestedRequirements?.RequiredSpecializationKeys ?? [],
                requestedRequirements?.PreferredSpecializationKeys ?? [],
                [.. (requestedRequirements?.RequiredCapabilityKeys ?? []).Concat([WorkManagementCapabilityNames.ExecutionRun])
                    .Concat(additionalCapabilities ?? []).Distinct(StringComparer.Ordinal)]);
            var eligible = roster.Members.Where(x => Guid.TryParse(x.EmployeeId, out var employee) && !excluded.Contains(employee) && (!requiredEmployee.HasValue || employee == requiredEmployee)).ToArray();
            var candidate = preferred.HasValue ? RoleTaxonomy.SelectAssignment(eligible.Where(x => x.AgentInstallationId == preferred), requirements)?.Teammate : null;
            candidate ??= RoleTaxonomy.SelectAssignment(eligible, requirements)?.Teammate
                ?? throw new DeliveryStaffingException($"Staffing needs attention for {subject ?? stage}: assign an eligible {role} with canonical execution to {stage}, independent of the deliverable author. Required review cannot be skipped.");
            var matched = requirements.RequiredSpecializationKeys.Concat(requirements.PreferredSpecializationKeys
                .Where(x => candidate.SpecializationKeys.Contains(x, StringComparer.Ordinal))).Distinct().Order(StringComparer.Ordinal).ToArray();
            var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{projectId:N}|{stage}|{role}|{candidate.AgentInstallationId}|{roster.Revision}|{profileDigest}|{System.Text.Json.JsonSerializer.Serialize(requirements)}")));
            var retained = tasks.SelectMany(x => x.StageAssignments).Concat(draft?.Scopes.SelectMany(x => x.Stages) ?? [])
                .FirstOrDefault(x => x.StageKey == stage && x.AgentInstallationId == candidate.AgentInstallationId &&
                    x.OrganizationUserId == Guid.Parse(candidate.EmployeeId) && Same(x.Requirements, requirements) &&
                    x.SelectionEvidence?.DecisionFingerprint == fingerprint);
            if (retained is not null) return retained;
            return new(stage, "AgentInstallation", Guid.Parse(candidate.EmployeeId), candidate.AgentInstallationId)
            {
                Requirements = requirements,
                SelectionEvidence = new(candidate.AgentInstallationId!.Value, roster.Revision, profileDigest, matched, fingerprint, DateTimeOffset.UtcNow)
            };
        }
    }
}
