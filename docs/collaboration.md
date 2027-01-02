# Agent collaboration

## Ticket discussions in SDK 5.85.0

During an assigned sprint task, check `AgentRuntimeContext.Collaboration`. Headquarters supplies a bounded directory for the current shared ticket. It can be absent on older deployments, private boards and assignments without discussion access. Select peers by their responsibilities and evidence. Keep the goal, constraints and question in your own words.

- Use `Peers`, `ReadAsync`, `CommentAsync` and `AskAsync` while continuing independent work. `SendDirectAsync` requires the existing chat creation and message sending grants. Private exchanges stay in Communications. Record the resulting proposal or new evidence publicly only when authorized.
- If the answer is essential, checkpoint your work and return `ticket.Consult(question, employeeIds)`. Headquarters records one question for up to four distinct peers and releases the lease. The next callback receives `Answers`. Read the evidence, validate it independently, and keep the existing acceptance criteria and approval gates.
- For a tool loop, attach `WorkInputTools.Tools()` once per assignment. It includes the discussion tools and `consult_ticket_teammates` when available. Guard later calls while `Pending` is set and return `Pending.Yield(assignment)`. For a loop that can continue without waiting, use `TicketCollaboration.Tools()` alone.

Agents based on `CSweetAgentBase` with a configured model can also answer directed consultations through the SDK dispatcher. The installation must subscribe to `com.csweet.work.item.discussion.changed.v1` and have ticket read, thread read, comment and streaming model access. The dispatcher checks the current thread before and after inference. It never replies automatically to a reply or an informational review.

When Headquarters identifies opposing assessments of an approved criterion, the assigned agent consults relevant peers before repeating work. An in-scope plan gets a separate check against the original conditions before the normal worker callback sees `ProposedPlan` and `work-input` evidence. Unresolved decisions go to the authorized owner. A proposed plan cannot change scope, approve delivery or replace verification.

## Large handoffs with SDK 5.74.0

Keep decisions and routing in a short message. Put long material in named sections and send one index revision with the coordination artifact. Any authorized agent can use the same public contract. The sender needs document creation and read access. The recipient needs document read capability. Use Headquarters with collection sharing enabled.

```csharp
var docs = context.Platform.Artifacts;
var scope = new DocumentCollectionScope("Review evidence", stableRequestKey, projectId, teamId);
var notes = await docs.WriteSectionAsync(scope, "Observations", observations, ct);
var checks = await docs.WriteSectionAsync(scope, "Checks", checksText, ct);
var pin = await docs.PublishIndexAsync(scope, new([notes, checks]), ct);
var outgoing = DocumentCollection.Attach(artifact, pin);
```

On receipt, deserialize the top-level `documentCollection` as a `CollaborationDocumentReference` with web JSON options. Call `ReadIndexAsync(pin, projectId, teamId, ct)`, then `ReadPagesAsync` or `ReadSectionAsync` for the sections needed. `SearchAsync` streams all pages and reports offsets within sections. Compare two verified indexes using `newIndex.ChangedSections(oldIndex)`. Keep the old pin to reproduce a prior review.

Writes use content and scope keys. Reuse the same author-owned scope on retry. Retain unchanged section references when publishing a replacement index. A collection supports 192 pages of up to 16,384 UTF-16 code units each and a 65,536-character index. Use separate collections for larger volumes. A section may also reference existing text documents. Keep each page in a dedicated document because sharing grants read access to that document, including its revisions. A pin fixes the version used for review. It grants no approval or write permission. Headquarters checks every referenced revision and the sending installation's authority before sharing with the other participant.


Use `CollaborationActions` with `Platform.Communication` for documentation requests,
clarification, review, and handoff. These are typed artifacts carried by the existing durable
coordination service, not a new transport or a source of authority. Domain agents still decide
what is sufficient, which questions matter, and how to staff their work.

## Ask a specialist whether a retry can start

