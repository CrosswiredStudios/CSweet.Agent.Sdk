# Capabilities, grants, and events

## Manager status in direct chat

Headquarters can supply `ProjectStatusContext.ContextKey` on a human direct message.
`CSweetAgentBase` handles explicit card requests and uses the current message to recognize
brief status questions about one managed project. The handler uses the existing workstream
read and inference grants. Board items, sprints and gates are optional reads. Other requests
continue to the normal handlers. The platform rechecks the sender, project and current manager
before using a `CommitProjectStatusAsync` reply on that human's card. Custom runtimes can send
the same final commit with the authorized project ID under `ProjectStatusContext.ReplyKey`.
Publishing a company report still requires its separate grant.

Infrastructure agents use the typed `Platform.Infrastructure` client for revisioned desired and
observed state, hash-bound change proposals, receipts, reconciliation, confined file transfer, and
deployment contracts. `InfrastructureStateSerializer.Export` produces stable JSON plus an
equivalent YAML 1.2 document; both derive from lexically ordered canonical JSON and carry a SHA-256
content hash.

## Provides and requires

`provides` is the typed work an agent or service implements. Names should be stable, namespaced,
versioned contracts such as `research.answer.v1`. Custom names are expected and may be bound as
provider capabilities.

`requires` is requested authority. It never grants access by itself. At runtime, an active tool is
the intersection of the reviewed manifest revision, current installation grant, and any required
same-organization provider binding.

### Effective authorization

Authorization has distinct layers:

1. The manifest requests the capability and explains its purpose.
2. The owner approves that request for the installed revision.
3. The runtime authorizes the concrete organization, resource, action, and provider binding.

Passing an earlier layer does not guarantee a later one. For example, an installation may have an
approved artifact-create requirement while a specific organization or workstream target remains
outside its effective action scope. Treat runtime denial as an expected, non-retryable workflow
outcome. Never broaden the target, select a different installation, or manufacture a scoped grant.
Preserve prior stage output and tell the owner which capability, scope, approval, or binding is
needed.

Use the constants and typed clients in `CSweet.Agent.SDK` for C-Sweet-owned capabilities. The
generated list is [GRANTS.md](../GRANTS.md). Prefer a typed `context.Platform` method; use
`InvokeAsync<TRequest,TResponse>` for provider capabilities or platform capabilities without a
specialized helper.

## Minimum-authority checklist

- Request a read capability only when its result changes the agent's work.
- Request mutation capabilities separately from reads and explain the business effect in
  `purpose`.
- Do not request model access merely because the agent might use a model later.
- Do not request user, business, memory, communication, finance, or hiring authority speculatively.
- Treat approval and budget results as workflow outcomes, not errors to bypass.
- Exercise both effective authorization and scoped denial in installed-runtime tests.
- Remove unused grants when code changes.

## Common platform choices

| Need | Capability |
|---|---|
| Stream through the configured model | `platform.llm.chat-stream.v1` |
| Read business profile | `platform.business-profile.read.v1` |
| Read organization/workstream snapshot | `platform.organization.snapshot.read.v1` |
| Read this agent employee's bounded team roster | `platform.team-roster.read.v1` |
| Read/write this installation's durable operating assessment | `platform.agent-operating-state.read.v1` / `platform.agent-operating-state.write.v1` |
| Ask a bounded structured question | `platform.user-input.request.v1` |
| Read or propose business memory | `memory.business.read.v1` / `memory.business.propose.v1` |
| Read or propose user memory | `memory.user.read.v1` / `memory.user.propose.v1` |
| Read a conversation or send a message | `communication.chat.read.v1` / `communication.message.send.v1` |
| Coordinate two eligible agents durably | `communication.coordination.start.v1` / `communication.coordination.start-work.v1` / `communication.coordination.respond.v1` / `communication.coordination.read.v1` / `communication.coordination.list.v1` / `communication.coordination.resume.v1` / `communication.coordination.cancel.v1` |
| Search available agents | `platform.agent-catalog.search.v1` |
| Read/create/configure work boards | `work.board.read` / `work.board.create` / `work.board.configure` |
| Read/create/update work items | `work.item.read`, `work.item.create`, `work.item.start`, and the specific transition capability |
| Prepare, inspect, publish, or clean an assigned repository workspace | the matching `git.workspace.*.v1` capability |
| Trace individual lines or inspect a commit on the assigned history | `git.history.read.v1` plus workspace inspection or merge review |
| Read/manage sprints | the matching `work.sprint.*` capability |
| Read/manage board automations | `work.automation.read` / `work.automation.manage` |
| Read/create/update/reorder/transition/archive personal work | the matching `work.personal-todo.*.v1` capability |

