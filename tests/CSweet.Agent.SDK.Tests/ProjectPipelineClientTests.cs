using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.Tests;

public sealed class ProjectPipelineClientTests
{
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
