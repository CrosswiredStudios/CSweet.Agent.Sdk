using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CSweet.WorkManagement.Contracts;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

/// <summary>Repository-free task delivery records the exact revision for independent QA and rework.</summary>
public static class ArtifactTaskDelivery
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static async Task<AgentWorkResult> ExecuteAsync(WorkExecutionAssignment assignment, WorkItem item,
        AgentRuntimeContext context, IChatClient client, CancellationToken ct)
    {
        if (item.Delivery is not { DeliveryKind: "Artifact", RepositoryId: var repository } || repository != Guid.Empty ||
            item.Delivery.DeliveryPlanId is null || item.Planning is null || assignment.TaskItemId != item.Id ||
            assignment.StageKey is not ("development" or "specialist-execution"))
            throw new InvalidOperationException("An authorized artifact task with accepted planning is required.");
        var author = item.StageAssignments.Single(x => x.StageKey == assignment.StageKey);
        if (author.AgentInstallationId.ToString() != context.InstallationId ||
            assignment.AgentInstallationId is { } assigned && assigned != author.AgentInstallationId)
            throw new UnauthorizedAccessException("Only the exact assigned author may deliver this revision.");
        var input = assignment.Input.Deserialize<WorkExecutionInputV1>(Json) ?? throw new InvalidOperationException("The canonical assignment input is missing.");
        if (input.PlanningRevision != item.PlanningRevision ||
            assignment.PlanningRevision != 0 && assignment.PlanningRevision != item.PlanningRevision ||
            assignment.DeliveryPlanId is { } plan && plan != item.Delivery.DeliveryPlanId)
            throw new InvalidOperationException("The artifact task has changed since dispatch.");
        // Legacy development assignments predate transition lists. A new author stage
        // must explicitly support a document outcome before any draft or publication.
        var unspecified = assignment.PermittedOutcomes.Count == 0 && input.AllowedOutcomeCodes.Count == 0;
        bool Allows(string code) => (assignment.PermittedOutcomes.Count == 0 || assignment.PermittedOutcomes.Contains(code)) &&
            (input.AllowedOutcomeCodes.Count == 0 || input.AllowedOutcomeCodes.Contains(code));
        var outcome = unspecified
            ? (assignment.StageKey == "development" ? "artifact-delivered" : null)
            : new[] { "artifact-delivered", "completed" }.FirstOrDefault(Allows);
        if (outcome is null)
            throw new InvalidOperationException("The stage policy has no document delivery transition.");
        var sources = await DocumentEvidence.ReadAsync(item.Planning, context, ct);
        var prior = assignment.PriorOutcomes.LastOrDefault(o => WorkArtifactDelivery.TryRead(o.Output, out _));
        Guid? retained = prior is not null && WorkArtifactDelivery.TryRead(prior.Output, out var previous) ? previous.ArtifactId : null;
        string? retainedContent = null;
        if (retained.HasValue)
        {
            var existing = await context.Platform.Artifacts.GetAsync(retained.Value, ct);
            retainedContent = existing.Revisions.Single(r => r.Id == existing.LatestRevisionId).Content;
        }
        var guidance = DocumentEvidence.CorrectionGuidance + """
            Write only the requested final document for its readers. Start with the smallest complete answer.
            Code handles the filename. For prose use concise Markdown. For approved copy return the
            specified text. For factual references extract short phrases directly from approvedSources.
            For a short reference make one list under one title. Write each subject once.
            Copy a bare name as its entire entry if no action is supplied. Keep a group
            under its collective name. Keep each supplied action with its own subject.
            Keep jointly required elements together. Omit directions addressed to the author.
            Avoid completing phrases from memory. Express a rate using just the amount and unit
            unless its conditions are given. For each requested total, first identify the
            quantities by unit. Show the multiplier for every rate, including a multiplier
            of one. If any count is absent from the source, state that assumption BEFORE
            giving the conditional total. For example, 50 items and a fee per batch tell
            you the item count but not the batch count. Show how many batches you assume
            even if only one. Recompute from the source when correcting an earlier total.
            Report each result once. Keep operating
            restrictions out of the deliverable unless readers need them. If included,
            describe them as rules. Only observations can establish what did or did not happen.
            Keep process commentary out of reader-facing content.
            """;
        if (retainedContent != null)
        {
            guidance += """

                Reconstruct disputed content from approvedSources, not the rejected draft.
                Keep unaffected facts and required formatting. Check current findings and
                priorObjections for every disputed claim, including any newTerms.
                In prose replace empty sections and repeated titles with a single list.
                Keep a bare name if that is all the source provides. Never turn a current
                state into a history. For a calculation disclose any chosen quantity as a
                written assumption before giving the result, even if present in the formula.
                """;

        }
        var singleJson = EvidenceWriteScope.Read(item.Planning.Constraints)?.Targets is [var file] &&
            file.EndsWith(".json",StringComparison.OrdinalIgnoreCase) ? file : null;
        if (singleJson != null)
            guidance += "\nThe response is the JSON file itself. Return one raw JSON value. Code owns its file name. Omit the path, fences and commentary.";
        var draft = await DocumentWork.AuthorAsync(assignment, item.Planning, sources, context, client,
            guidance, null, ct,
            retainedContent: retainedContent);
        if (draft.PendingInput is { } inputRequest) return inputRequest.Yield(assignment);
        if (draft.Blocker is not null) return DocumentWork.Blocked(assignment, draft.Blocker);
        if (string.IsNullOrWhiteSpace(draft.Content))
            throw new InvalidOperationException("The artifact task returned no substantive deliverable.");
        if (singleJson != null)
        {
            var content = DocumentOutput.ExactJsonFile(draft.Content,singleJson);
            if (content == null || draft.Research.Count != 0)
                return DocumentWork.Blocked(assignment,"The assigned JSON file needs a single valid value without commentary or appended evidence.");
            draft = draft with { Content=content };
        }
        // A later disagreement cannot turn an earlier rejected draft into new evidence.
        // The latest stored version may be this attempt's own lost acknowledgement.
        if (retained.HasValue)
        {
            var content = DocumentWork.PublicationContent(draft);
            WorkArtifactDelivery? submitted = null;
            foreach (var entry in assignment.PriorOutcomes)
            {
                WorkArtifactDelivery.TryRead(entry.Output, out var receipt);
                if (entry.OutcomeCode is "changes_requested" or "rejected")
                {
                    // Older verdicts may only identify their preceding delivery.
                    if ((receipt ?? submitted) is { } rejected && rejected.ArtifactId == retained &&
                        DocumentEvidence.Verify(content, rejected.Sha256))
                        return DocumentWork.Blocked(assignment,
                            $"The proposed revision repeats rejected revision {rejected.RevisionId}. The work owner must reconcile the review or provide new evidence before resuming.");
                }
                else if (receipt != null) submitted = receipt;
            }
        }
        var (document, revision) = await DocumentWork.PublishAsync(assignment, item.Title, "software.task-delivery.v1", draft,
            input.WorkstreamId, input.TeamId, context, ct, retained);
        var digest = revision.ContentSha256;
        return AgentWorkResult.Success(new WorkExecutionOutcomeV1(assignment.StageExecutionId, assignment.AttemptId,
            WorkExecutionDispositions.Completed, outcome, "Delivered exact artifact revision for independent QA.",
            new WorkArtifactDelivery(document.Id, revision.Id, digest).ToOutput(),
            [new("artifact-revision", revision.Id.ToString("D"), digest)], []));
    }
}
