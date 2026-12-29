using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CSweet.Agent.SDK;

public sealed record DocumentCollectionScope(string Title, string IdempotencyKey, Guid? WorkstreamId = null, Guid? TeamId = null,
    Guid? FolderId = null, Guid? OriginConversationId = null, Guid? OriginWorkItemId = null);
public sealed record DocumentSection(string Name, IReadOnlyList<CollaborationDocumentReference> Pages);
public sealed record DocumentMatch(string Section, int Offset, int Length);
public sealed record DocumentCollection(IReadOnlyList<DocumentSection> Sections)
{
    public const string IndexType = "collaboration.document-index.v1";
    public const string PageType = "collaboration.document-page.v1";
    public const string Field = "documentCollection";
    public const int PageSize = 16384;
    public const int MaxPages = 192;

    public void Validate()
    {
        if (Sections is not { Count: > 0 and <= MaxPages } ||
            Sections.Any(s => s is null || string.IsNullOrWhiteSpace(s.Name) || s.Name.Length > 128 ||
                s.Pages is not { Count: > 0 and <= MaxPages }) ||
            Sections.Select(s => s.Name).Distinct(StringComparer.Ordinal).Count() != Sections.Count ||
            Sections.Sum(s => s.Pages.Count) > MaxPages)
            throw new ArgumentException("Supply unique named sections with one or more pages within the collection limit.");
        foreach (var reference in Sections.SelectMany(s => s.Pages))
            CollaborationActions.ValidateDocument(reference);
    }

    public static DocumentCollection Parse(string content)
    {
        if (content.Length > 65536) throw new ArgumentException("Document index is too large.");
        var index = JsonSerializer.Deserialize<DocumentCollection>(content) ?? throw new ArgumentException("Missing document index.");
        index.Validate();
        return index;
    }

    public static AgentCoordinationArtifactSubmission Attach(AgentCoordinationArtifactSubmission artifact,
        CollaborationDocumentReference index)
    {
        CollaborationActions.ValidateDocument(index);
        var payload = JsonNode.Parse(artifact.Payload.GetRawText())!.AsObject();
        payload.Add(Field, JsonSerializer.SerializeToNode(index));
        return artifact with { Payload = JsonSerializer.SerializeToElement(payload) };
    }

    public IEnumerable<string> ChangedSections(DocumentCollection previous)
    {
        var prior = previous.Sections.ToDictionary(s => s.Name, StringComparer.Ordinal);
        foreach (var section in Sections)
            if (!prior.Remove(section.Name, out var old) || !section.Pages.SequenceEqual(old.Pages))
                yield return section.Name;
        foreach (var removed in prior.Keys) yield return removed;
    }
}

