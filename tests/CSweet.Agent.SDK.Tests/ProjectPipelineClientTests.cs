using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.Tests;

public sealed class ProjectPipelineClientTests
{
    private sealed class Builder : CSweetAgentBase
    {
        public override string AgentId => "test.pipeline.builder";
        public override string Version => "1.0.0";

        public override Task HandleEventAsync(AgentEventEnvelope message, AgentRuntimeContext context, CancellationToken token) =>
            context.Platform.Pipelines.ReviewSoftwareAsync(message, context, new(Guid.NewGuid(), "scripted"), token);
    }

    [Theory, Trait("Category", "AgentHarness")]
    [InlineData("Approved\nThe reviewed compiler is needed for packaging.", "Approved")]
    [InlineData("Declined\nThe source has no verifiable provenance.", "Declined")]
    [InlineData("Approved", "Refer")]
    [InlineData("Approved\nReason\nAlso change policy", "Refer")]
    public async Task DelegatedSoftwareDecisionBindsTheReadRevisionAndFailsClosed(string reply, string expected)
    {
        var org = Guid.NewGuid();
        var project = Guid.NewGuid();
        var installation = Guid.NewGuid();
        var item = new SoftwareReview(Guid.NewGuid(), new("tool", "compiler", "1", "repo:tools/compile",
            new string('a', 64), "package"), "Pending", 3, Guid.NewGuid(), installation, null, null, DateTimeOffset.UtcNow, null, 2);
        var decisions = new List<SoftwareDecision>();
        var runtime = new AgentTestRuntime()
            .RegisterCapability<SoftwareRequest, SoftwarePage>(ProjectPipelineCapabilities.Software, (request, _) =>
            {
                Assert.Equal(project, request.WorkstreamId);
                Assert.Equal(item.Id, request.ItemId);
                if (request.Decide != null) decisions.Add(request.Decide);
                return Task.FromResult(new SoftwarePage([item], null));
            })
            .RegisterCapability<JsonElement, object>(PlatformCapabilities.LlmChatStream, (input, _) =>
            {
                Assert.Contains("compiler", input.GetRawText());
                return Task.FromResult<object>(new { text = reply });
            });
        var wake = new GenericResourceEvent(Guid.NewGuid(), DateTimeOffset.UtcNow,
            new(org, project, null, null, null, null, null, project, null, null), "ProjectSoftware", item.Id, item.Revision,
            "pipeline", "pipeline.software", JsonSerializer.SerializeToElement(new { }));
        var result = await new CSweet.Agent.Testing.AgentTestHost(new Builder(), runtime, businessId: org.ToString(),
            installationId: installation.ToString()).DeliverEventAsync(ProjectPipelineCapabilities.Changed, wake, wake.EventId);
        Assert.True(result.Succeeded, result.Error);
        var decision = Assert.Single(decisions);
        Assert.Equal(expected, decision.Action);
        Assert.Equal(new SoftwareChoice(item.Id, item.Revision), Assert.Single(decision.Items));
    }

    [Fact, Trait("Category", "AgentHarness")]
    public async Task RepositoryAssessmentProposesWithoutCatalogOrImplicitApproval()
    {
        var project = Guid.NewGuid();
        var repo = Guid.NewGuid();
        var id = Guid.NewGuid();
        var proposals = new List<ProposeProjectPipeline>();
        var platform = new AgentTestRuntime()
            .RegisterCapability<ReadProjectPipeline, ProjectPipelineSnapshot>(ProjectPipelineCapabilities.Read,
                (_, _) => Task.FromResult(new ProjectPipelineSnapshot(project, [], [], null, null, null, 0)
                { Readiness = new(repo, "Assessing", "", null, id) }))
            .RegisterCapability<ProposeProjectPipeline, PipelineDefinition>(ProjectPipelineCapabilities.Propose,
                (input, _) =>
                {
                    proposals.Add(input);
                    return Task.FromResult(new PipelineDefinition(repo, 1, "Proposed", null, input.WebRoot)
                        { Execution = input.Execution });
                });
        var result = await new CSweet.Agent.Testing.AgentTestHost(new Builder(), platform)
            .ExecuteCapabilityAsync(ProjectPipelineCapabilities.Assess, new AssessProjectPipeline(project, repo, id)
                { Execution = new() });
        Assert.True(result.Succeeded, result.Error);
        var proposal = Assert.Single(proposals);
        Assert.Null(proposal.Build);
        Assert.Equal(id, proposal.AssessmentId);
        Assert.Equal(".csweet/pipeline.json", proposal.Execution!.Path);
        await Assert.ThrowsAsync<ArgumentException>(() => platform.CreateContext().Platform.Pipelines.SoftwareAsync(new(Guid.Empty)));
    }

