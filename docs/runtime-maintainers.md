# Runtime maintainer guide

### Incremental decisions in 5.85.0

Run `DecisionBatches.ResolveBoundAsync` under the accountable owner's operating state.
Use the same occurrence across restarts, collaborators and batch sizes. Give each
item a stable local reference and bind it to the relevant scope, evidence revisions,
available options and validation policy with `AgentOperatingStateKey.Create`.
Shared evidence belongs in every input that consumes it. Reordering an array
must preserve the references. Keep the original occurrence for repairs. A new
scheduled report uses a new occurrence even when some source values match.

Send only requested items to contributors. Validate by reference and recheck the
combined result against current authority before applying a command. The journal
reserves calls before dispatch. An interruption consumes a slot. A changed
candidate for an unresolved item remains a repair. Route an exhausted gap to
the authorized owner and retain the journal. Never infer approval or a command
receipt from a saved decision. Existing `ResolveAsync` callers can still read
v1 snapshots under their original input scope and batch layout.

### Deployment prerequisites

For SDK 5.85.0, deploy platform validation of complete document amendments and scoped retry
recommendations before activating writers. Keep existing contribution artifacts readable. When
a manager has requested retry advice, check the current attempt, assignment and planning revision,
the session key, and the target's latest completed turn. Preserve accepted retry receipts on replay.
An older peer's free-form answer requires a current recommendation before a new scoped retry.
See [agent collaboration](collaboration.md) for the public contract.

Deploy Headquarters support for [ticket collaboration](collaboration.md) before enabling the SDK 5.85.0 participants. The runtime scopes the directory to a single task delivery and leaves explicit model capability lists unchanged. Preserve the original question correlation and idempotency keys across restarts. The dispatcher handles directed consultations before role callbacks, while other discussion events keep their previous delivery path.

For SDK 5.74.0 collection handoffs, deploy Headquarters collection sharing before enabling senders. Preserve explicit document grants and version checks. See [collaboration](collaboration.md).

Keep `git.history.read.v1` hidden in the platform tool catalog. `GitHistoryTools` exposes
only `git_blame` and `git_show` to the model. Bind the work item, revision and expected
snapshot in code. The broker rechecks grants and the active source on every call, including
page continuations. Refresh the assignment when its snapshot changes. Preserve the bounded
function loop and the review response format. Automatic conflict context is independent.

For `platform.workstream.lifecycle.advance.v1`, resolve the manager from the authenticated installation. A retry must preserve the command key, project and gate revisions and proof. On conflict, refresh the authorized portfolio. Gate and workstream events are discovery hints.

## Attachment extraction

`AgentAttachmentRequest.ExtractAsync<T>` builds a fresh tool-free request through `PlatformChatClient`. It uses the event's turn, conversation and profile with an opaque media reference. Keep the user prompt free of conversation history. Preserve broker validation of the message, media digest, content type and length. Exercise the contract with `AgentAttachmentRequestTests` and the host's attachment resolution tests.

The runtime owns callback lifetimes, transport, work leases, and recovery. Use the [authoring guide](creating-an-agent.md) for the public callback API.

## Coordination artifact size

`AgentCoordinationArtifactSubmission.FitsPayloadLimit()` measures the UTF-8 bytes of the serialized JSON payload, including quotes and escape sequences. The dispatcher and coordination service accept exactly `MaximumPayloadBytes` (1 MiB) and reject larger artifacts before submitting or storing the turn.

## Work recovery and review

SDK 5.38.0 `WorkAvailabilityContext` reads authorized work/calendar observations and attributes them to the assessed owner. Observations and inspection windows are not allocations. Capacity is an inference-authored offer; null and zero have different meanings. Estimate cache keys bind the assessment contract and stable availability basis. Bookkeeping for the same board does not create independent demand or invalidate its own offer. SDK 5.36.0 dispatches `WorkContributionLinks` repair commitments before role-specific personal work.
Associations bind source collaboration, current author evidence and destination. Source invalidation
blocks use; only display-write failures are separated from substantive assessment. Requirement
follow-through reads the current decision before each tool dispatch and uses only discovered granted
tools. Its durable receipt records actions, not readiness. Business evaluators must independently
verify changed resources and accepted requirements before advancing affected work.

`AggregateSourceReview` partitions large aggregate source inputs before criterion assessment. `DeliveryScopeReview` removes duplicate document bodies and transient prior outcomes, supplies source inspection evidence to the criterion and consistency steps, and retains all source findings. Inspection checkpoints bind exact source/planning identities and are authorized again before reuse and persistence. This bounds request input without reducing the 128k output allowance or treating summaries as test execution.

In SDK 5.34.0, `ManagerWorkRecovery` consumes public current-operation facts before optional model
assessment. The host owns `IWorkRecoveryAuthorizationPolicy`; an agent cannot supply a verdict.
Keep the original current-state reads, mutation authorization and idempotency checks after every
wake. `WorkIssueContributions` is an optional wrapper over public proposal/owner-decision commands,
and `ScopedWorkRefinement` is an optional public coordination convention. Neither depends on
private persona names or shared inheritance. Preserve public tracking purpose metadata and legacy
prefix compatibility when recovering older cards.

SDK 5.33.0 dispatches `ManagerWorkRecovery` before manager-specific personal-work claim policies and
handlers. Reconnect/attention discovery and subscribed mention wakes create durable current-reporting
commitments; notification contents never authorize retries. See [manager agents](manager-agents.md)
for the assessment hook, retained command replay, revision checks and recovery-versus-delivery boundary.

## Runtime Git access (5.17.0)

`AgentGitForwarder` is an `HttpListener` on `http://127.0.0.1:{ephemeral port}/`. It exists because the guest
broker proxy is a Unix socket and git cannot be pointed at one by a URL. `McpAgentRuntimeClient.OpenGitRemote`
starts one forwarder per runtime client on first use and disposes it with the client. The scoped tool invokers
pass `IAgentGitRemote` through, and the work-scoped one refuses it once its work flow has closed.

