using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
namespace CSweet.Agent.SDK.Tests;

public sealed class DocumentCollectionTests
{
    [Fact]
    public async Task Pages_preserve_unicode_search_and_replay_and_reject_a_changed_revision()
    {
        var project = Guid.NewGuid();
        var docs = new Dictionary<string, ArtifactDocument>();
        var reads = 0;
        PlatformArtifactClient Client() => new AgentTestRuntime()
            .RegisterCapability<CreateArtifactDocument, ArtifactDocument>(PlatformCapabilities.ArtifactCreate, (r, _) =>
            {
                if (!docs.TryGetValue(r.IdempotencyKey, out var doc))
                {
                    var id = Guid.NewGuid();
                    var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(r.Content)));
                    docs.Add(r.IdempotencyKey, doc = new(Guid.NewGuid(),r.Title,r.DocumentType,"Draft",id,null,null,null,null,
                        [new(id,1,null,r.Content,hash,"Draft",DateTimeOffset.UtcNow,null,null)]) { WorkstreamId = r.WorkstreamId });
                }
                return Task.FromResult(doc);
            })
            .RegisterCapability<JsonElement, ArtifactDocument>(PlatformCapabilities.ArtifactRead,(r,_) =>
            {
                reads++;
                return Task.FromResult(docs.Values.Single(x=>x.Id == r.GetProperty("artifactId").GetGuid()));
            }).CreateContext().Platform.Artifacts;
        var client = Client();
        var scope = new DocumentCollectionScope("Review","cycle-1",project);
        var source = new string('a', DocumentCollection.PageSize - 1) + "🚀" + new string(' ', 40000);
        var section = await client.WriteSectionAsync(scope, "Long", source);
        Assert.Equal(4, section.Pages.Count);
        var pins = new List<DocumentSection> { section };
        for (var i = 0; i < 10; i++) pins.Add(await client.WriteSectionAsync(scope, $"d{i}", $"decision {i}"));
        var pin = await client.PublishIndexAsync(scope, new(pins));
        client = Client();
        var index = await client.ReadIndexAsync(pin, project);
        Assert.Equal(1, reads);
        Assert.Equal("decision 2", await client.ReadSectionAsync(index.Sections[3], project));
        Assert.Equal(2, reads);
        Assert.Equal(source, await client.ReadSectionAsync(index.Sections[0], project));
        var matches = new List<DocumentMatch>();
        await foreach (var m in client.SearchAsync(index,"aa🚀")) matches.Add(m);
        Assert.Equal(DocumentCollection.PageSize-3, Assert.Single(matches).Offset);
        pins[0] = await client.WriteSectionAsync(scope, "Long", source);
        Assert.Equal(pin, await client.PublishIndexAsync(scope, new(pins)));
        var count = docs.Count;
        pins[3] = await client.WriteSectionAsync(scope, "d2", "updated");
        var next = await client.ReadIndexAsync(await client.PublishIndexAsync(scope, new(pins)), project);
        Assert.Equal(count + 2, docs.Count);
        Assert.Equal("d2", Assert.Single(next.ChangedSections(index)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ReadIndexAsync(pin, Guid.NewGuid()));
        var row = docs.Single(x => x.Value.Id == pin.DocumentId);
        docs[row.Key] = row.Value with { Revisions = [row.Value.Revisions[0] with { Content = "{}" }] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ReadIndexAsync(pin));
    }

    [Fact]
    public void Contributor_derives_parent_criteria_and_smoke_without_relaxing_received_evidence()
    {
        var input = new WorkRefinementRequest(Guid.NewGuid(),Guid.NewGuid(),"Missing work",null!,
            [new("Story","story",false,null),new("Task","task",true,"Story")],
            [new("external","Code","author")],[]);
        // Minimized from the failed refinement. The model paraphrased its child's
        // criterion and omitted the prerequisite smoke observation.
        var reply = new WorkRefinementDraft("fix the missing check", [
            new("Story","Review","Review",["The committed stack claim and its audio scope agree"],null,[],null),
            new("Task","Verify","Verify",["Verify the committed audio controls"],0,[],"external")
            { Verifications = [new("browser-interaction") { CriterionIndexes = [0], RequireCanvas = true }] }]);
        Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.Validate(reply,input));
        var draft=ScopedWorkRefinement.PrepareDraft(reply,input);
        ScopedWorkRefinement.Validate(draft,input);
        Assert.Equal(draft.Items[1].AcceptanceCriteria, draft.Items[0].AcceptanceCriteria);
        Assert.True(draft.Items[1].Verifications.Single(v=>v.Kind=="browser-smoke").RequireCanvas);
        Assert.Throws<AgentModelJsonException>(() => ScopedWorkRefinement.PrepareDraft(reply with { Items =
            [reply.Items[0], reply.Items[1] with { Verifications = [new("browser-interaction")] }] }, input));
    }
}
