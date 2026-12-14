using System.Security.Cryptography;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

public static class DeliveryInstructions
{
    public const string Overview = "Approved project pipelines build integrated commits automatically. Check current project status before requesting another build. Development serves the last healthy integrated build and may lag a failed or pending run. QA reserves an exact candidate independently. Identify the actual tested build when reporting feedback. CI success alone grants neither QA acceptance nor release permission.";
    public const string Review = "The supplied site directory is the verified QA deployment. Test the packaged application as delivered. Do not install dependencies, compile the product or change the site. Keep test scripts outside site. Report missing evidence and source-only requirements explicitly.";
}

public sealed class ProjectPipelineClient(PlatformCapabilityClient platform)
{
    public Task<ProjectPipelineSnapshot> ReadAsync(Guid projectId, CancellationToken ct = default) =>
        platform.InvokeAsync<ReadProjectPipeline, ProjectPipelineSnapshot>(ProjectPipelineCapabilities.Read, new(projectId), ct);

    public Task<PipelineDefinition> ProposeAsync(ProposeProjectPipeline proposal, CancellationToken ct = default) =>
        platform.InvokeAsync<ProposeProjectPipeline, PipelineDefinition>(ProjectPipelineCapabilities.Propose, proposal, ct);

    internal async Task<byte[]> DownloadAsync(WorkExecutionAssignment assignment, CancellationToken ct)
    {
        var qa = assignment.QualityDeployment ?? throw new InvalidOperationException("No assigned QA deployment.");
        if (qa.StageId != assignment.StageExecutionId || qa.Length is <= 0 or > 16777216 ||
            assignment.Candidate is { } candidate && (candidate.Digest != qa.CandidateDigest ||
            candidate.Repositories.Count != 1 || candidate.Repositories[0].RepositoryId != qa.Deployment.RepositoryId ||
            candidate.Repositories[0].CandidateCommitSha != qa.Deployment.CommitSha))
            throw new InvalidDataException("QA deployment does not match this assignment.");
        var data = new byte[qa.Length];
        for (int offset = 0; offset < data.Length;)
        {
            var page = await platform.InvokeAsync<ReadQaArtifact, QaArtifactPage>(ProjectPipelineCapabilities.QaArtifact,
                new(qa.ReservationId, assignment.AttemptId, qa.Deployment.Generation, offset), ct);
            if (page.Offset != offset || page.Content.Length is 0 or > 65536 || page.Content.Length > data.Length - offset)
                throw new InvalidDataException("Invalid QA artifact page.");
            page.Content.CopyTo(data, offset);
            offset += page.Content.Length;
        }
        if (Convert.ToHexStringLower(SHA256.HashData(data)) != qa.Deployment.ArtifactSha256)
            throw new InvalidDataException("QA artifact digest mismatch.");
        return data;
    }
}
