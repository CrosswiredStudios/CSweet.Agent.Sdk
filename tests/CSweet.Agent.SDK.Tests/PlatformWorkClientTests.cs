using CSweet.Agent.SDK;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.Tests;

public sealed class PlatformWorkClientTests
{
    [Theory]
    [InlineData(PlatformCapabilityErrorCode.ValidationFailed, "JSON Schema validation failed: $.body is too long.", true)]
    [InlineData(PlatformCapabilityErrorCode.ValidationFailed, "JSON Schema validation failed: $.body is too long. The comment contains 10658 characters. The limit is 8192.", true)]
    [InlineData(PlatformCapabilityErrorCode.ValidationFailed, "JSON Schema validation failed: $.idempotencyKey is too long.", false)]
    [InlineData(PlatformCapabilityErrorCode.Denied, "Comment grant required.", false)]
    public async Task Comment_result_leaves_recovery_to_the_agent(PlatformCapabilityErrorCode code, string message, bool bodyTooLong)
    {
        var requests = new List<CommentOnWorkItemRequest>();
        var failure = new PlatformCapabilityException(WorkItemCapabilities.Comment, code, message, retryable: false);
        var runtime = new AgentTestRuntime().RegisterCapability<CommentOnWorkItemRequest, WorkItemComment>(
            WorkItemCapabilities.Comment, (request, _) =>
            {
                requests.Add(request);
                if (requests.Count == 1) throw failure;
                return Task.FromResult(new WorkItemComment(Guid.NewGuid(), request.ItemId, "Agent", Guid.NewGuid(),
                    "QA", request.Body, 1, DateTimeOffset.UtcNow, null));
            });
        var work = runtime.CreateContext().Platform.Work;
        var original = new CommentOnWorkItemRequest(Guid.NewGuid(), Guid.NewGuid(), new string('x', 10658), "same-comment");
        var rejected = await work.TryCommentAsync(original);
        Assert.False(rejected.Succeeded);
        Assert.Null(rejected.Comment);
        Assert.Same(failure, rejected.Error);
        Assert.Equal(bodyTooLong, rejected.BodyTooLong);
        Assert.Single(requests);
        var revised = original with { Body = "QA passed." };
        var accepted = await work.TryCommentAsync(revised);
        Assert.True(accepted.Succeeded);
        Assert.Null(accepted.Error);
        Assert.Equal(revised.Body, accepted.Comment!.Body);
        Assert.Equal(new[] { original, revised }, requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovalDecision_PreservesExactReviewIdentityAndOutcome(bool approved)
    {
        var request = new DecideWorkApprovalStageRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            approved, "Reviewed acceptance evidence.", "stable-review");
        var runtime = new AgentTestRuntime().RegisterCapability<DecideWorkApprovalStageRequest, WorkStageExecutionResponse>(
            WorkOrchestrationCapabilities.DecideApproval, (received, _) =>
            {
                Assert.Equal(request, received);
                return Task.FromResult(new WorkStageExecutionResponse(received.StageExecutionId,
                    "producer-review", "ManagerApproval", 0, "Completed", "BoardManager", Guid.NewGuid(),
                    null, null, 0, received.Approved ? "approved" : "rejected", received.Summary, null, null, DateTimeOffset.UtcNow));
            });
        var result = await runtime.CreateContext().Platform.Work.DecideApprovalStageAsync(request);
        Assert.Equal(request.StageExecutionId, result.Id);
        Assert.Equal(approved ? "approved" : "rejected", result.LastOutcomeCode);
        Assert.True(CapabilityCatalog.IsKnown(WorkOrchestrationCapabilities.DecideApproval));
    }

    [Fact]
    public async Task CreateItemAsync_PreservesAccountabilityAndExactAssignments()
    {
        CreateWorkItemRequest? captured = null;
        var itemId = Guid.NewGuid();
        var columnId = Guid.NewGuid();
        var runtime = new AgentTestRuntime()
            .RegisterCapability<CreateWorkItemRequest, WorkItem>(
                WorkItemCapabilities.Create,
                (request, _) =>
                {
                    captured = request;
                    return Task.FromResult(new WorkItem(
                        itemId, columnId, null, null, request.Kind,
                        request.Title, request.Description ?? "", "Ready",
                        request.Priority, null, 1024, 1, request.DueDate));
                });
        var context = runtime.CreateContext();
        var boardId = Guid.NewGuid();

        var ownerId = Guid.NewGuid();
        var installationId = Guid.NewGuid();
        var result = await context.Platform.Work.CreateItemAsync(new CreateWorkItemRequest(
            boardId, "Reconcile invoices", "Close the monthly books.", WorkItemKinds.Task,
            WorkPriorities.High, null, null, null, "task-1")
        {
            AccountableOrganizationUserId = ownerId,
            StageAssignments = [new("development", WorkOrchestrationPrincipalKinds.AgentInstallation,
                AgentInstallationId: installationId)]
        });

        Assert.Equal(itemId, result.Id);
        Assert.NotNull(captured);
        Assert.Equal(boardId, captured.BoardId);
        Assert.Equal(WorkItemKinds.Task, captured.Kind);
        Assert.Equal(WorkPriorities.High, captured.Priority);
        Assert.Equal("task-1", captured.IdempotencyKey);
        Assert.Equal(ownerId, captured.AccountableOrganizationUserId);
        Assert.Equal(installationId, Assert.Single(captured.StageAssignments).AgentInstallationId);
    }

    [Fact]
    public async Task CommentAsync_UsesNonTransitioningCapability()
    {
        CommentOnWorkItemRequest? captured = null;
        var boardId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var runtime = new AgentTestRuntime()
            .RegisterCapability<CommentOnWorkItemRequest, WorkItemComment>(
                WorkItemCapabilities.Comment,
                (request, _) =>
                {
                    captured = request;
                    return Task.FromResult(new WorkItemComment(
                        Guid.NewGuid(), request.ItemId, "Agent", Guid.NewGuid(), "Agent",
                        request.Body, 1, DateTimeOffset.UtcNow, null));
                });

        var result = await runtime.CreateContext().Platform.Work.CommentAsync(
            new CommentOnWorkItemRequest(boardId, itemId, "Progress", "comment-1"));

        Assert.Equal("Progress", result.Body);
        Assert.Equal(boardId, captured!.BoardId);
        Assert.Equal(itemId, captured.ItemId);
        Assert.Equal("comment-1", captured.IdempotencyKey);
    }

    [Fact]
    public async Task SupportReadsAndRetry_UseExactAuthoritativeContracts()
    {
        var boardId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var executionId = Guid.NewGuid();
        var stageId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var execution = new WorkSprintExecutionResponse(
            executionId, boardId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Running", 3,
            now, now, null, []);
        var runtime = new AgentTestRuntime()
            .RegisterCapability<ReadWorkItemCommentsRequest, WorkItemCommentPage>(
                WorkItemCapabilities.ReadComments,
                (_, _) => Task.FromResult(new WorkItemCommentPage([], 1, 100, false, 4)))
            .RegisterCapability<ReadWorkOrchestrationRequest, WorkSprintExecutionResponse?>(
                WorkOrchestrationCapabilities.Read, (_, _) => Task.FromResult<WorkSprintExecutionResponse?>(execution))
            .RegisterCapability<RetryWorkStageExecutionRequest, WorkStageExecutionResponse>(
                WorkOrchestrationCapabilities.Retry, (request, _) =>
                {
                    Assert.Equal(9, request.ExpectedAssignmentRevision);
                    return Task.FromResult(new WorkStageExecutionResponse(
                        stageId, "development", "AgentExecution", 0, "Pending",
                        "AgentInstallation", null, Guid.NewGuid(), null, 1, null, null, null, now, now)
                    { AssignmentRevision = 9, MaximumAttempts = 5 });
                });
        var work = runtime.CreateContext().Platform.Work;

        var comments = await work.ReadCommentsAsync(new ReadWorkItemCommentsRequest(boardId, itemId));
        var read = await work.ReadOrchestrationAsync(new ReadWorkOrchestrationRequest(boardId, SprintExecutionId: executionId));
        var retried = await work.RetryBlockedStageAsync(new RetryWorkStageExecutionRequest(
            boardId, executionId, stageId, "retry") { ExpectedAssignmentRevision = 9 });

        Assert.Equal(4, comments.SourceRevision);
        Assert.Equal(executionId, read!.Id);
        Assert.Equal(stageId, retried.Id);
    }

    [Fact]
    public void WorkCapabilities_AreCanonicalAndManifestEligible()
    {
        var capabilities = new[]
        {
            WorkBoardCapabilities.Read,
            WorkBoardCapabilities.Create,
            WorkBoardCapabilities.Configure,
            WorkBoardCapabilities.ConfigureColumns,
            WorkItemCapabilities.Read,
            WorkItemCapabilities.Create,
            WorkItemCapabilities.Comment,
            WorkItemCapabilities.Move,
            WorkSprintCapabilities.Read,
            WorkSprintCapabilities.ReadReports,
            WorkOrchestrationCapabilities.Start,
            WorkOrchestrationCapabilities.ReplanV1,
            WorkOrchestrationCapabilities.ConfigureSoftwareTemplate,
            SourceControlCapabilities.TeamRepositoryOptions,
            WorkOrchestrationCapabilities.Execute
        };

        Assert.All(capabilities, capability =>
            Assert.True(CapabilityCatalog.IsKnown(capability)));
        Assert.Equal("work.orchestration.replan.v1", WorkOrchestrationCapabilities.ReplanV1);
        Assert.False(CapabilityCatalog.IsKnown("work.orchestration.replan"));
        Assert.False(CapabilityCatalog.IsKnown(WorkItemCapabilities.Complete));
    }

    [Fact]
    public async Task BoardMutationMethods_UseTypedGrantGovernedCapabilities()
    {
        var boardId = Guid.NewGuid();
        var columnId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var runtime = new AgentTestRuntime()
            .RegisterCapability<ConfigureWorkBoardRequest, WorkBoardSummary>(
                WorkBoardCapabilities.Configure,
                (request, _) => Task.FromResult(new WorkBoardSummary(
                    request.BoardId, request.Name, request.Description ?? "", false, false,
                    request.ExpectedRevision + 1, [WorkBoardCapabilities.Configure])))
            .RegisterCapability<ConfigureWorkBoardColumnsRequest, WorkBoardDetail>(
                WorkBoardCapabilities.ConfigureColumns,
                (request, _) => Task.FromResult(new WorkBoardDetail(
                    new WorkBoardSummary(boardId, "Software", "", false, false, 2, []),
                    [new WorkBoardColumn(columnId, request.Columns[0].Name, "ToDo", 0, "Disabled", null)],
                    [])))
            .RegisterCapability<MoveWorkItemRequest, WorkItem>(
                WorkItemCapabilities.Move,
                (request, _) => Task.FromResult(new WorkItem(
                    request.ItemId, request.TargetColumnId, null, null, WorkItemKinds.Task,
                    "Ticket", "", WorkStatuses.Ready, WorkPriorities.Medium,
                    null, 1024, request.ExpectedRevision + 1, null)));
        var work = runtime.CreateContext().Platform.Work;

        var configured = await work.ConfigureBoardAsync(new ConfigureWorkBoardRequest(
            boardId, 1, "Web Games", "Product outcome board", "board-name-v1"));
        var board = await work.ConfigureBoardColumnsAsync(new ConfigureWorkBoardColumnsRequest(
            boardId, 1, [new(null, "Backlog", "ToDo", "Disabled")], "columns-v1"));
        var item = await work.MoveItemAsync(new MoveWorkItemRequest(
            boardId, itemId, columnId, 1, "ready-v1"));

        Assert.Equal("Web Games", configured.Name);
        Assert.Equal(2, configured.Revision);
        Assert.Equal("Backlog", Assert.Single(board.Columns).Name);
        Assert.Equal(columnId, item.ColumnId);
    }

    [Fact]
    public async Task CancelItemAsync_UsesTheDedicatedRecoverableTransition()
    {
        var boardId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        TransitionWorkItemRequest? captured = null;
        var runtime = new AgentTestRuntime()
            .RegisterCapability<TransitionWorkItemRequest, WorkItem>(
                WorkItemCapabilities.Cancel,
                (request, _) =>
                {
                    captured = request;
                    return Task.FromResult(new WorkItem(
                        request.ItemId, Guid.NewGuid(), null, null, WorkItemKinds.Epic,
                        "Superseded plan", "", WorkStatuses.Cancelled, WorkPriorities.High,
                        null, 1024, request.ExpectedRevision + 1, null));
                });

        var result = await runtime.CreateContext().Platform.Work.CancelItemAsync(
            new TransitionWorkItemRequest(boardId, itemId, 7, "supersede-plan"));

        Assert.Equal(WorkStatuses.Cancelled, result.Status);
        Assert.Equal(boardId, captured!.BoardId);
        Assert.Equal(itemId, captured.ItemId);
        Assert.Equal(7, captured.ExpectedRevision);
        Assert.Equal("supersede-plan", captured.IdempotencyKey);
    }
}