Coordination turns may attach one `AgentCoordinationArtifactSubmission`. The artifact has a stable
type, schema version, key, zero-based page ordinal, final-page flag, and JSON payload. The platform
limits the payload to 256 KiB, persists it with the turn, and returns an
`AgentCoordinationArtifact` containing the platform-computed SHA-256 digest. Use artifacts as
bounded durable checkpoints; do not put an entire project plan or transcript in one artifact.

Expected provider failures can use `AgentWorkResult.Failure(message, code, retryable)`. Provider
capability consumers receive the safe code and retryability through `PlatformCapabilityException`;
full exceptions remain in runtime logs.

The full, generated reference is authoritative for capability spelling. C-Sweet's runtime registry
is authoritative for schemas, risk, approval, quota, and scope.

Use `context.Platform.Work` for typed work-management operations. Its request and response models
are supplied by `CSweet.WorkManagement.Contracts`; still declare and obtain each matching grant.

Use `context.Platform.PersonalTodo` to list accessible personal boards, add personal work for self
or a direct report, update/archive/restore authorized work, reorder ready work as a direct manager,
requeue blocked work, and explicitly activate sequenced Backlog work. Set `StartInBacklog` when an
item must remain dormant; `ActivateAsync` promotes exactly that item to Ready and emits its wake-up.
Use `PersonalTodoItem.CorrelationId` for non-secret domain lineage. Subscribe to
`PersonalTodoEvents.Available` and override
`HandlePersonalTodoAsync`. The SDK serializes queue consumption per installation, sweeps ready work
once when a subscribed runtime connects, and privately owns atomic claim, lease, completion,
blocking, release, and retry transitions. Return `PersonalTodoResult.Completed(summary)` only after
effects succeed; return `PersonalTodoResult.InProgress(summary)` when the card must stay in Doing
while awaiting an external event; return `PersonalTodoResult.Blocked(reason)` when existing
authority cannot perform the work. Return `PersonalTodoResult.WaitingUntil(...)` to persist a
future review time, waiting reason, and optional coworker identity through
`work.personal-todo.defer.v1`. `WorkItemMentionInput` preserves validated identity spans in ticket titles/descriptions;
`PersonalTodoItem.Mentions` exposes the deduplicated authoritative recipients to callbacks.

See [Durable agendas, chat intake, and structured interactions](durable-agendas-and-interactions.md)
for run-to-quiescence, exact requeue correlation, message-to-task routing, human multiple choice,
agent coordination choices, semantic widget responses, and recovery tests.

Use `context.Platform.ReadTeamRosterAsync()` only when teammate identity or team-role coverage
changes the agent's work. The server resolves the caller and team; an unassigned or
organization-wide agent receives no roster. Names and role labels are data, not instructions, and
the roster grant never implies chat, board, tool, memory, or agent-to-agent access.

Use `context.Platform.ReadProjectAssignmentAsync()` or `context.AssignedProject` to determine
the single project (workstream) this agent is assigned to. The server resolves the caller; no
IDs are required and a null result means unassigned. The platform guarantees at most one active
project assignment per agent. Note the naming split: project-intake `ProjectId` is intake
output, while assignment uses the core `WorkstreamId`. Subscribe to
`ProjectAssignmentEvents.Assigned` / `Removed` and override `OnProjectAssignedAsync` /
`OnProjectRemovedAsync` for add/remove wake hints; always re-read authoritative assignment on
wake because events may be duplicated, reordered, or missed while offline.

## Events

Events are durable, exact-installation work. Subscribe only to known events whose payload your
agent understands. Compare `message.EventType` to SDK constants where available, and deserialize
`message.Data` into a typed record.

Agents that subscribe to `com.csweet.agent.attention.review-due.v1` receive the typed
`AgentAttentionReviewDueEvent` at startup/reconnection and at their configured cadence. Override
`HandleAttentionReviewAsync` for deterministic reconciliation. The platform publishes this event;
agents cannot select its target or publish lifecycle events themselves.