`PlatformGitWorkspaceRemote.cs` holds the public calls. `CloneAsync` runs `git init`, `remote add`, `fetch`, then
checks out `origin/{branch}` when the platform already has the work branch and the base commit otherwise. It
writes `.csweet/`, `node_modules/` and `.venv/` to `.git/info/exclude` and uses the same
`.csweet/runtime-workspace.txt` identity receipt as `MaterializeAsync`. Each network call resets the remote URL
first, because the forwarder port changes when the agent process restarts. `GitProcess` runs git without a
shell, with stdin closed and output capped at 64 KiB per stream. The forwarder secret is passed only to the
commands that reach the remote.

5.18.0 added `PublishGitWorkspaceRequest.PushedCommitSha`. 5.19.0 added `PushCheckpointAsync` and the resume
state on `CloneAsync`; both call `git.workspace.sync.v1` with no archive, using the directions `checkpoint`
(with `GitWorkspaceSyncRequest.PushedCommitSha`) and `resume`. The checkpoint receipt digest is the pushed
commit, so `WorkloadResourceRequest` is unchanged.

5.20.0 routes the snapshot calls to Git. `UsesGit` decides: the workspace must name a branch and the transport
must open a Git remote; an existing local directory decides the mode by whether it holds `.git`.
`MaterializeAsync` calls `CloneAsync`; `UploadCheckpointAsync` calls `PushCheckpointAsync` with a fixed message and
the author from `AgentGitRemoteAccess` (the session's employee identity, sanitized); `InspectAsync` and
`PublishAsync` add the local `HEAD` as `PushedCommitSha` when a clone exists for the workspace.

Flow: git -> forwarder (secret header, fixed route shapes, bounded body) -> `IAgentGitTransport.ExchangeGitAsync`
(`McpAgentRuntimeClient.Git.cs`: session renewal, bearer token, `Mcp-Session-Id`, request resolved against the
`McpEndpoint` origin, capability request timeout) -> guest broker proxy (purpose `git.runtime`) -> platform.

- `AgentGitRoutes` holds the route shapes, the body limit and the relayed request headers. Keep it identical to
  `GuestLocalBrokerProxy.IsGitEndpoint` in CSweet.Office and the platform's AgentHost broker handler.
- `RemoteUrl(workspaceId, assignmentRevision)` is the remote to give git. `GitEnvironment()` is the environment
  for a git child process: `http.extraHeader` with the forwarder secret, `NO_PROXY` for the loopback address, and
  `GIT_TERMINAL_PROMPT=0`. It relies on `GIT_CONFIG_COUNT`, so git 2.31 or later.
- Responses relay the platform status, `Content-Type` and body. A platform refusal therefore reaches git as
  the platform wrote it. A transport failure is `502`.
- Exchanges are buffered. Streaming for packs above the limit is not implemented on any hop.

Tests: `AgentGitForwarderTests`, `McpAgentRuntimeClientGitTests`.

## Enterprise plugin account declarations (5.5.1)

`ConnectorContractValidator` includes `PluginAccountContractValidator`. Mirror the `accounts`
DTO in host contracts and use the shared validator when importing and executing. The JSON
schema and typed DTOs reject remote/executable UI extensions. Deploy protocol 2.4 only after
enterprise account/resource storage, per-business grants, per-consumer bindings, OAuth context
and every broker path enforce those identities and revisions. Merely accepting the manifest
version is unsafe. Legacy organization connectors remain supported separately.

Persist setup per connection attempt, not on the shared installation. Discover through the
declared read-only bootstrap operation with bounded pagination. Filter business views before
serializing counts/names. Bind approval to the reviewed package digest and profile, never just
a claimed publisher. Disconnect must fence all consumers before durable revocation/purge;
local business-grant revocation must not revoke a shared provider authorization.

## Chief leadership contract (5.4.0)

Deploy Core's additive leadership tables and AgentHost's five hidden leadership handlers before
requiring the new grants in Chief. `PlatformChiefLeadershipClient` forwards stable operation keys,
expected focus/assessment revisions and input fingerprints. Reads support bounded continuation by
assessment identity. Core derives organization/installation scope from the authenticated session;
only the active assigned Chief may use this surface. Decision text is a wake hint. Native answer
identity and an authenticated owner turn establish consent. Assessments never widen hiring authority.
Treat `ChiefLeadershipCapabilities.Changed` as a wake hint and read current state before acting.
Platform proactive execution defaults off. Pause for rollback and retain unresolved records.

## Operating-state contract (5.3.1)

Use `AgentOperatingStateValidation.ReadInputSchema` and `WriteInputSchema` in `McpToolCatalog` and
the same typed `Validate` methods in `PluginOperationsCapabilityHandler`. `PlatformCapabilityClient`
and `AgentTestRuntime` validate operating-state input too. Never relax production-only bounds to
compensate for a test fake that accepts arbitrary identifiers. `AgentOperatingStateKey.Create`
hashes structured identities beneath a bounded scope; generated keys do not grant resource access.
The hidden tool pattern uses the platform's .NET nonbacktracking regex engine and absolute end
anchoring to reject trailing newlines. Shared limits do not widen existing state or its authority.

## Assignment Git history (5.2.0)

Deploy the compatible Core, AgentHost and GitHost history routes before installing consumers.
`PlatformGitWorkspaceClient.InspectAsync` forwards optional `IncludeHistory`, `HistoryOffset`
and `HistoryLimit` through the existing inspection grant. Core selects the current workspace SHA
and latest non-superseded publication for the same ticket/revision; no caller-selected ref or
repository is accepted. `AssignmentGitHistory` reads native commit objects, unshallows authorized
GitHub caches when necessary, and never pushes. Existing Git process cancellation/deadlines apply.
An incomplete fetch is a blocker, not complete evidence. Follow `NextOffset` within the bounded
offset ceiling; a further unavailable page leaves the criterion unverified.

History does not repair existing commit subjects. New platform initialization, candidate and merge
commits use conventional subjects; old authenticated merge receipts remain replayable. Source
authors, not QA, create task commits. QA retains read-only evidence in its execution journal and
must not infer that default-branch ancestry proves when a feature branch was created.

## Private engine checkpoints and research (5.1.0)

`PlatformExecutionCheckpointClient` keeps private engine archives separate from publishable Git
snapshots. `ExecutionCheckpointStore` in Core uses immutable protected blobs and the existing
revision-controlled `PluginOperationalState` metadata table. No metadata schema migration is needed.
Writes serialize with `RuntimeCheckpointGate`; reads and writes require a current work lease and
source-assignment authorization. Transfers larger than 4 MiB use independently authorized chunks,
then an atomic manifest commit. Restoration verifies revision and digests; partial staging is never
a resume point. Cleanup retains referenced generations and reclaims abandoned transfers after a grace period.

`PlatformResearchClient` routes search to configured SearXNG and page reading through the existing
public web proxy. Research grants do not replace the reviewed `web.fetch.v1`/network policy.
No provider credential or internal search-service address enters the agent API.

`DeliveryComputeTest` persists its network choice before provisioning: new Node candidates request `outboundOnly` and normal `npm ci`; retained legacy operations keep their exact recorded terms. Missing network authority produces an explicit wait. `DeliveryNodeDependencies.LockfileHash` pins the actual lockfile without enumerating registry tarballs in the networked path. `ValidationScript` keeps verbose npm logs inside the guest and returns a bounded failure tail or the final HTTP marker, preventing successful readiness evidence from being lost to output truncation. Unknown operations still require explicit recovery; they are never silently rerun.

`DeliveryScopeReview` uses `TechnicalReviewJson` for strict bounded correction and rechecks the current stage by its exact ID after generation. Failed schema validation is a processor failure, not product QA evidence. The platform may authorize an owner to restart only a failed technical/manager processor with no open findings and no finding resolutions; the restart requires fresh independent review and never records acceptance.

## Internal progressive promotion (SDK 5.0.4)

Compute generation advances for every accepted workload. `DeliveryComputeTest` reconciles pending requests against their own returned generation before comparing current state; it never replays with a newly read expected generation. Publication terms are saved before submission. Lost command/publication responses reuse exact idempotent requests, while unknown results and unrelated generation changes stop readiness. Final evidence uses the publication generation; the host verifies validation immediately preceded publication without an intervening command or lifecycle action.

`AggregateReviewChunks` saves two-criterion assessments through the existing typed operating-state client, keyed by complete review identity and chunk index. Resume uses the authoritative saved result; conflicting replay payloads stop processing. Progress distinguishes criterion assessment from final whole-candidate consistency. `DeliveryScopeReview` reauthorizes at every boundary; the platform's configured output budget remains authoritative and is not reduced by chunking.

`HierarchicalProjectDelivery.PrepareIncrementAsync` chooses `csweet/integration/<project-id>`; it cannot grant branch access. Deploy the platform's `WorkDeliveryService.ValidateBranchesAsync`, integration provisioning and final-release obligation checks before installing this SDK's progressive manager consumers. The host checks exact scope/candidate/principals as before. Events only wake current-state reconciliation. The owner amendment operation creates fresh aggregate executions and supersedes historical findings as a scope change; it never supplies passing QA or acceptance.

## Checkpointed resource handoff (SDK 5.0.4)

`AgentWorkLease.Resources` is a server snapshot, not allocation authority. Agents upload
safe source with `PlatformGitWorkspaceClient.UploadCheckpointAsync` and yield
`AgentWorkResult.ResourceHandoff`. `AgentRuntimeWorker` also handles
`WorkloadResourceHandoffException`; personal claims remain attached to the exact original
root across replacement. The host owns current-lease, grant-revision, checkpoint, policy,
fencing, capacity and idempotency checks. Duplicate events are wake hints. Agents must not
poll or attempt provider resize directly. SDK cancellation and renewal cleanup are bounded.

`WorkspaceResumeSummary` is context only. Current-source executed receipts must gate
publication. Git snapshots prune dependency/metadata directories before traversal and do
not turn those directories into cross-VM caches. `ProjectIncidentReview` refreshes stale
manager revision/evidence once; it does not retry revoked authority or invent success.


## Work heartbeat transport recovery (SDK 4.4.1)

`McpAgentRuntimeClient.SendAsync` retries the same `csweet/work/renew` envelope after
a connection interruption or HTTP 502/503/504, at most three attempts within the existing
control-request timeout. Work/attempt/token identity stays unchanged. Exhaustion still
cancels work through `AgentRuntimeWorker.RenewLeaseAsync`; denied, expired or revoked
authority is not recovered by retry. Cancellation interrupts the backoff. Arbitrary
capability mutations and session token rotation remain outside this replay policy.

## Aggregate evidence and source transfers (SDK 5.74.0)

`SharedObservation.Consolidate` groups only single, complete generated Markdown observation blocks with matching lengths and SHA-256. The reviewer inspects one full copy, each distinct prefix and suffix, and the mapping for every duplicate. Unmarked, ambiguous and changed inputs retain ordinary coverage. `AggregateSourceReview` uses a distinct checkpoint policy for consolidated partitions. Original artifacts are unchanged.

`PlatformWorkClient.ReadDeliveryEvidenceAsync` verifies contiguous archive pages from Work Management 5.29.0 and accepts an older host's complete response. See [compute](compute.md) for the independent resumable transfer to the guest.

## Release build-readiness (SDK 3.64.1)

`CSweetAgentBase.ExecuteCapabilityAsync` routes V2 aggregate work and the explicit
`DeliveryBuildReadiness.ExecutionCapability` to the agent's scoped callback. The latter rejects
Task/non-build assignments. `HierarchicalProjectDelivery.SelectBuildReadinessRole` only selects
fallback developers/directors advertising both stage support and V2; legacy release specialists
remain eligible. `DeliveryBuildReadiness.ExecuteAsync` uses authoritative stage identity and
candidate-bound certified build recipes with stable per-execution/repository/digest keys.
Pending build IDs return `awaiting-build` for durable host reconciliation; they do not create
agent polling loops. A successful build supplies build evidence only, never product acceptance.

## Work callback lifetime (SDK 3.59.1)

`AgentRuntimeWorker.ProcessLeaseAsync` creates a separate `PlatformCapabilityClient` through
`InferenceExecutionScope.BindPlatform`. `WorkScopedToolInvoker` binds tool invocation, descriptor
lookup and model streaming to that scope. `WorkScopedProgressReporter` binds agent progress and turn-stream writers to the same lifetime. `RequireActive` rejects closed/cancelled scopes with
`agent.context_ended` and cross-callback use with `agent.context_mismatch`, both nonretryable.
`AgentPlatformAccessor.Current` selects the bound client in a work flow. Activation/connected
services retain their session client; they do not acquire a work lease through this mechanism.

Close the scope before sending completion/failure acknowledgements, and also in cleanup. Closing
cancels outstanding SDK calls; validate again before releasing a result, descriptor list or chunk.
AsyncLocal restoration alone is insufficient: a detached task inherits the scope reference, which
must remain permanently closed. A retained client outside its original flow must also fail closed.
Nested/concurrent scopes cannot reuse each other's clients. Cancellation does not undo an already
committed external effect, and late-response withholding does not establish transport rollback.

This boundary does not clear arbitrary agent fields or model histories. Server-owned task context
identity/generation, authoritative dispatch/effect fences, verified context disposal, reconnect
recovery and authorized instruction handoffs remain separate work. Keep the existing process
reset fallback until those requirements are implemented and verified; no context-clear protocol
or memory-receipt deletion is introduced here.

SDK 3.46.1 adds `ConnectorHttpOperation.IfMatchInput` for protocol 2.3. Its pointer must select a
required string with `maxLength` between 3 and 256. Only non-bootstrap, non-media PUT/PATCH/DELETE
mutations may declare it. Use `ConnectorEntityTag.RequireStrong` to reject wildcard, weak, list,
control-character and oversized values. Freeze the exact tag into the canonical request hash and
revalidate it with the complete plan before credential injection. Do not copy it onto preflight reads.
Only a received 412 for that conditional request establishes failed preconditions; retain a durable,
content-free `resource_changed` condition with the blocked plan. Never release provider error bodies
or retry unknown outcomes. Fresh evidence and fresh authorization are required for a revised action.

SDK 3.37.0 adds `ConnectorHttpOperation.ResponseResourcePointers`. Freeze these protocol-2.2
declarations into each prepared request and enforce them on reads, mutation results and completed
media transfers before storing or releasing content. All selected owners must equal the frozen
confirmed resource; empty arrays are valid but missing paths and mixed owners are not. Reject new
declarations on protocol 2.1 and bootstrap. Older hosts must reject minimum protocol 2.2.

SDK 3.35.0 adds `ConversationAttachmentReference` and optional `RequestConnectorAction.MediaSource`.
The host supplies `CommunicationAttachment.MediaAssetId` only as metadata of visible retained history.
Media actions must bind that asset to its exact source, not just to an organization. Validate active
employee/chat membership and the chat-read grant, retained source records, matching checksum/size/type,
then freeze provenance with the request. Revalidate before chunks and result reads. These fields do
not carry tokens or authorize provider effects. Unsupported older hosts must reject sourced requests.

SDK 3.35.0 adds the optional closed `http.mediaProtocol` declaration. Freeze its value
in request plans. A missing or unsupported protocol cannot enter a legacy raw HTTP
or media handler. Implement transfers as host-owned durable jobs, not retained agent
callbacks, and recheck authority before each credential injection and checkpoint.

SDK 3.35.0 adds hidden `platform.connector.action.request.v1` and
`platform.connector.action.read.v1` controls. Their typed client contains no transport logic or
credentials. The host owns plan preparation, exact decisions, durable execution and sanitized
results. Deliver `com.csweet.connector.action.changed.v1` only to the exact requesting installation;
the callback must reread current action state rather than trusting a stale event payload. Pending
decisions and external work must not retain an agent callback or an in-memory wait.

This document describes SDK internals. Agent authors should use the callback API and must not depend on these details.

The SDK uses private Streamable HTTP `/mcp`. `initialize` reads a one-use workload token from the configured secret file. It sends runtime, tick, installation, organization, package identity, and version metadata. The returned token is held only in memory, renewed after five minutes, and discarded on disconnect.

The worker long-polls `csweet/work/claim` for at most 25 seconds, runs bounded concurrent callbacks, renews each 60-second lease every 20 seconds, reports bounded progress, and completes/fails using the attempt and lease token. Broker control requests have a 30-second client boundary, while capability calls have a three-minute boundary so a stalled HTTP exchange cannot permanently wedge the work loop. Event leases carry both the delivery `workId` and the originating domain `eventId`; the worker rejects event work without the latter. It reconnects with bounded jitter and never invents work from notifications.

`ConfigurationUpdate` is reserved control work. The worker drains ordinary callbacks before
applying it, ignores stale revisions, atomically swaps the settings snapshot, invokes the typed
`OnConfigurationChangedAsync` hook, and acknowledges the applied revision and digest. Settings
are platform-owned: agents can read snapshots but cannot persist defaults or employee overrides.

`tools/list` is the only descriptor source. The SDK caches descriptors only by grant revision. Typed calls still resolve a live descriptor and the gateway reauthorizes every call. `modelVisible` controls conversion to `AITool`; transport and lifecycle tools are never exposed to models.

Git workspace v2 typed clients intentionally omit repository and ref selection. Do not add clone
URLs, connection IDs, provider installation IDs, credentials, branches, base refs, or arbitrary
commit SHAs to prepare requests. The authoritative assignment revision is required on every
workspace operation. `PlatformSourceControlClient` exposes only bounded repository intent and
exact-SHA decisions; it is not a general GitHub administration client.

Source-control provider authentication belongs to separately deployed trusted services. SDK code
must never inspect `.git`, inject credentials, invoke authenticated Git, mint provider tokens, or
offer a local fallback. A provider outage is reported as a bounded platform capability failure.

Runtime methods:

- `csweet/session/renew`
- `csweet/work/claim`
- `csweet/work/renew`
- `csweet/work/progress`
- `csweet/work/complete`
- `csweet/work/fail`
- `csweet/runtime/complete`

Never expose session/workload/lease tokens, the endpoint, `HttpClient`, JSON-RPC, or MCP objects through public authoring APIs. Transport interfaces remain internal. Tests use `AgentTestRuntime`, which deliberately models callbacks and capability grants rather than wire details.

Protocol extensions must be additive within 2.x, server-advertised, size-bounded, authenticated, non-model-visible, and covered by replay/restart/cancellation tests. A change to identity, authorization, lease, completion, or credential semantics requires a new protocol minimum and coordinated security review.

Manifest `connections` and `setup` are additive authoring contracts, not authority. The importing
platform must repeat validation, resolve provider profiles from its trusted registry, render only
known native components, and restrict setup callbacks to a bootstrap grant containing exactly the
declared setup capabilities. The normal agent runtime, model access, memory, chat, organization
data, filesystem, and ordinary network grants remain unavailable until platform activation gates
transition the installation to ready.

For progressive staffing, ReviseWorkItemPlanningRequest accepts optional StageAssignments and AccountableOrganizationUserId. Null assignments preserve existing ownership; explicit replacements are validated by the host against stage policy, ticket requirements, roster and profile evidence. The agent cannot use a planning revision to bypass execution immutability or eligibility checks.

## Connector protocol minimum

SDK 3.35.0 adds protocol 2.1 [connector contracts](connectors.md). The private MCP
wire version is independent. Reject enhanced manifests on older hosts. Connectors
may not use ordinary provider dispatch, raw HTTP, model tools or credential values.
Explicit dependency selection pins a package digest; refresh/reconciliation cannot
carry approval to another build or account. Each request must recheck grants,
connection state, resource ownership, frozen plan and decision/policy authorization.
Limited agent setup assistance is separate from connector bootstrap: it may reach
only designated participants, without normal external or business-data authority.
Connector `accountOptions` projections run through host-only bootstrap reads, not the
ordinary provider-work queue. The current step and immutable approval must be rechecked
around each request, and a health check must rediscover the confirmed account using the
authenticated provider rather than trust a supplied account ID. Literal bound-resource
prefixes are fixed mapping data and are included in request-plan hashing.
`setup.assistance.profile = conversation.v1` requires inbound conversation/event
binding and outgoing payload enforcement in addition to filtering the runtime
grant. Recheck at work claim and platform invocation, not only at enqueue/session
creation. Deliver the durable introduction and one 24-hour reminder with distinct
stable event identities, and keep the ordinary onboarding event behind activation.


SDK 3.35.0 adds assignment-scoped internal Git LFS locks through `context.Platform.Git.ListLocksAsync`, `LockFileAsync`, and `UnlockFileAsync`. Declare `git.workspace.locks.read.v2`, `git.workspace.locks.create.v2`, and `git.workspace.locks.release.v2` as needed (the separate `git-file-locks` capability group does not expand existing workspace grants). Core derives repository and employee ownership from the current assignment and team grant. Agents cannot choose owner identities, force another owner's unlock, or access provider credentials. Repeat acquisition of the same owned path returns the existing lock; repeat release is harmless. Own locks permit work-branch publication; release them before a governed merge. Managers can release orphaned locks. GitHub agent-owned locks are not supported by this API.

## Coordination document sharing (SDK 3.35.0)

Typed collaboration actions use existing coordination authority. At chat, board, and work-item
starts and participant replies, Core verifies creator/steward ownership, current document read
authority, organization, and exact revision/hash before granting the other authenticated
participant document-level read. This includes other revisions; it is not revision-only access.
No revise/decide/submit permission is granted by sharing. All references are validated before
grant mutation; session persistence and grants commit together. Review/handoff declarations
are not formal artifact approval. Runtime scheduling for dependency waits uses personal-to-do
deferral; no new event subscription mechanism is introduced.

## Acknowledged inference waits

Connector action cancellation must use the execution record's optimistic revision and commit its
receipt, proposal state and exact-requester wake obligation together. A competing execution claim
must win or lose atomically. Do not reclaim Executing/Indeterminate/Completed actions through cancel.
The cancellation control is hidden from model tools and independently granted. Action reads can
project decision feedback only from the same action/plan receipt after live authority validation.

SDK 3.35.0 uses negotiated, lease-bound inference polling so acknowledged waiting does not consume the agent execution budget. See [LLM queue and deadlines](llm-queue.md) for states, cancellation, ownership, runtime limits, and deployment requirements.

The typed Work.DecideApprovalStageAsync client submits a scoped board-manager decision through the broker. The host binds the current waiting stage and active sprint to the assigned manager and enforces idempotent replay; the client grants no approval authority.

## Personal development workspaces (3.46.1)

Inside a claimed personal-ticket callback, call `context.Platform.Git.PreparePersonalAsync(new(item.Id, stableKey), token)`.
Request `source-control.personal-work.prepare.v1` separately in the manifest. Core checks current installation approval,
ticket ownership, its retained conversation source, live claim, business repository policy and quota. It selects a private
C-Sweet repository and branch; the agent cannot select another repository or obtain credentials. Use the returned workspace
with the existing Git inspect/publish SDK methods. Personal queue completion and deferral remain SDK-owned.

Compute defaults grant no network access. Local test publication needs explicit inbound and publish-port grants for the
instance and guest port. Outbound access, private networking and public exposure are separate authorities; declaring a
capability does not grant it. The current Hyper-V provider keeps VMs without network adapters and fails unsupported network
requests closed. Docker inside a prepared guest image does not add host or outbound authority.

Personal queue recovery uses platform reconciliation and leased availability events. Never drain personal work from the unleased startup context: progress and inference require the durable attempt identity.

Inference polling preserves failureCode and retryable for failed chunks and terminal job errors. Only explicit retryable failures authorize automatic recovery; missing metadata does not imply retry permission.

Inference deadline updates beyond the .NET timer range disable the prior domain timer. Linked runtime cancellation remains active, and later finite or expired deadlines still apply.

Personal planning uses the existing personal-work claim as coordinator. The SDK retains the revision returned by successful plan creation when finishing or deferring that callback; later, newer claim revisions always take precedence. Story/task progress does not mutate the coordinator revision. The platform commits the full hierarchy and realtime outbox together and enforces ordered task completion under the live owning claim. Child rows cannot be claimed independently.

The runtime host must provide `CSWEET_WORKSPACE_MAXIMUM_ARCHIVE_BYTES`,
`CSWEET_WORKSPACE_MAXIMUM_EXPANDED_BYTES`, and `CSWEET_WORKSPACE_MAXIMUM_FILE_COUNT`.
The SDK applies those platform-owned limits while extracting and uploading snapshots; it has no
separate compiled transfer-size or file-count ceiling. Missing, non-positive, or inconsistent
values fail closed before workspace files are materialized.

Compute requests with zero lifetime are valid until-release requests as of SDK 3.46.1. Providers and Core must both support this policy; do not rewrite a signed timed reservation in place.

## Broker connection recovery (3.48.1)

`McpAgentRuntimeClient.SendAsync` retries connection interruptions for `csweet/llm/start`
and `csweet/llm/read` up to three sends within the original request timeout and cancellation token.
Each retry uses the same buffered envelope: start retains its idempotency key and read retains its
cursor. This lets inference continue in the existing coding session after a lost request or response.
Arbitrary capability mutations, authorization errors, TLS errors, and serialization failures do not
receive these connection retries. Existing HTTP 429 handling is unchanged.

Unrecovered transport exceptions retain the original exception chain and include the method,
serialized request byte count, attempt count, error category, and innermost exception type (or socket
error code). These bounded diagnostics omit payloads and exception messages so the runtime log tail
can retain useful evidence without copying request contents or credentials.

## Personal project continuation (3.51.0)

`PreparePersonalGitWorkspaceRequest.SourceWorkItemId` is an optional reference to an owned completed
personal development task. It grants no arbitrary repository or commit access. The platform verifies
business, installation, personal-board ownership, completion, archive state and existing repository
policy, then stores an immutable project binding and pins published source before creating a separate
task workspace. Retry requests cannot switch source tasks. A null value retains new-project behavior.
Deploy the matching platform before upgrading agents that send this field; older hosts may ignore it.

## Durable task review (3.51.0)

`PlatformTaskDeliveryClient` exposes assignment-bound submission/read/list and exact-commit QA reports. The platform owns task Testing transitions, human merge questions, persisted story/epic settings, and merge execution. `TaskReviewChanged` is only a wake hint; reread current state. `SourceMessageId` must be the actual current human message, never model-selected context. Reconnect discovery is bounded. Merge preference changes serialize with merge start, while task approvals are invalidated when the candidate or preference revision changes. QA snapshot transfer cannot publish source.

## Project prerequisites (SDK 3.51.0)

`AgentRolePolicyManifest.RequiresProject` requests server enforcement of an active project and
explicit participant assignment for delivery. It does not confer project, membership, hiring,
or approval authority. `PlatformProjectClient` retains source-bound requests and returns opaque
setup URLs; URL contents, model decisions and event payloads are not execution grants. Validate
current human source messages for choices, reread current state after wake, and use stable keys.
The platform rechecks readiness during planning, work dispatch/recovery, workspace operations,
and compute. Rollout exceptions come only from persisted execution evidence captured by migration.

## Lightweight project delivery callbacks

`PlatformProjectClient.PrepareDeliveryAsync` uses `work.project-delivery.prepare.v1` through the
normal capability broker. The host owns setup serialization, current authorization and the atomic
state/outbox transaction. `ProjectDeliveryPlanning` validates bounded proposals, and
`ProjectDeliveryReview` consumes exact-candidate review data using the existing assignment-scoped
source-control operations. `GitMergeReview.ImplementationEvidence` preserves developer command
provenance; a model review must not be represented as an independently executed test. The broker
separately enforces current review and merge authorization. `SourceControlEvents.RepositoryProvisioningChanged`
is a durable wake hint; the agent must read the current provisioning result before progressing.

## Project diagnostic boundary

Project-health reads require current approved capabilities and project/reporting authority. They expose only
sanitized, exactly correlated work evidence. The human-only employee timeline boundary is unchanged.
Incident events are wake hints. The platform retains escalation deadlines, detects stale recipients, and
routes through the current hierarchy; SDK callbacks cannot choose arbitrary recipients or gain repair access.


Manager base types declare potential, not authority. Validate explicit baseType/profile consistency.
A manager needs a current project assignment and approved diagnostic/report grants. Custom recovery
hooks use existing authorized clients with stable incident/action keys; follow-up reports cannot extend
escalation deadlines or assert resolution. The platform alone confirms recovery.

## Delivery execution V2

Dispatch `work.execution.run` only with the current authorized `WorkExecutionAssignment`. Preserve V1 callers.
`CSweetAgentBase.ExecuteDeliveryScopeAsync` handles aggregate scopes; `ToTaskAssignment` rejects aggregate-to-sprint
conversion. Share inbox leases, admission limits and bounded attempts across both execution scopes. Atomic outbox
events wake authorized bounded discovery after reconnect. `HierarchicalProjectDelivery`, `DeliveryScopeReview`,
`ArtifactDeliveryReview` and `DeliveryCandidateWorkspace` retain exact candidate identities and independent staffing.
Use typed `PlatformWorkClient` operations, domain idempotency keys and authoritative promotion receipts. No agent
polling loop, event payload or successful build grants promotion, deployment or public release approval.

QA evidence Artifact ownership is distinct from product authorship. Aggregate QA may author reports only when their task has a separate board-manager review. Exact artifact revisions, criteria evidence, task self-review rejection and product-author independence remain enforced by the host.

## Owner-controlled hiring delegation

`HiringAutonomyCapabilities` exposes policy reads, capture of authenticated owner decision answers, candidate selection, and delegated submission. `HiringPolicySettings` separates selection mode, automatic authority level, and publisher preference. Manifest grants only allow invoking these operations; the platform validates active Chief identity, organization, approved plan binding, current policy, package digest, cost, headcount, grants, and configuration before installation and employee creation. Agent memory cannot grant authority. Third-party publisher names are not first-party provenance. Delegated work must remain idempotent across retries and revalidate authority after an asynchronous package build.

## Compute test readiness (3.64.1)

DeliveryComputeTest supports compute-test release bindings without certified packaging. It discovers application-managed project compute options and selects a compatible Docker or static recipe from the immutable source archive. All commands execute inside owned guest compute through existing grants. Source hash, exact command, exit status, HTTP marker, environment generation and provider URL receipts are validated by the platform. Pending operations and authority/setup waits retain durable state; wake hints and five-minute bounded discovery resume progress. Unknown results never authorize replacement command keys. Independent QA and technical review remain required. No host shell, provider credential, automatic network grant or public deployment is added.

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

## Exact publication diff paging (4.4.0)

The platform must support reference-only `ReviewGitMergeRequest` and `GitReviewDiffRead` before updating agents. Every page reuses normal reviewer authorization and binds the publication, source, target and patch digest. `BranchDiffTechnicalReview` checks contiguous complete coverage and preserves unresolved findings through synthesis. Hierarchical task technical review uses only bounded reads and has no old-review fallback. `RepositorySourcePolicy` gives coding harnesses a shared source-delivery contract. Gitignore processing happens in the trusted snapshot publisher using Git's own matching semantics and retains tracked-file behavior.

`TechnicalReviewJson.ReadAsync` transmits a strict response schema through `PlatformChatRequest.ResponseSchema` and preserves the provider finish reason. It validates JSON syntax, duplicate and unknown properties, required fields and semantic bounds. One correction may replace invalid model content; transport and cancellation failures propagate. Repeated invalid content reports the page/final operation and finish reason without accepting a verdict.

`DeliveryTaskTechnicalReview` persists each validated page in operating state with a policy and candidate/planning/scope identity. Resume reauthorizes each current page and verifies its text hash. Final synthesis resolves every identified blocker explicitly, cites reviewed offsets and covers every exact criterion. Overflow rejects safely after complete coverage. Retained page state is evidence, never an execution grant; final authorized source, target, planning, delivery and reviewer reads remain mandatory.

SDK 4.4.0 no longer asks models to reproduce commit hashes or offsets. The validated read loop
attaches those identities to page summaries, and the final result uses the authorized reference
pair. This prevents the observed source/target reversal from blocking review without trusting
model-generated provenance. Models still supply and validate substantive review content; changed
or incomplete reads and approvals with unresolved findings fail closed.

## Artifact QA rework recovery (4.4.0)

The platform dispatcher selects only the latest attempt of the current traversal's author for artifact QA. ArtifactDeliveryReview rejects ambiguous producer history before any artifact read. Authorized retry evidence is supplied to the reviewer, which must distinguish API claims from independently supported source evidence and proposed performance targets from measurements. Platform grant reconciliation must load producer attempts even when invoked from a fresh inbox-claim context; partial EF navigation state cannot revoke active review grants.

## Routine incident recovery (4.4.0)

The platform retains routine incidents with their reporting manager and schedules durable reviews.
`IncidentOwnerReport.RequiresOwnerInput` and `OwnerInputReason` gate human attention. Older
reports are refreshed rather than treated as owner decisions. `RoutineRecoveryFunction` uses
stable episode/operation/target keys across event duplicates and source refreshes. Model text
cannot certify a queued/running retry; the platform derives it from correlated execution records.

## Managed compute dependency restore (5.0.4)

`ExecuteComputeCommandRequest.NodeDependencies` binds public npm tarballs to the exact candidate lockfile. `DeliveryNodeDependencies.Read` accepts npm lockfiles 2/3, registry.npmjs.org HTTPS tarballs and SHA-512 integrity; unsupported registries, local/git dependencies and conflicting or missing integrity fail closed. This optional operation requires current installation and scoped `compute.execute.v1` plus `network.outbound.v1` authority. Declarations are requests, never grants. An npm-only scoped grant does not authorize general VM networking or a public endpoint.

The provider validates both recorded grants at dispatch and rechecks current authority during download/transfer and before execution. It rejects private/host/metadata DNS destinations, redirects, credentials, unbounded bytes and integrity mismatches. Packages are never extracted or executed on the provider host. Verified tarballs populate a guest-only offline npm cache; `npm ci` checks the actual source lockfile before tests/build. Unknown command outcomes remain fenced and cannot silently replay. Installation is not acceptance: exact-source tests, web build, HTTP proof and independent review still follow.

## Delegation project context (5.5.1)

`DelegationRuntime.BindExecutionContext` restores the current authorized delegation's project, team and task context before nested classification and native callbacks. Both the incoming message and event envelope carry the same context. Conflicting organization, project, team or task identities fail closed. Metadata restoration creates no execution, artifact, board or repository grant; every capability still reauthorizes its current resource.


## Pre-integration candidate review (5.5.2)

`BranchDiffTechnicalReview.StageBoundary` applies the same candidate-stage responsibility contract to every diff page and final synthesis. Criteria remain verbatim; review evidence distinguishes candidate implementation/validation from downstream integration, independent QA and delivery. Missing integration alone cannot create a circular source-review gate. Real code and validation defects still reject the candidate. `BranchDiffTechnicalReview.Policy` participates in `DeliveryTaskTechnicalReview` checkpoint identities, so pages assessed under an earlier review policy are not reused as current-policy evidence. Candidate/target authorization and final rereads are unchanged.

## Reviewed remote MCP support

SDK 5.8.0 makes `ReviewedRemoteMcpValidator` publisher-neutral for protocol 2.6 and
adds `ReviewedRemoteMcpManifest.Tools` plus `ClosedJsonSchema`. Hosts should build
their dispatch policy from the installed package's reviewed manifest (pinned by
package digest), not from provider constants:

