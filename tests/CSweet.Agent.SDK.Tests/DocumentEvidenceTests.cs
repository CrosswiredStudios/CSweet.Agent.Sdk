using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK.Tests;

public sealed class DocumentEvidenceTests
{
    [Theory, Trait("Category", "AgentHarness")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Document_author_reads_leased_baseline_and_rejects_a_different_snapshot(bool wrongCommit)
    {
        var json = JsonSerializerOptions.Web;
        const string snapshot = "053567b0e33383f7b4938c62ab4a725f806fd1a3";
        const string evidence = "chromium-canvas-startup-primitives passed 20/20";
        const string source = """{"scripts":{"build":"vite build"}}""";
        var repository = Guid.NewGuid();
        var candidate = new WorkDeliveryCandidate("pinned", 1, [new(repository, "csweet/story/1", "csweet/story/1", snapshot, snapshot, snapshot)], []);
        var assignment = JsonSerializer.Deserialize<WorkExecutionAssignment>("{}")! with
        {
            Scope = WorkExecutionScopes.Task, SprintId = Guid.NewGuid(), SprintExecutionId = Guid.NewGuid(), PolicyRevisionId = Guid.NewGuid(),
            ItemId = Guid.NewGuid(), StageExecutionId = Guid.NewGuid(), AttemptId = Guid.NewGuid(),
            DeliveryPlanId = Guid.NewGuid(), ExecutionId = Guid.NewGuid(), Candidate = candidate, PriorOutcomes = [],
            Item = JsonSerializer.SerializeToElement(new { description = "Inspect the SHA-linked browser baseline." }, json),
            Input = JsonSerializer.SerializeToElement(new { }, json),
            Evidence = [new("dependency-code.v1", "VG6595B78E3B-8", evidence), new("manager-direction", "Authorized retry direction", "Task 0 refers to task 1.")]
        };
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(archive.CreateEntry("package.json").Open()))
            writer.Write(source);
        var bytes = buffer.ToArray();
        var calls = 0;
        var runtime = new AgentTestRuntime().RegisterCapability<ReadWorkDeliveryEvidenceRequest, WorkDeliveryEvidenceResponse>(
            WorkDeliveryCapabilities.Evidence, (request, _) =>
            {
                Assert.Equal(assignment.DeliveryPlanId, request.PlanId);
                Assert.Equal(assignment.ExecutionId, request.ExecutionId);
                Assert.Equal(repository, request.RepositoryId);
                return Task.FromResult(new WorkDeliveryEvidenceResponse(candidate, [], bytes,
                    Convert.ToHexStringLower(SHA256.HashData(bytes)), wrongCommit ? new string('f', 40) : snapshot));
            });
        _ = new OperatingStateFixture(runtime);
        runtime.RegisterCapability<JsonElement, object>(PlatformCapabilities.LlmChatStream, (request, _) =>
        {
            if (calls++ == 0)
            {
                Assert.Contains("Inspect the SHA-linked browser baseline.", request.GetRawText());
                Assert.Contains(evidence, request.GetRawText());
                Assert.Contains("Task 0 refers to task 1.", request.GetRawText());
                return Task.FromResult<object>(new { contents = new[] { new { kind = "function_call", callId = "read-package",
                    name = "read_assigned_source", arguments = new { repositoryIndex = 0, path = "package.json", offset = 0 } } } });
            }
            var toolResult = request.GetProperty("messages").EnumerateArray()
                .SelectMany(m => m.GetProperty("contents").EnumerateArray()).Last(c => c.GetProperty("kind").GetString() == "function_result");
            if (wrongCommit)
            {
                Assert.Contains("did not match", toolResult.ToString());
                Assert.DoesNotContain("vite build", toolResult.ToString());
            }
            else
            {
                Assert.Contains("vite build", toolResult.ToString());
                Assert.Contains(snapshot, toolResult.ToString());
            }
            return Task.FromResult<object>(new { text = "Recorded the evidence available for the pinned baseline." });
        });
        var host = new AgentTestHost(new EvidenceAuthor(), runtime);
        var result = await host.ExecuteCapabilityAsync(WorkManagementCapabilityNames.ExecutionRun, assignment);
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(2, calls);
        Assert.Single(runtime.Calls, c => c.Capability == WorkDeliveryCapabilities.Evidence);
    }