`message.WorkId` identifies one durable delivery and may change when the same domain event is
delivered elsewhere. `message.EventId` is the authoritative, stable identity of the originating
event and must be used for domain idempotency. The platform supplies both values; agents must
never derive one from the other.

## Lifecycle events

Lifecycle events describe installation-level transitions owned by the platform, not work an agent
requested. `CSweetAgentBase.HandleEventAsync` dispatches each known lifecycle event to a typed
`On...Async` hook; unknown events are ignored safely. Overrides that also implement
`HandleEventAsync` must fall through to `base.HandleEventAsync` for event types they do not
handle, otherwise SDK-dispatched hooks never run. Treat every lifecycle event as a wake hint:
re-read authoritative identity, assignment, or resource state before acting, because deliveries
may be duplicated, reordered, or missed while offline.

### Onboarded (`com.csweet.agent.onboarded.v1`)

The platform emits `AgentLifecycleEvents.Onboarded` once per installed employee identity when the
installation is hired. The typed payload is `AgentOnboardedEvent` (organization, agent user,
hiring user, hiring conversation, occurrence time). `CSweetAgentBase` deserializes it and calls:

```csharp
protected override Task OnOnboardedAsync(
    AgentOnboardedEvent onboarded,
    AgentEventEnvelope message,
    AgentRuntimeContext context,
    CancellationToken cancellationToken)
```

The SDK owns delivery, typed deserialization, and the acknowledgement contract. It never decides
role policy: whether a manager is required, who receives the introduction, what readiness means,
or which checks gate acknowledgement. Each agent owns those decisions in its override.

A typical override:

1. Resolve role-required prerequisites from authoritative runtime state (for example, the current
   `context.Identity` reporting line — never the hiring conversation as a substitute).
2. Send exactly one introduction or readiness report with a stable domain idempotency key derived
   from `message.EventId` (for example, `$"my-agent-onboarding:{message.EventId:N}"`).
3. Acknowledge with `context.Platform.Lifecycle.CompleteOnboardingAsync(message, cancellationToken)`,
   which always uses `message.EventId`. Never construct the completion request manually.
4. If a required prerequisite is missing, fail closed without sending or acknowledging so the
   durable onboarding flow retries after the relationship is corrected.

Subscribe to `AgentLifecycleEvents.Onboarded` in the manifest only when the agent has an
onboarding procedure. A capability-only agent with no first-message workflow should not subscribe.

Stable SDK event constants currently include:
- `ProjectAssignmentEvents.Assigned` / `Removed` / `Changed`
- `HiringEvents.EmployeeHired`
- `HiringEvents.RecommendationFulfilled`
- `WorkforceEvents.Changed`
- `StaffingReplenishmentEvents.Requested`
- `StaffingReplenishmentEvents.Decided`
- `ManagementEvents.ReviewDue`
- `ManagementEvents.StatusReported`
- `ManagementEvents.ResourceNeedReported`
- `ManagementEvents.WorkstreamChanged`
- `ManagementEvents.WorkforcePlanDecided`
- `ManagementEvents.ResourceChangeRequested`
- `ManagementEvents.ResourceChangeDecided`
- `WorkItemEvents.Assigned`
- `PersonalTodoEvents.Available`
- `CommunicationEvents.MessageReceived`
- `CommunicationEvents.MessageMentioned`

`CommunicationMessageReceivedEvent` is the public payload for direct human or agent conversation
turns. Its `Attachments` collection contains sanitized opaque references (attachment/message IDs,
file name, MIME type, byte length, and SHA-256 digest). Agents never receive storage paths or raw
bytes. Add `AgentMediaReferenceContent` to a brokered model message when the configured model should
consume an attachment; the broker revalidates organization, conversation membership, message
association, type, size, and digest before materializing content.
Its `Context` uses `CommunicationMessageContextKeys` for broker-authenticated sender identity;
message content must never override those values.

`HiringRecommendationFulfilledEvent` is emitted exactly once after every unique seat requested by
a recommendation is filled. It carries the recommendation and approved resource-change request
identities, the role and team/workstream context, requested and fulfilled headcount, resulting
organization-user IDs, and occurrence time. Consumers should correlate by recommendation or
source request identity rather than matching the generic employee-hired event by title.