- `ReviewedRemoteMcpValidator.EndpointHost` yields the only DNS host the broker may
  connect to.
- `ClosedJsonSchema.Validate(inputSchema, arguments)` before dispatch, and
  `ClosedJsonSchema.Validate(outputSchema, result, rejectControlCharacters: false)`
  before release.
- `ClosedJsonSchema.IsCompatibleRemoteInput` checks each mapped tool in the remote
  `tools/list`. Unmapped remote tools may exist but are never callable.

`ConnectorContractValidator` retains its OAuth-only security guards. The host binds
the authenticated human owner, business, provider installation, approved consumer
and current account generation; these are never MCP tool arguments. Keys enter
native write-only UI and remain in encrypted trusted-host storage.
Rotation/revocation fences sessions, queued work and in-flight results. Provider
company identity is enforced by the provider and is not inferred from a C-Sweet
business ID. Protocol 2.6 requires a host that implements this generic broker;
older hosts reject it.

## Runtime transport log budget (5.5.4)

`DependencyInjection.AddCSweetAgent` defaults the private named runtime HttpClient category to Warning. Frequent successful broker calls no longer consume the isolated workload lifetime log budget; warnings, errors and SDK work-failure diagnostics remain enabled. Application loggers and other HTTP clients retain their own configured levels. Explicit application filters added afterward can enable transport tracing for bounded diagnostics. This changes no grants, audit persistence, isolation, workload log limits or execution authority.

