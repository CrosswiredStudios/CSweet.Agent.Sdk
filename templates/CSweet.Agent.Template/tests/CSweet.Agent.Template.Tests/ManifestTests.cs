using CSweet.Agent.SDK;
using CSweet.Agent.Testing;
using System.Text.Json;

namespace CSweet.Agent.Template.Tests;

public sealed class ManifestTests
{
    [Fact]
    public async Task Manifest_IsValidAndMatchesAgent()
    {
        var root = RepositoryRoot();
        var path = Path.Combine(root, "csweet-plugin.json");

        var manifest = await AgentManifestLoader.LoadAsync(path, CancellationToken.None);
        var agent = new TemplateAgent();

        Assert.Equal(agent.AgentId, manifest.Id);
        Assert.Equal(agent.Version, manifest.Version);
        Assert.Contains(TemplateAgent.PrimaryCapability, manifest.Capabilities);
        Assert.True(File.Exists(Path.Combine(
            root,
            manifest.Runtime.ProjectPath!.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact, Trait("Category", "AgentHarness")]
    public async Task Advertised_primary_handler_produces_the_declared_shape()
    {
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RepositoryRoot(), "csweet-plugin.json")));
        var offer = doc.RootElement.GetProperty("provides").EnumerateArray()
            .Single(p => p.GetProperty("name").GetString() == TemplateAgent.PrimaryCapability);
        var host = new AgentTestHost(new TemplateAgent(), new AgentTestRuntime());
        Assert.Null(await CooperationProbe.CheckOfferAsync(host, offer,
            JsonSerializer.SerializeToElement(new { input = "Compare scoring observations" })));
    }

    [Fact, Trait("Category", "AgentHarness")]
    public async Task Unfamiliar_requester_gets_one_correlated_clarification_after_restart()
    {
        var request = new AgentCoordinationTurnRequest(Guid.NewGuid(), 3, 2, "Consultation", "Comparer les observations", [],
            new(Guid.NewGuid(), Guid.NewGuid(), "Specialist", "Consultant"),
            new(Guid.NewGuid(), Guid.NewGuid(), "Unfamiliar peer", "Requester"), false, []);
        var reply = await CooperationProbe.ReplayTurnAsync(() => new TemplateAgent(), request);
        Assert.Equal(AgentCoordinationDispositions.Continue, reply.Disposition);
        Assert.Contains(TemplateAgent.PrimaryCapability, reply.Content);
    }

    private static string RepositoryRoot([System.Runtime.CompilerServices.CallerFilePath] string source = "")
    {
        // A custom artifacts directory can be outside the generated repository.
        var directory = File.Exists(source) ? new FileInfo(source).Directory : new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               (!File.Exists(Path.Combine(directory.FullName, "csweet-plugin.json")) ||
                !Directory.Exists(Path.Combine(directory.FullName, "src"))))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root was not found.");
    }
}