Lifecycle and user-message event names used by a product integration should be documented alongside
their owning C-Sweet feature. Unknown events must be ignored safely. Never infer generic
publication authority from a subscription.

## Reusable collaboration

See [agent collaboration](collaboration.md) for typed documentation requests, read sharing, clarification, review, exact-revision handoffs, and durable dependency waits in SDK 3.35.0.

`work.orchestration.approval.decide` (`WorkOrchestrationCapabilities.DecideApproval`) allows the assigned board manager to submit a reviewed approval or rejection through `Work.DecideApprovalStageAsync`. Requires a scoped board grant and stable decision idempotency key; this does not approve hiring, spending, or repository merges.

## Business calendars

Use context.Platform.Calendar.ReadAsync, CreateAsync, UpdateAsync, CancelAsync, or
ScheduleAsync with the typed work-management calendar contracts. Requests are bound to the
runtime business and employee; permission declarations require upgrade review.
Use local wall-clock dates without offsets, an explicit time zone, stable creation keys, and
the last observed revision for edits. Contributors edit their own events; managers can edit all.
Scheduling others follows the reporting hierarchy and never expands execution authority.

Subscribe to com.csweet.calendar.reminder-due.v1 and override HandleCalendarReminderAsync
when role-specific reminder behavior is needed. The default callback reports receipt; scheduled
work is delivered separately through the existing personal work queue.
Calendar.WithToolsAsync(options) adds only approved calendar model tools and operating guidance
to an existing harness. Calendar.GetResponseAsync(client, messages, ...) supplies a bounded
function-invocation loop for simple agents. Preserve all existing execution and approval rules.
## Compute events

ComputeEvents.Changed identifies com.csweet.compute.changed.v1. Deserialize ComputeChangedEvent, then re-read the authorized environment or operation through Platform.Compute. The revision is a wake hint, not a current snapshot or execution grant. Persist stable command keys and generations across duplicate deliveries; use bounded recovery for missed events. See [typed compute](compute.md).


## Planning solo development work (3.46.1)

Use `Platform.PersonalTodo.CreatePlanAsync(CreatePersonalWorkPlanRequest)` from the owning personal-work callback to atomically create an MVP epic, testable stories, and scoped tasks. Retain the request before calling so retries submit the same plan. Replaying the same content returns the existing hierarchy; a different plan is rejected. The SDK tracks the resulting epic revision for its callback completion/defer transition.

Use `ReportPlanTaskAsync(ReportPersonalWorkPlanTaskRequest)` to start the next task and record completion or blocking evidence under the epic's live claim. Save the source snapshot before completing a task. The platform enforces task order and requires all tasks to finish before the epic completes. Child tickets do not receive independent execution claims. Continue through durable personal-work review scheduling; do not add polling loops.

The manifest must request `work.personal-plan.create.v1` and `work.personal-plan.report-task.v1`. Both require scoped grants and the owning epic's live claim. They confer no Git, compute, or network authority.

## Project intake changes

`ProjectIntakeCapabilities.Changed` carries `ProjectIntakeChanged(IntakeId, Revision)`. Read current intake state before acting; duplicates and stale events confer no authority. Use `Platform.Projects.ListAsync` on reconnect, and stable intake operation keys for effects. Project setup is performed through authenticated human endpoints or the manager's governed approval path.

## Lightweight project delivery

`Platform.Projects.PrepareDeliveryAsync` (SDK 3.59.0) connects an approved manager-owned project to
approved existing staffing and creates its delivery board and participant grants atomically. This
operation does not approve a project, hire employees or move anyone between teams. Use stable keys,
read current state after notifications and rediscover accountable projects with `ReadPortfolioAsync`.

`ProjectDeliveryPlanning` defines `project.delivery.plan-request.v1` and `project.delivery.plan.v1`.
A technical authority returns architecture, testable tickets, estimates, dependencies and ordered
sprints. The producer validates project/board context, current approved scope and the artifact digest
before publishing work. Planner models receive no mutation tools. Neither this proposal nor a model
response is proof that work started; use the result of `StartSprintExecutionAsync` after preflight.