## Work claim response deadline

Work claims reserve the configured bounded long-poll wait (1-25 seconds) plus the ordinary control-response timeout. The default is 25 + 30 = 55 seconds. The previous shared 30-second deadline left only five seconds to prepare and deliver a claim arriving late in the poll; a committed claim could lose its response and then expire without ever reaching the worker. Other control deadlines, work lease duration, caller cancellation, authorization and unknown-outcome replay rules remain unchanged. A timed-out claim is never automatically replayed by the transport.

## Pinned compute evidence archives (5.7.1)

`PlatformComputeClient.ExportEvidenceAsync` submits one asynchronous `compute.execute.v1` operation for a source/build/script/hash/length-bound browser archive of any size (since 5.24.0; it was capped at 4 MiB). Providers derive guest paths and stream the archive to Core in 1 MiB parts under the live dispatch; callers supply no URLs, paths or credentials. Ordinary command output remains limited to 8 KiB. `ReadEvidenceAsync` uses bounded authorized `compute.read.v1` pages inside one callback, checks identity/length/offset and final SHA-256, and never reexecutes a browser test. `ReadEvidenceToAsync` streams into a caller stream for large archives. Cancellation retains the operation; a later callback can repeat artifact reads. Status responses contain metadata only.

## Build input transfer

`PlatformComputeClient.BuildArchive` stages `ComputeBuildInputPart` rows with schema `compute.build-input-part.v1`, 64-KiB pages and a 16-MiB archive limit. The state key derives from source plus whole-build SHA-256 and offset. Repeated staging reads and compares exact bytes; a write conflict must be followed by the same identity check. One `compute.execute` contains `buildArchive` metadata and part digests, never raw archive bytes. `ComputeWorkloadResult.BuildArchiveReceipt` is optional for older peers.

