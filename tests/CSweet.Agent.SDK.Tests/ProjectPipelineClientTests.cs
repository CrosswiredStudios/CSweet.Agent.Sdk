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