/// <summary>Small immutable documents make a larger handoff resumable and readable on demand.
/// The index is published last. Its reference is the version of the complete collection.</summary>
public static class DocumentCollections
{
    private static string Hash(string content) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private static async Task<CollaborationDocumentReference> WriteAsync(PlatformArtifactClient client,
        DocumentCollectionScope scope, string title, string type, string content, CancellationToken ct)
    {
        var digest = Hash(content);
        var key = AgentOperatingStateKey.Create("document-part:v1", new { scope.IdempotencyKey, scope.WorkstreamId,
            scope.TeamId, scope.FolderId, scope.OriginConversationId, scope.OriginWorkItemId, type, digest });
        var created = await client.CreateAsync(new(title, content, type, key, scope.FolderId,
            OriginConversationId: scope.OriginConversationId, OriginWorkItemId: scope.OriginWorkItemId)
            { WorkstreamId = scope.WorkstreamId, TeamId = scope.TeamId }, ct);
        var original = created.Revisions.Single(r => r.Number == 1);
        if (created.DocumentType != type || created.WorkstreamId != scope.WorkstreamId || created.TeamId != scope.TeamId ||
            original.Content != content || !digest.Equals(original.ContentSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The stored document differs from the requested revision.");
        return new(created.Id, original.Id, original.ContentSha256);
    }

    public static async Task<DocumentSection> WriteSectionAsync(this PlatformArtifactClient client,
        DocumentCollectionScope scope, string name, string content, CancellationToken ct = default)
    {
        CheckScope(scope);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || string.IsNullOrEmpty(content) ||
            content.Length > DocumentCollection.PageSize * DocumentCollection.MaxPages)
            throw new ArgumentException("Supply a section name and bounded content.");
        var pages = new List<CollaborationDocumentReference>();
        for (int offset = 0; offset < content.Length;)
        {
            ct.ThrowIfCancellationRequested();
            var length = Math.Min(DocumentCollection.PageSize, content.Length - offset);
            if (char.IsHighSurrogate(content[offset + length - 1])) length--;
            if (length == 0 || pages.Count == DocumentCollection.MaxPages)
                throw new ArgumentException("Invalid text or too many pages.");
            // JSON encoding preserves even a whitespace-only span of the source.
            var part = JsonSerializer.Serialize(content.Substring(offset, length));
            pages.Add(await WriteAsync(client, scope, $"{scope.Title} · {name} · {pages.Count + 1}",
                DocumentCollection.PageType, part, ct));
            offset += length;
        }
        return new(name, pages);
    }

    private static void CheckScope(DocumentCollectionScope scope)
    {
        if (string.IsNullOrWhiteSpace(scope.IdempotencyKey) || string.IsNullOrWhiteSpace(scope.Title) ||
            scope.Title.Length > 350)
            throw new ArgumentException("Specify a stable author-owned document scope and title.");
    }

    public static Task<CollaborationDocumentReference> PublishIndexAsync(this PlatformArtifactClient client,
        DocumentCollectionScope scope, DocumentCollection index, CancellationToken ct = default)
    {
        CheckScope(scope);
        index.Validate();
        var text = JsonSerializer.Serialize(index);
        if (text.Length > 65536) throw new ArgumentException("Split this index into smaller collections.");
        return WriteAsync(client, scope, scope.Title, DocumentCollection.IndexType, text, ct);
    }

    private static async Task<(string Type, string Content)> ReadExactAsync(PlatformArtifactClient client,
        CollaborationDocumentReference pin, Guid? project, Guid? team, CancellationToken ct)
    {
        CollaborationActions.ValidateDocument(pin);
        var doc = await client.GetAsync(pin.DocumentId, ct);
        var revision = doc.Revisions.SingleOrDefault(r => r.Id == pin.RevisionId);
        if (doc.Id != pin.DocumentId || project.HasValue && doc.WorkstreamId != project || team.HasValue && doc.TeamId != team ||
            revision == null || revision.ContentSha256 != pin.ContentSha256 ||
            !Hash(revision.Content).Equals(pin.ContentSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The exact shared revision is unavailable or changed.");
        return (doc.DocumentType, revision.Content);
    }

    public static async Task<DocumentCollection> ReadIndexAsync(this PlatformArtifactClient client,
        CollaborationDocumentReference pin, Guid? project = null, Guid? team = null, CancellationToken ct = default)
    {
        var document = await ReadExactAsync(client, pin, project, team, ct);
        if (document.Type != DocumentCollection.IndexType) throw new InvalidOperationException("Expected a document index.");
        return DocumentCollection.Parse(document.Content);
    }

    public static async IAsyncEnumerable<string> ReadPagesAsync(this PlatformArtifactClient client,
        DocumentSection section, Guid? project = null, Guid? team = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        new DocumentCollection([section]).Validate();
        foreach (var pin in section.Pages)
        {
            ct.ThrowIfCancellationRequested();
            var page = await ReadExactAsync(client, pin, project, team, ct);
            yield return page.Type == DocumentCollection.PageType
                ? JsonSerializer.Deserialize<string>(page.Content) ?? throw new InvalidOperationException("Missing page.")
                : page.Content;
        }
    }

    public static async Task<string> ReadSectionAsync(this PlatformArtifactClient client, DocumentSection section,
        Guid? project = null, Guid? team = null, CancellationToken ct = default)
    {
        var content = new StringBuilder();
        await foreach (var page in client.ReadPagesAsync(section, project, team, ct)) content.Append(page);
        return content.ToString();
    }

    public static async IAsyncEnumerable<DocumentMatch> SearchAsync(this PlatformArtifactClient client,
        DocumentCollection index, string query, [EnumeratorCancellation] CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        index.Validate();
        foreach (var section in index.Sections)
        {
            string tail = "";
            int offset = 0;
            await foreach (var page in client.ReadPagesAsync(section, ct: ct))
            {
                var span = tail + page;
                for (int i = span.IndexOf(query, StringComparison.OrdinalIgnoreCase); i >= 0;
                    i = span.IndexOf(query, i + 1, StringComparison.OrdinalIgnoreCase))
                    yield return new(section.Name, offset - tail.Length + i, query.Length);
                offset += page.Length;
                tail = span[Math.Max(0, span.Length - query.Length + 1)..];
            }
        }
    }
}