Core and provider must be upgraded together for the additive workload variant. Core validates ownership/full digest before admission; signed provider input reads recheck the current dispatch and grants. A resumed transfer is a fixed filesystem effect; this exception never extends to browser tests or arbitrary guest commands. `ComputeBuildUploadTests` covers staged-part reuse, lost replies, corrupt input and invalid bounds.

## Missing optional Node test script

`DeliveryComputeTest.LegacyRecipe` recognizes only the exact old validation script, unchanged archive, no package test script and completed untruncated missing-script result. `ExecuteAuthorizedAsync` checks environment/generation, restore identity and operation/request binding before using that predicate. Recovery clears only the old pending cursor and restore receipt reference, advances the command key, re-observes the retained restore job and requires fresh adjacent validation/publication. It never launches dependency installation again. `DeliveryComputeLegacyRecipeTests` and the full callback recovery scenarios cover positive recovery and refusals.


## Durable corrective delivery

`DeliveryCorrectionCoordinator` discovers bounded current manager-owned handoffs before optional incident reporting. It uses normal board, delivery and sprint capabilities with stable keys. `work.delivery.correction.coordinate.v1` only binds same-project, manager-owned corrective work and verified follow-up acceptance; it grants no source access, scope changes, spending, staffing or document approval. Current platform checks remain authoritative. Incident reporting is tool-free and cannot authorize execution or erase a retained handoff.