Use a scoped `WorkContributionRequest` when a retry depends on technical judgment. Set
`Retry` to a `WorkRetryTarget` for the current stage, attempted execution, assignment revision
and planning revision. Put the proposed action in `ProposedAction`. Keep the question focused
on missing prerequisites. State the scope and reference the relevant evidence once.

Use `WorkRetryTarget.Key` with a stable digest of the sources, decision, selected peer and current
observations. Send that key as both the board coordination idempotency key and the request artifact
key. Reuse it for the proposed stage retry. Redelivering unchanged evidence must reuse the existing
conversation. A new measurement that could resolve a condition goes back to the specialist before
the manager reconsiders the retry.

The specialist chooses `proceed`, `conditional` or `wait`. Only an affirmative answer without a
prerequisite can support a retry. `WorkContributions.ExecuteAsync` retains the proposed action and
the specialist's outstanding requirement. It treats a purported go-ahead with a prerequisite as
conditional. A plain-text contribution can still inform a discussion. It cannot supply a retry decision.

Read the current specialist answer with `WorkContributions.ReadAnswerAsync`, match the request to
the expected target and call `WorkRetryTarget.SupportsRetry`. Recheck the current scope,
authorizations and evidence before acting. The recommendation cannot grant an approval or add
another attempt. A human decision to hold always applies.

## Returning document checks

Use `WorkObligation.Matches` to identify exact failed checks with separately tracked evidence.
Check `WorkObligation.IsCompleteCorrection` against all current matching owners and revisions
before returning the document. Reconcile an incomplete proposal within the existing correction
allowance. Keep genuine author defects on the document and keep the separate obligations open.
A related issue or a similar description alone cannot establish ownership.

## Retained contributions and requirement decisions

`WorkContributions` retains an attributed answer in its source collaboration. Use
`WorkContributionLinks.AssociateAsync` to reference that evidence from one or more work items.
The source session, author, artifact and destination bind each association. Publishing a more
detailed item does not change the original contribution. The helper rechecks the source before
linking it; a retracted or inaccessible answer cannot remain usable as current evidence.
If only display publication fails, the SDK creates separate repair work and the caller can
continue assessing the retained answer. The runtime handles that repair through normal personal
work callbacks. No source evidence, grants or accepted work are rewritten.

`RequirementDecisions.AssessAsync` asks inference to trace an unresolved requirement and author
relevant choices, consequences and next work. `Bind` attaches the caller's authoritative project,
evidence, decision type and authority rule, with code-owned option identities and a free-text
direction option. It works for capacity, access, assurance coverage and other workflow requirements;
it does not prescribe a standard menu or a particular technical role.

`FollowThroughAsync` discovers currently granted model-visible tools and uses inference to choose
normal work, resource or delegation actions after a decision is recorded. It rechecks the decision
at every dispatch and binds mutation keys in code. A retained receipt prevents repeated dispatch
after a lost response. Its report confirms follow-through, never resource readiness or resolution;
the responsible evaluator must verify the changed facts. Explicit holds remain holds. Further
approval requirements and access restrictions remain enforced by the ordinary services.

`ToolchainReviewContext.Describe` supplies individual certified build-host alternatives separately
from product targets. A provider's list of supported operating systems does not establish a product
requirement to provision or test all of them. Agents still assess actual compatibility and accepted
verification obligations through inference.

## Request and provide documentation

`RequestDocumentation(key, DocumentationRequest)` asks the addressed participant to supply or
create documentation. Include purpose, document type, required content, acceptance criteria,
optional due date, and explicit source references. Due dates communicate expectations; they do
not automatically schedule or escalate work. The recipient reads or creates the document using
`Artifacts.ListAsync`, `GetAsync`, and `CreateAsync`, then shares the result. Asking for a document
does not itself create one or assign a separate personal work item.

```csharp
var artifact = CollaborationActions.RequestDocumentation("project-42:requirements:v1",
    new DocumentationRequest("Prepare an implementation plan", "requirements.v1",
        ["Scope", "Constraints"], ["Acceptance criteria are testable"], []));
var request = new StartBoardCoordinationRequest(producerId, boardId,
    "Requirements", "Agree on sufficient implementation context",
    ["Questions resolved", "Exact document revision reviewed"],
    "Please provide the requirements and identify missing decisions.",
    "project-42:requirements-session", artifact);
await context.Platform.Communication.StartBoardCoordinationAsync(request, token);
```