    [Theory, Trait("Category", "AgentHarness")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Work_input_document_author_replays_the_same_request_after_restart(bool wait)
    {
        var assignment = JsonSerializer.Deserialize<WorkExecutionAssignment>("{}")! with
        {
            Scope = WorkExecutionScopes.Task, SprintId = Guid.NewGuid(), SprintExecutionId = Guid.NewGuid(), PolicyRevisionId = Guid.NewGuid(), StageKey = "development",
            BoardId = Guid.NewGuid(), ItemId = Guid.NewGuid(), StageExecutionId = Guid.NewGuid(), AttemptId = Guid.NewGuid(),
            PriorOutcomes = [], Item = JsonSerializer.SerializeToElement(new {}), Input = JsonSerializer.SerializeToElement(new {}),
            Evidence = []
        };
        var source = JsonSerializer.Deserialize<WorkItem>("{}")! with { Id = Guid.NewGuid(), Title = "Customer brief",
            SprintId = assignment.SprintId, ExecutionMode = WorkItemExecutionModes.Executable, Status = "Pending" };
        var runtime = new AgentTestRuntime().RegisterCapability<JsonElement, JsonElement>(WorkItemCapabilities.Read, (_, _) => Task.FromResult(
            JsonSerializer.SerializeToElement(JsonSerializer.Deserialize<WorkBoardDetail>("{}")! with { Items = [
                source with { Id = assignment.ItemId.Value }, source with { Id = Guid.NewGuid(), SprintId = Guid.NewGuid() }, source
            ] }, JsonSerializerOptions.Web)));
        _ = new OperatingStateFixture(runtime);
        var calls = 0;
        const string need = "Which market should the brief cover?";
        runtime.RegisterCapability<JsonElement, object>(PlatformCapabilities.LlmChatStream, (request, _) =>
        {
            object Call(string name, object arguments) => new { contents = new[] { new { kind = "function_call", callId = $"invoke-{calls}", name, arguments } } };
            calls++;
            if (calls == 1)
            {
                // A live author chose the ambiguous older escalation instead of the resumable question.
                Assert.DoesNotContain("request_work_resolution", request.GetProperty("tools").GetRawText());
                Assert.Contains("request_work_input", request.GetProperty("tools").GetRawText());
            }
            if (calls == 1 && wait) return Task.FromResult(Call("find_work_inputs", new {}));
            if (calls == 2 && wait)
            {
                Assert.Contains("Customer brief", request.ToString());
                return Task.FromResult(Call("wait_for_work_input", new { choice = 1, need }));
            }
            if (calls == 1) return Task.FromResult(Call("request_work_input", new { question = need }));
            return Task.FromResult<object>(new { text = "Waiting" });
        });
        for (var delivery = 0; delivery < 2; delivery++)
        {
            var host = new AgentTestHost(new EvidenceAuthor(), runtime);
            var result = await host.ExecuteCapabilityAsync(WorkManagementCapabilityNames.ExecutionRun, assignment);
            Assert.True(result.Succeeded, result.Error);
            var outcome = result.Value!.Value.Deserialize<WorkExecutionOutcomeV1>(JsonSerializerOptions.Web)!;
            Assert.Equal(assignment.AttemptId, outcome.AttemptId);
            Assert.Equal(new WorkInputRequest(wait ? source.Id : null, wait, need), outcome.Output.Deserialize<WorkInputRequest>(JsonSerializerOptions.Web));
        }
        Assert.Equal(wait ? 3 : 2, calls);
    }

    private sealed class EvidenceAuthor : CSweetAgentBase
    {
        public override string AgentId => "com.example.evidence-author";
        public override string Version => "1.0.0";

        protected override async Task<AgentWorkResult> ExecuteCapabilityCoreAsync(AgentCapabilityRequest request,
            AgentRuntimeContext context, CancellationToken ct)
        {
            var assignment = DeserializePayload<WorkExecutionAssignment>(request.Arguments)!;
            using var client = context.CreateChatClient(new AgentLlmSelection(Guid.NewGuid(), "fixture"));
            var draft = await DocumentWork.AuthorAsync(assignment, new([], [], []), [], context, client,
                "Compare the dependency's published evidence to the assigned source file.", null, ct);
            return draft.PendingInput?.Yield(assignment) ?? AgentWorkResult.Success(draft);
        }
    }

    [Theory]
    [InlineData("Accepted", false)] [InlineData("Draft", false)] [InlineData("Accepted", true)]
    public async Task EvidenceRequiresTheExactAcceptedContentRatherThanAnIdentityLabel(string status, bool tampered)
    {
        var text = "Approved workflow requirement with exact source content.";
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var artifact = Guid.NewGuid(); var revision = Guid.NewGuid(); var package = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var runtime = new AgentTestRuntime().RegisterCapability<JsonElement, ArtifactDocument>(PlatformCapabilities.ArtifactRead,
            (_, _) => Task.FromResult(new ArtifactDocument(artifact, "Scope", "generic.scope.v1", status, revision, revision, revision, null, null,
                [new(revision, 1, null, tampered ? text + " altered" : text, sha, status, now, now, now)])));
        var members = new[] { new ArtifactPackageMemberDigest(artifact, revision, "Scope", sha) };
        var planning = new WorkItemPlanningSpecification([], [], []) { ArtifactPackageDigest = new(package, 1,
            ArtifactPackageDigestCalculator.Calculate(package, 1, members), now, members) };
        if (status != "Accepted" || tampered)
            await Assert.ThrowsAsync<InvalidOperationException>(() => DocumentEvidence.ReadAsync(planning, runtime.CreateContext(), default));
        else Assert.Equal(text, Assert.Single(await DocumentEvidence.ReadAsync(planning, runtime.CreateContext(), default)).Content);
    }

    [Fact]
    public void Rework_receives_each_objection_once_without_a_conflicting_positive_assessment()
    {
        var rows=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"Fixtures","refinement-conflicting-feedback.json")));
        var history=rows.EnumerateArray().Select(r => new WorkExecutionOutcomeV1(Guid.NewGuid(),Guid.NewGuid(),
            WorkExecutionDispositions.Completed,"changes_requested",r.GetProperty("summary").GetString()!,
            r.GetProperty("output"),[],r.GetProperty("diagnostics").Deserialize<string[]>()!)).ToArray();
        var target=history[0].Output.GetProperty("artifactId").GetGuid();
        var repair=JsonSerializer.SerializeToElement(DocumentEvidence.ReviewFeedback(history,target),JsonSerializerOptions.Web);
        Assert.False(repair.TryGetProperty("summary",out _));
        var output=repair.GetProperty("output");
        Assert.False(output.TryGetProperty("criteria",out _));
        Assert.Equal(history[^1].Output.GetProperty("findings")[0].GetString(),Assert.Single(output.GetProperty("findings").EnumerateArray()).GetString());
        Assert.Equal(2,repair.GetProperty("priorObjections").GetArrayLength());
        Assert.True(history[0].Output.GetProperty("criteria")[0].GetProperty("satisfied").GetBoolean());
    }

    [Fact]
    public void A_later_objection_does_not_erase_earlier_findings_on_the_same_document()
    {
        var rows = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "refinement-review-reversal.json"))).GetProperty("feedback");
        var outcomes = rows.EnumerateArray().Select(r => new WorkExecutionOutcomeV1(Guid.NewGuid(), Guid.NewGuid(),
            WorkExecutionDispositions.Completed, "changes_requested", r.GetProperty("summary").GetString()!,
            r.GetProperty("output"), [], r.GetProperty("diagnostics").Deserialize<string[]>()!)).ToArray();
        var other = outcomes[0] with { Output = JsonSerializer.SerializeToElement(new {
            artifactId = Guid.NewGuid(), findings = new[] { "Unrelated review" } }) };
        var feedback = JsonSerializer.SerializeToElement(DocumentEvidence.CurrentFeedback(
            [other, outcomes[0], outcomes[0], outcomes[1], outcomes[2]]), JsonSerializerOptions.Web);
        Assert.Equal(outcomes[2].Summary, feedback.GetProperty("summary").GetString());
        Assert.Equal(outcomes.Take(2).SelectMany(r => r.Output.GetProperty("findings").Deserialize<string[]>()!),
            feedback.GetProperty("priorObjections").Deserialize<string[]>());
    }

    [Fact]
    public void RetainsTheActualFailedReviewFindingsInsteadOfTheFullReworkHistory()
    {
        var review = JsonSerializer.Deserialize<WorkExecutionOutcomeV1>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "shardfall-document-review.json")), JsonSerializerOptions.Web)!;
        var feedback = JsonSerializer.Serialize(DocumentEvidence.CurrentFeedback([review]), JsonSerializerOptions.Web);
        Assert.Contains(review.Summary, JsonSerializer.Deserialize<JsonElement>(feedback).GetProperty("summary").GetString());
        Assert.Contains("criteria", feedback, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stageExecutionId", feedback);
    }

    [Fact]
    public async Task ResearchOffersOnlyGrantedEvidenceToolsAndBoundsPageReads()
    {
        var calls = 0;
        var runtime = new AgentTestRuntime()
            .RegisterCapability<WebPageRequest, WebPageResult>(ResearchCapabilities.Read, (r, _) => {
                calls++; Assert.Equal(12000, r.MaximumCharacters);
                return Task.FromResult(new WebPageResult(r.Url, "Primary documentation", "Observed authoritative evidence", false));
            })
            .RegisterCapability<JsonElement, JsonElement>("calendar.event.create.v1", (_, _) => throw new Exception("Calendar must not be offered"));
        var research = new DocumentResearch(runtime.CreateContext());
        var function = Assert.IsAssignableFrom<AIFunction>(Assert.Single(await research.ToolsAsync(default)));
        Assert.Equal("read_public_evidence", function.Name);
        for (var i = 0; i < 8; i++)
            await function.InvokeAsync(new AIFunctionArguments { ["url"] = "https://example.org/docs/" + i });
        await function.InvokeAsync(new AIFunctionArguments { ["url"] = "https://example.org/docs/0" });
        Assert.Equal(6, calls); Assert.Equal(6, research.Pages.Count);
    }

    [Fact]
    public async Task ReworkRevisesTheRetainedDocumentAndPublishesCodeOwnedIdentity()
    {
        var artifact = Guid.NewGuid(); var oldRevision = Guid.NewGuid(); var next = Guid.NewGuid(); var project = Guid.NewGuid(); var team = Guid.NewGuid();
        var assignment = JsonSerializer.Deserialize<WorkExecutionAssignment>("{}")! with { Scope = WorkExecutionScopes.Task, SprintId = Guid.NewGuid(), SprintExecutionId = Guid.NewGuid(), PolicyRevisionId = Guid.NewGuid(), ItemId = Guid.NewGuid(), StageExecutionId = Guid.NewGuid(), AttemptId = Guid.NewGuid() };
        var content = "Addressed the concrete source-evidence finding.";
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        var document = new ArtifactDocument(artifact, "Retained work", "generic.report.v1", "InReview", oldRevision, oldRevision, null, null, assignment.TaskItemId, []) { WorkstreamId = project, TeamId = team };
        var submissions = 0;
        var runtime = new AgentTestRuntime()
            .RegisterCapability<JsonElement, ArtifactDocument>(PlatformCapabilities.ArtifactRead, (_, _) => Task.FromResult(document))
            .RegisterCapability<CreateArtifactRevision, ArtifactRevision>(PlatformCapabilities.ArtifactRevise, (r, _) => {
                Assert.Equal(artifact, r.ArtifactId); Assert.Equal(content, r.Content);
                return Task.FromResult(new ArtifactRevision(next, 2, oldRevision, content, sha, "Draft", DateTimeOffset.UtcNow, null, null));
            })
            .RegisterCapability<SubmitArtifactRevision, ArtifactDocument>(PlatformCapabilities.ArtifactSubmit, (r, _) => {
                submissions++; Assert.Equal(artifact, r.ArtifactId); Assert.Equal(next, r.RevisionId); return Task.FromResult(document);
            });
        var published = await DocumentWork.PublishAsync(assignment, "Rework", document.DocumentType, new(content, [], null), project, team,
            runtime.CreateContext(), default, artifact);
        Assert.Equal(artifact, published.Document.Id); Assert.Equal(next, published.Revision.Id); Assert.Equal(1, submissions);
        await Assert.ThrowsAsync<InvalidOperationException>(() => DocumentWork.PublishAsync(assignment with { ItemId = Guid.NewGuid() },
            "Foreign work", document.DocumentType, new(content, [], null), project, team, runtime.CreateContext(), default, artifact));
    }
}