## Durable resource fulfillment

Requests enter `Preparing` before package lookup. `ResourceRequestState.Plan` is null until
the platform prepares an exact reviewable plan. Preparation failures retain `FailureCode`
and `Condition`; they grant no approval or installation authority. Recover from current state
after a resource wake, including blocked and recovered dependencies, rather than trusting
an event's claimed status. Only `PendingApproval` with a non-null plan can enter manager review.

`PlatformResourceClient` requests and reads exact plans through declared capabilities.
`CSweetManagerAgentBase.SupportsResourceApproval` opts reviewed manager manifests into
current-state resource review on change and attention/reconnect recovery. Review is tool-free;
resource fulfillment is host-owned. Approval is distinct from installation, certification and Ready.
`ResourceRequestState.FulfillmentAttempt` selects a new retained verification attempt only after an
authorized explicit retry; callback replay never changes the attempt.


## Verified delivery completion (5.29.0)

The model-hidden `platform.workstream.delivery.complete.v1` requires its own reviewed grant and the current active accountable manager. It records completion only against a completed explicit final-product plan, current scope revision and current accepted project source, with no unresolved findings or remaining work. Receipt, project state and outbox are committed together. No scope change, public-launch authority, lifecycle-stage jump, credential or host access is granted. Replays retain the accepted result; stale or different commands fail closed.