    [Theory, Trait("Category", "AgentHarness")]
    [InlineData(false, false, "needs-owner")]
    [InlineData(true, false, "superseded")]
    [InlineData(false, true, "needs-owner")]
    public async Task PlanningTextNeverChoosesASubstitute(bool stale, bool unavailable, string status)
    {
        var project = Guid.NewGuid();
        var repo = Guid.NewGuid();
        var assessment = Guid.NewGuid();
        var platform = new AgentTestRuntime()
            .RegisterCapability<ReadProjectPipeline, ProjectPipelineSnapshot>(ProjectPipelineCapabilities.Read,
                (_, _) => Task.FromResult(new ProjectPipelineSnapshot(project, [], [], null, null, null, 0)
                { Readiness = new(repo, "Assessing", "", null, stale ? Guid.NewGuid() : assessment) }))
            .RegisterCapability<ReadToolchainCatalogV2Request, IReadOnlyList<EligibleToolchainAdapter>>(
                DeliveryEvidenceCapabilityNames.ToolchainCatalogReadV2, (_, _) =>
                    Task.FromResult<IReadOnlyList<EligibleToolchainAdapter>>([]));
        var result = await new CSweet.Agent.Testing.AgentTestHost(new Builder(), platform)
            .ExecuteCapabilityAsync(ProjectPipelineCapabilities.Assess, new AssessProjectPipeline(project, repo, assessment)
            {
                BuildTerms = ["vite", "phaser"],
                Selection = unavailable ? new(new(Guid.NewGuid(), Guid.NewGuid(), "team.recipe", "custom",
                    JsonSerializer.SerializeToElement(new { })), null) : null
            });
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(status, result.Value!.Value.GetProperty("status").GetString());
    }

    [Fact]
    public async Task DevelopmentReportsHealthyRevisionAndLagWithoutSubstitutingTheFailedRun()
    {
        var project = Guid.NewGuid();
        var repo = Guid.NewGuid();
        var build = Guid.NewGuid();
        var context = new AgentTestRuntime().RegisterCapability<ReadProjectPipeline, ProjectPipelineSnapshot>(
            ProjectPipelineCapabilities.Read, (read, _) =>
            {
                Assert.Equal(project, read.WorkstreamId);
                return Task.FromResult(new ProjectPipelineSnapshot(project, [],
                    [new(Guid.NewGuid(), repo, "pending-sha", "Task", "Failed", null, null, DateTimeOffset.UtcNow)],
                    new(repo, build, "healthy-sha", "healthy-hash", 2, "/demo"), null, null, 0));
            }).CreateContext();
        var status = await context.Platform.Pipelines.DescribeDevelopmentAsync(project, default);
        Assert.Contains(build.ToString(), status);
        Assert.Contains("healthy-sha", status);
        Assert.Contains("pending-sha", status);
        Assert.Contains("Failed", status);
        Assert.Contains("does not represent", status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PagedDownloadBindsEachReadToTheAttemptAndRejectsReplay(bool replay)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        using (var entry = zip.CreateEntry("index.html", CompressionLevel.NoCompression).Open())
            entry.Write(new byte[70000]);
        var bytes = buffer.ToArray();
        var stage = Guid.NewGuid();
        var attempt = Guid.NewGuid();
        var reservation = Guid.NewGuid();
        var assignment = JsonSerializer.Deserialize<WorkExecutionAssignment>("{}")! with
        {
            StageExecutionId = stage, AttemptId = attempt,
            QualityDeployment = new(reservation, stage, "candidate",
                new(Guid.NewGuid(), Guid.NewGuid(), "commit", Convert.ToHexStringLower(SHA256.HashData(bytes)), 4, "/demo"), bytes.Length)
        };
        var offsets = new List<long>();
        var context = new AgentTestRuntime().RegisterCapability<ReadQaArtifact, QaArtifactPage>(
            ProjectPipelineCapabilities.QaArtifact, (read, _) =>
            {
                Assert.Equal((reservation, attempt, 4L), (read.ReservationId, read.AttemptId, read.Generation));
                offsets.Add(read.Offset);
                return Task.FromResult(new QaArtifactPage(replay ? 0 : read.Offset,
                    bytes.Skip((int)read.Offset).Take(65536).ToArray()));
            }).CreateContext();
        if (replay)
            await Assert.ThrowsAsync<InvalidDataException>(() => DeliveryCandidateWorkspace.OpenDeploymentAsync(assignment, context, default));
        else
        {
            await using var site = await DeliveryCandidateWorkspace.OpenDeploymentAsync(assignment, context, default);
            Assert.Equal(bytes, site.DeploymentPackage.ToArray());
        }
        Assert.Equal([0L, 65536L], offsets);
    }
}