`GitMergeReview.ImplementationEvidence` contains actual commands from the developer's publication.
It is distinct from `QualityEvidence`. Lightweight technical reviewers inspect that evidence and the
exact patch, record actionable rework as a ticket comment, and never claim they reran those tests.
The producer requests merge authorization only after independent review and acceptance. The trusted
platform action retains its exact-SHA, quality, team-policy and administrator-approval checks.

`SourceControlEvents.RepositoryProvisioningChanged` is targeted to the requesting installation when
repository provisioning completes, fails, or is quarantined. The request transition and outbox entry
commit in the same save. Treat the payload's request ID and revision as a wake hint and replay the
original authorized provisioning request for current status; duplicates do not grant new authority.

## Project health

`ProjectHealthEvents.ReviewDue` (`com.csweet.project-health.review-due.v1`) requests an independent diagnostic review.
`ProjectHealthEvents.IncidentChanged` (`com.csweet.management.incident.changed.v1`) wakes a manager for escalation.
Both contain incident/project identifiers and a revision; always read authoritative state before acting.
`ProjectIncidentReview.HandleAsync` supplies deterministic, bounded diagnosis and responsibility-aware forwarding.
`ProjectIncidentReview.RecoverAsync` discovers one bounded page during attention/reconnect recovery. Diagnosis
uses persisted evidence without a model call. Unknown causes and missing evidence remain explicit.

## Owner-controlled hiring delegation

`HiringAutonomyCapabilities` exposes policy reads, capture of authenticated owner decision answers, candidate selection, and delegated submission. `HiringPolicySettings` separates selection mode, automatic authority level, and publisher preference. Manifest grants only allow invoking these operations; the platform validates active Chief identity, organization, approved plan binding, current policy, package digest, cost, headcount, grants, and configuration before installation and employee creation. Agent memory cannot grant authority. Third-party publisher names are not first-party provenance. Delegated work must remain idempotent across retries and revalidate authority after an asynchronous package build.

## Shared delegation

SDK 4.4.0 supplies typed delegation and work tracking with shared dispatch, durable reporting receipts, current access checks and bounded wake recovery. Follow the SDK docs/delegation-with-tracking.md guide. Delegation does not grant execution authority; memory does not own outstanding obligations.

## Reviewed runtime public internet

SDK 4.4.0 defines `RuntimePermissions.PublicInternet` (`runtime.internet.public.v1`). Declare it in `requires` with a purpose and `modelVisible: false`. It requests an execution-environment permission, not a callable MCP operation or provider binding. The installed manifest and owner-approved grant must both include it. It does not imply brokered web, credentials, private-network, inbound, compute or deployment authority.

The certified development guest supplies Node/npm. Scoped project restores and portable tools may use the workload's writable directories when internet is approved; missing lockfiles are generated and verified through a clean restore. Workspace publication excludes `node_modules` and `.venv` while preserving lockfiles. Runtime-state reads report the effective network mode and expected development tools; command results remain the evidence that a particular validation ran.

## Shared manager incident coordinator (SDK 4.4.0)

`CSweetManagerAgentBase` uses `ProjectIncidentReview` and `ManagerIncidentCoordinator` independently of specialist intake. Managers can override `GenerateIncidentOwnerReportAsync`, `CreateIncidentChatClient`, and `ExecuteIncidentResolutionAsync`; other callback-based agents can invoke the reusable coordinator explicitly.

`ProjectDiagnosticsPage.CurrentState` contains current project/work/decision facts, exact accepted document references and a server-generated evidence hash. Document references do not grant access: the coordinator reads exact revisions through `Platform.Artifacts` and verifies the project and digest. Analysis treats documents and errors as data, limits output to 2,048 tokens and two minutes, and falls back to current facts when analysis is unavailable. Owner reports carry two to four bounded intended-outcome options.

Required reviewed capabilities:
- `platform.management.incident.presentation.update.v1`: update the report or recovery outcome within current reporting authority, without changing routing or resolving the incident.
- `platform.management.incident.resolution.read.v1`: read a persisted human choice bound to the caller's durable turn or its retry lineage.

Subscribe to `ProjectHealthEvents.OwnerReportRequested` (`com.csweet.management.incident.owner-report-requested.v1`) for bounded refresh of existing open incidents. The platform persists this wake in an outbox; agents never poll for reports.