`DocumentEvidence`, `DocumentWork`, `DocumentResearch` and `WorkRequirementResolution` implement workflow-neutral document evidence and resolution. Hosts must expose a completed attempt's outcome even when a rework stop blocks its stage. A manager-directed retry resumes the retained negative review's author transition once; it neither accepts the artifact nor disables subsequent independent review. Health events are discovery hints: bounded batches may coalesce hints for the same project, target and event only after durable inbox delivery. Offline reads and normal idempotent recovery remain required.

## Decision follow-ups in SDK 5.46.0

`DecisionInquiry` handles a receipt-bound message before role-specific dispatch. Its local read
tools page the identified incident and exact document revisions through the authenticated platform
client. `AgentCoordinationEvents.TurnRequested` delivers the colleague’s question and the reporting
employee’s finalization. Headquarters persists one source summary and checks current audience and
document access before accepting the reply. Both callbacks can be redelivered after a lost acknowledgement.

## Automatic hiring

Headquarters classifies verified access and enforces owner risk thresholds. Agents consume the resulting hiring mode and cannot assign a rating. Never treat catalog metadata or a risk label as a grant.

## Repository pipelines

Use `platform.pipeline.software.v1` through `Platform.Pipelines.SoftwareAsync` for
itemized requests and current decisions. Only the owner can configure delegation.
The grant alone never authorizes a decision or software use. Re-read state on
pipeline changes. A repository proposal binds the declaration path to a project.
Build access, software approvals and activation are separate decisions.