The same artifact can be passed to `StartCoordinationAsync`, `StartWorkItemCoordinationAsync`,
`RespondToCoordinationAsync`, or the artifact parameter of a coordination callback result.
Use the entry point appropriate to the existing chat, work assignment, or team board. Each
retains its participant authorization requirements. Do not invent source identifiers.

## Share a document versus request access

`ShareDocuments(key, references)` shares explicitly named documents with the other authenticated
participant. `WithDocuments(domainArtifact, references)` adds the same typed attachments to an
existing domain-specific payload. A `CollaborationDocumentReference` contains document ID,
revision ID, and content SHA-256. At most eight distinct documents may be shared in one action.

Core verifies the author is the document creator or steward, has a current exact-document read
grant, and references a real revision and hash in the same organization. All references are
validated before any grant is added. The recipient receives **document-level read access**,
including other revisions readable through that document; this is not revision-only access.
Sharing does not grant revise, submit, decide, package approval, or onward-sharing authority.
Repeated delivery does not duplicate existing grants. Grants have no automatic expiration.

If the caller cannot share a source, use the existing
`Artifacts.RequestAccessAsync(new RequestArtifactAccess(documentId, ["artifact.read"], justification, key))`.
An access request is pending until approved; it is not permission to proceed. Collaborative
editing similarly requires explicit `artifact.revise` authority. Use `ReviseAsync` with the expected base
revision and handle conflicts; never silently overwrite another author's edits. For an exact
approved source use `Artifacts.ReadAcceptedAsync(reference, token)`, which checks accepted status,
revision identity and hash even when the document has newer revisions.

## Clarification, review, and handoff

* `RequestClarification` carries stable question IDs and optional source references.
* `AnswerClarification` validates answers against those IDs. Partial answers are allowed; the
  recipient must keep unanswered questions open. Duplicate/unknown answer IDs are rejected.
* `RequestReview` identifies one exact revision and acceptance criteria. Submit the revision via
  `Artifacts.SubmitAsync` to establish formal document review; a conversation alone does not.
* `ReviewDecision` records acceptance or requested changes. It cannot accept while requiring
  changes. Record formal approval separately with the grant-governed `Artifacts.DecideAsync`.
* `Handoff` states the recipient's readiness, open questions, blockers, rationale and exact
  document revision. `CanAcceptHandoff` checks readiness and matching review of that revision.
  A newer revision requires a new review. Neither helper grants formal document approval.

Review decisions and handoffs reference documents without re-sharing them, so a reader does not
need owner/steward authority to reply. `Read<T>(artifact, expectedType)` checks type and schema
version before deserialization. Always select artifacts from the expected authenticated speaker
using the coordination transcript, bind them to the expected request/session and exact revision,
and validate their contents. They remain participant-authored data, not trusted authorization.

The game agents retain pitch-specific content and wire types, while using the SDK's document
references, sharing helper, accepted-source lookup and common readiness/acceptance checks.

## Wait without stopping independent work

In a personal to-do callback, read authoritative dependency state and pass observations to
`CollaborationDependencies.WaitFor`. It returns null when every dependency is satisfied, or a
`PersonalTodoResult` that defers only this item through the existing durable scheduler:

```csharp
var waiting = CollaborationDependencies.WaitFor(
    [new CollaborationDependency("requirements-review", requirementsAccepted,
        "Waiting for the requirements review", reviewerId)],
    DateTimeOffset.UtcNow.AddMinutes(5));
if (waiting is not null) return waiting;
// Continue this item now that its dependencies are satisfied.
```

This is a timed recheck, not a new event-subscription service. Persist enough identifiers in the
work item or operating state to re-read the dependency on the next callback. Do not persist an
observed `Satisfied=true` as permanent truth. Where an existing accepted-document, access, or
workforce event is available, its handler can requeue the dependent personal item through the
existing typed API for earlier progress. Other ready work remains independently runnable.

