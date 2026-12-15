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

    // A proposal grants no execution authority. Never guess a framework-specific recipe.
    internal async Task<AgentWorkResult> AssessAsync(AssessProjectPipeline request, CancellationToken ct)
    {
        var snapshot = await ReadAsync(request.WorkstreamId, ct);
        if (snapshot.WorkstreamId != request.WorkstreamId || snapshot.Definitions.Count != 0 ||
            snapshot.Readiness is not { Status: "Assessing" } ready ||
            ready.RepositoryId != request.RepositoryId || ready.AssessmentId != request.AssessmentId)
            return AgentWorkResult.Success(new { status = "superseded" });

        if (request.Selection is not { Build: { } build } selection)
            return AgentWorkResult.Success(new { status = "needs-owner",
                action = "Ask the team to select the build provider, recipe, target and output for this repository." });

        var eligible = await platform.ReadEligibleToolchainsAsync(new(RequiredOperations: ["build"]), ct);
        if (!eligible.Any(adapter => adapter.Definition.Id == build.ToolchainDefinitionId &&
            adapter.Eligibility.ProviderInstallationId == build.ProviderInstallationId &&
            (selection.WebRoot == null || adapter.Definition.PreviewModes.Any(mode => mode is "live-web" or "web-static")) &&
            adapter.Definition.Recipes.Any(recipe => recipe.Key == build.RecipeKey &&
                recipe.TargetKeys.Contains(build.TargetKey) && recipe.Operations.Contains("build"))))
            return AgentWorkResult.Success(new { status = "needs-owner",
                action = "Review access and certification for the team's selected build. No substitute was selected." });

        var proposal = await ProposeAsync(new(request.WorkstreamId, request.RepositoryId, build, selection.WebRoot, 0)
            { AssessmentId = request.AssessmentId }, ct);
        return AgentWorkResult.Success(proposal);
    }

    public async Task<string> DescribeDevelopmentAsync(Guid? project, CancellationToken ct)
    {
        if (project is null || project == Guid.Empty) return "";
        try
        {
            var snapshot = await ReadAsync(project.Value, ct);
            if (snapshot.WorkstreamId != project) return "Pipeline scope changed. Refresh project access.";
            var dev = snapshot.Development;
            var latest = snapshot.Runs.FirstOrDefault(r => dev == null || r.RepositoryId == dev.RepositoryId);
            var status = dev == null ? "No healthy development deployment." :
                $"Healthy development commit {dev.CommitSha}, build {dev.BuildId}, SHA256 {dev.ArtifactSha256}, project link {dev.AccessReference}.";
            return status + (latest == null ? $" Pipeline: {snapshot.Readiness?.Status ?? snapshot.Definitions.FirstOrDefault()?.Status ?? "unconfigured"}."
                : $" Latest run {latest.Id} for {latest.CommitSha} is {latest.Status}. " +
                  (latest.CommitSha != dev?.CommitSha ? "Development does not represent that candidate." : ""))
                + " Refer infrastructure gaps to the build owner. Do not recreate pipeline or QA tooling in product code.";
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return "Pipeline status unavailable. Ask the project owner to check access before requesting another build.";
        }
    }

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