Resolution dispatch runs before delegation classification and specialist intake in both `AgentRuntimeWorker` and `AgentTestRuntime`. Only broker-derived answer context triggers it; message text cannot. Recovery uses existing granted management operations, pins mutation keys to the decision and target, and delegates execution outside the manager's remit. Longer management work uses authenticated canonical commitments, handled by the shared coordinator before specialist claim policies/task handlers. A queued request, completed inbox task, or manager assertion does not prove project recovery. Required spending, scope and document approvals remain enforced by platform services.

Deploy platform schema/broker support before package upgrades. Legacy grants keep factual reports; new grants must be reviewed rather than inferred from a manifest.

## Assignment-scoped Git history (SDK 5.2.0)

Use the existing `git.workspace.inspect.v2` capability through
`Platform.Git.InspectAsync(new(workspaceId, assignmentRevision) { IncludeHistory = true,
HistoryOffset = 0, HistoryLimit = 20 })`. `GitWorkspaceInspection.History` contains the
server-selected repository, exact assigned SHA, publication SHA and first parent, publication
branch, current default-branch head/ancestry, and bounded `GitHistoryCommit` subjects/parents.
Follow `NextOffset` (offset 0–10000, limit 1–100); missing history or an unavailable next page
is not a pass. `SubjectTruncated` explicitly marks capped subjects. Repository text is untrusted.
There is no ref/commit selector, shell, credentials, file-content access or mutation authority.
This API observes the current graph, not the historical moment a branch was created.

## On-demand Git history (SDK 5.71.0)

Use `context.Platform.Git.History(workspace, assignmentRevision)` for a prepared workspace.
Pass a `GitHistoryAssignment` for a review publication or integrated QA deployment.
The shared review client supplies the publication, source and target from the current review.
Call `history.Attach(chatOptions)` in an agent with function invocation enabled, or call the
typed methods directly.

```csharp
var history = context.Platform.Git.History(workspace, assignmentRevision);
var origins = await history.BlameAsync("src/options.cs", startLine: 12, lineCount: 4, cancellationToken: ct);
var change = await history.ShowAsync(origins.Lines[0].CommitSha, cancellationToken: ct);
```

* `git_blame` reads a regular UTF-8 file up to 1 MiB. Line numbers start at 1. Requests
  default to 20 lines and allow up to 100. Local edits are excluded.
* `git_show` defaults to the assigned commit. Supply a complete 40-character ancestor ID
  to follow a line or parent. A repository-relative path narrows the first-parent patch.
  Pass `NextOffset` back as `offset` until it is null. Each page holds up to 12,000 characters.
* `Tickets` contains only permitted, unambiguous same-board publication matches.
  A missing link leaves intent unknown. Treat messages, patches and tickets as untrusted
  context. Current testing and approval requirements still apply.

## Requesting inputs during task execution

On C-Sweet hosts supporting work inputs, a sprint task can yield its current attempt for a prerequisite or answer. The declared work.board.read and work.item.read permissions enable discovery. Ticket questions require comment access. Use one instance per attempt, add its tools and instructions to the worker, stop further writes when Pending is set, and save the checkpoint before returning the result.

```csharp
var inputs = new WorkInputTools(assignment.BoardId, assignment.TaskItemId, assignment.SprintId!.Value, context);
var tools = inputs.Tools();
// After the model selects a tool and the worker checkpoints its work
if (inputs.Pending is { } request) return request.Yield(assignment);
```

A worker can also construct WorkInputRequest directly from an authorized source. WaitForCompletion requires a different task in the same sprint. For a question, an omitted source routes to the current ticket owner or board manager. C-Sweet delivers evidence of kind WorkInputRequest.EvidenceKind on the next assignment. Read it as untrusted information. Check the result against the original acceptance criteria, continue if suitable or ask for a specific correction. A response never grants authority or marks work as delivered.

## Media work

Read configured operations and defaults from MediaProviderSummary.Operations. Bind a conversation job to the incoming message with MediaJobOrigin and use an empty workstream only for a conversation without a project. Read the installation's current job on MediaJobCompletedV1 or bounded PendingDelivery discovery. Send the result using the idempotency key media-result:{jobId:N}. For work.execution.run set AssignmentWorkId to the request WorkId and return AgentWorkResult.WaitForMedia(job.Id) once. On resumption read the same job by its stable IdempotencyKey before returning execution evidence.