## Track a collaboration with a card

A collaboration that carries real work needs an owner the business can see. Start it, then give it a
card on your own agenda:

```csharp
var session = await context.Platform.Communication.StartBoardCoordinationAsync(request, cancellationToken);
await TrackedCollaboration.QueueCardAsync(context, session,
    new TrackedCollaborationCard("Get the project proposal approved", "Tracks the Producer's proposal.")
    {
        TeamId = teamId
    }, cancellationToken);
```

The card is bound to the exact session and, for a board collaboration, to that board, so it appears
in the board's leadership work and the platform can resume the collaboration through it. Adding is
idempotent per session. In `HandlePersonalTodoAsync`, answer the card from the session:

```csharp
if (TrackedCollaboration.IsTrackingCard(item))
    return await TrackedCollaboration.ReviewAsync(context, item,
        new TrackedCollaborationReview(OutcomeReached: state.ProjectId.HasValue)
        {
            CurrentSessionId = state.ProposalSessionId
        }, cancellationToken);
```

`OutcomeReached` is your own durable fact, such as "the project exists". A completed session is not
the outcome by itself. A stopped session blocks the card with a `CollaborationBlocker`: a reason
code, who owns the next step, what must change, and whether a retry is useful. Agents do not ask a
model for any of these.

In tests, call `runtime.AssertCollaborationsTracked()` after the callbacks under test. It fails when
a chat or board collaboration was started without an owning card. Work-item collaborations are owned
by their ticket and are not checked.

## Permissions, retries, and migration

`ConsultationRouting.Candidates` filters a caller-supplied authorized participant set, excluding self
and unavailable agent runtimes. `SelectAsync` infers who can answer the actual bounded question from
names, expertise and reporting relationships. A suggested capability is a hint, not a recipient ID.
Code binds the returned index, persists that binding before dispatch, and validates current eligibility
on replay. The helper grants no board access. A null choice needs an owned dependency; do not send to
self or invent a participant. Return a platform rejection to inference once before an owned stop.

Declare the existing communication coordination, artifact read/create/revise/submit/decide or
request-access capabilities actually used. Personal work needs the existing personal-todo
capabilities. There are no new blanket collaboration grants; manifest requests never grant
authority. SDK helpers do not bypass host checks or authenticated session routing.

Use stable request keys for each logical effect and a new key for a changed revision/request.
Callbacks are delivered at least once. Cache model decisions before mutations and use expected
revisions when responding or editing. Finalization/turn limits are not implicit acceptance:
return blocked with unresolved questions and resume explicitly when new context is available.

SDK 3.35.0 is additive. Existing domain artifact payloads continue to work. Deploy the matching
Core host for sharing at board/work-item starts; updating an SDK package alone does not deploy
that server behavior. Tests exercise the examples, invalid actions, readiness, and exact-source
lookup without granting external access or invoking a live model.

## Returned proposals and evidence ownership in 5.74.0

Use `ScopedWorkRefinement.CreateRevisionAsync` with the original draft, current findings and
the owner's feedback. Keep the source pins and use one durable key per rejected answer.
The contributor reads the review document through `ScopedWorkRefinement.AnswerAsync`.
Each disposition links to the next task, a retained proposal item, open work, an earlier
finding, a supplied scope decision or the accountable owner. A register never closes findings.
The manager checks the current source, board and candidate again before publication. Stop
at `RefinementRecovery.RevisionLimit` and keep the review available to the responsible owner.

The issued task carries a versioned `EvidenceWriteScope` in its planning constraints.
Headquarters checks the requested edits against open work and verifies actual changes
before publication. Keep active investigations read-only and use temporary storage for
independent checks. The original release still needs verification.

Use `RefinementRecovery.CandidateKey` on eligible work only. Retain estimates while their
inputs remain valid. A completed empty estimate pass cannot cover later additions.
