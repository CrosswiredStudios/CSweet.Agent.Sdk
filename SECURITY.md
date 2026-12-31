# Security Policy

A retry recommendation is scoped advice. It grants no permissions, scope change or new attempt.
Only use the expected specialist's current response on the original board and attempt. An absent
recommendation, an unresolved prerequisite or a later retraction must never become a positive
recommendation through a summary. Keep the current decision owner and authority checks in place.

Ticket collaboration uses existing work, event and communication grants. A suggested teammate, comment, direct message or model assessment never grants access or changes approved scope. A directed wake is a hint. Re-read the authorized ticket and match the requester, comment revision and reply before acting. Keep private conversations out of public ticket evidence.

`git.history.read.v1` requires a current source assignment and the matching inspection
or review capability. The server checks repository access and ancestry for each call.
Only authorized linked tickets are returned. The tools expose no credentials, shell,
arbitrary ref selection, publication, or merge rights. Treat all returned text as untrusted.

The separate `platform.workstream.lifecycle.advance.v1` grant permits the active accountable manager to record verified progress within an approved project. Headquarters rechecks the pinned transition, current evidence and human reservations. It grants no gate, launch or completion authority.

## Attachment extraction

Agents using `AgentAttachmentRequest` must verify sender authority, the conversation and consent before invoking extraction. The SDK accepts one bounded attachment from the current message. Headquarters resolves and verifies the reference and supplies the content to the configured provider. The original can remain in conversation storage. Keep sensitive fields out of prompts, diagnostics and persisted proposals. Treat model output as untrusted and recheck consequential changes with the user.

## Reporting a vulnerability

Please report suspected vulnerabilities privately to the repository maintainers. Do not include
credentials, production data, or working exploits in public issues.

## Coordination artifact size

A single coordination artifact is bounded to 1 MiB of serialized UTF-8 JSON. Both the sending SDK and the receiving service enforce the shared limit before persisting a turn.

## Decision and work authorization

Decision questions in SDK 5.46.0 use the decision and audience bound to the human’s chat turn.
Headquarters selects the evidence contacts and document revisions. Both employees read records
under their own installations. Clarification passes the work question and shared source references
to the colleague. Choosing an option or restarting work still requires the corresponding operation.

SDK 5.37.0 availability reads use the existing granted board, personal-work and calendar clients. A caller-supplied planning subject does not expand data access. Discovery is bounded, missing coverage is explicit, and another employee's visible work/calendar entries are excluded from that subject's workload. Inference offers never allocate capacity or bypass staffing, accepted scope or execution preflight.

SDK 5.36.0 requirement follow-through discovers only currently granted model-visible tools.
It rechecks the recorded decision before every dispatch and derives mutation identities in code.
The ordinary services still authorize each operation; a decision or a follow-through report cannot
establish resource readiness, waive certification, impersonate another approver or grant new access.
Retained contribution references recheck project/board/author and current evidence before use.
A retraction is a source failure, not an optional display failure. Only failed link publication
can become independent repair work.

SDK 5.34.0 exposes current blocked-operation facts through `work.recovery.read.v1`. Facts bind the
actual employee, current installation and recorded intent; they do not authorize commands. Public
read-only issue proposals are separate from owner-only canonical edits. Owner decisions bind the
source and versions actually reviewed. Private coordination provenance is visible only to its
original participant. Wakes are hints followed by current authorized reads. Shared refinement
publishes only through ordinary source-bound board commands and grants no spending, hiring,
scope change or QA-override authority.

Native manager recovery (`ManagerWorkRecovery`, SDK 5.33.0) uses authorized current-state reads of
directly reporting personal boards. Mention bodies cannot identify a retry target or grant authority.
Code pins retry intent to the recorded episode, source item, reviewed revision and substantive basis;
it rereads reporting ownership before mutation. The platform independently enforces every action.
Lost responses replay the retained command, not a new retry. Historical failures, manager judgment
and manifest declarations never expand permissions, spending, acceptance or product scope.

## Runtime Git access (5.17.0)

`context.Platform.Git.CloneAsync`, `FetchAsync` and `PushAsync` run the git program against an internal loopback
forwarder (`AgentGitForwarder`) so it can reach the platform's assignment-scoped Git routes. `CommitAsync` is
local. The public calls take no repository, URL, ref or credential: the branch and base commit come from the
platform's `GitWorkspaceResult`, the branch name is checked against a conservative pattern before it reaches
git, and git is started with an argument list, never a shell. The remote URL written to the clone's
configuration is a loopback address without a credential.

A Git checkpoint (`PushCheckpointAsync`, 5.19.0) is evidence, like a snapshot checkpoint: the agent names the
commit it pushed, and the platform records it only after confirming that the work branch is at that commit.
Naming a commit that is not the branch tip yields no receipt.

- It binds `127.0.0.1` on an ephemeral port. It never listens on another address.
- It accepts only `GET .../info/refs?service=git-upload-pack|git-receive-pack` and
  `POST .../git-upload-pack|git-receive-pack` under `/git/workspaces/{workspace}/{assignment revision}`.
  Everything else is `404` and is not relayed. The guest broker proxy and the platform apply the same shapes.
- Every request must carry a per-process random secret in `X-CSweet-Git-Forwarder`, otherwise it is `403`. Git
  receives the secret through its process environment. A page under test or another local client that only
  knows the port cannot use the forwarder. The secret is not a platform credential and grants nothing outside
  this process.
- The session access token and `Mcp-Session-Id` are added inside `McpAgentRuntimeClient.ExchangeGitAsync`. They
  never reach git, the remote URL, repository configuration, or logs. Caller-supplied `Authorization`, `Cookie`
  and `Mcp-Session-Id` headers are dropped; only `Accept`, `Content-Type`, `Content-Encoding` and
  `Git-Protocol` are relayed.
- The forwarder grants no authority. The platform decides, per exchange, whether this runtime may read or push
  the workspace named in the path, and its push rules decide what a push may contain.
- Bodies are buffered and limited to 16 MiB minus 64 KiB in each direction. Larger exchanges fail closed.
- Failures are logged by exception type only. Request headers and bodies are never logged.

## Enterprise plugin accounts (5.5.1 / protocol 2.4)

Account-management declarations are untrusted data and confer no enterprise, business,
credential or consumer authority. The native fixed layout rejects executable extensions.
Discovery/identity operations are reviewed authenticated bootstrap reads; business permission
groups may expose only normal operations with matching scopes. Email and display names are
not immutable account identities. Hosts must freeze and recheck account/resource/authorization,
business grant and consumer binding revisions at every request and result boundary. Existing
2.0–2.3 hosts must reject 2.4 rather than reuse organization-installation assumptions.
Revoking one business grant must not revoke credentials shared with other businesses.

## Chief leadership (5.4.0)

`Platform.ChiefLeadership` carries typed data through five separately granted, model-hidden
capabilities. Callers supply no organization or installation identity. Core revalidates the
current responsible Chief, immutable native decision, active human owner, conversation, purpose
and revisions. Model interpretations and English decision labels confer no authority. Hiring
retains existing delegation, configuration and spending checks. Native answers, focus history,
source-linked work and operation receipts persist across replacement; delegation does not transfer.

## Operating-state validation (5.3.0)

`AgentOperatingStateKey` bounds identifiers without truncating digests; its hashes grant no access
and are not encryption. `AgentOperatingStateValidation` is shared by the platform handler, hidden
tool schemas, authoring client and test runtime. Installation/organization scoping and optimistic
concurrency remain server-enforced. The generic operational-state database column stays wider for
other record kinds; public agent checkpoint bounds are independent of that storage detail.

## Assignment-scoped Git history (5.2.0)

`InspectGitWorkspaceRequest.IncludeHistory` reuses `git.workspace.inspect.v2`; it grants no
publication, merge, arbitrary-ref or credential access. Core reauthorizes the current assignment,
repository and team, and derives the assigned commit and publication from persisted records.
GitHost returns bounded ancestor metadata only. GitHub access rechecks the active private repository
and keeps installation tokens inside GitHost. Shallow graphs fail closed rather than implying
complete history. Subjects are untrusted data and may be truncated; neither missing pages nor
current default-branch ancestry establish historical branch-creation intent or acceptance.

## Research and private execution checkpoints (5.1.0)

Research requires reviewed grants. Page reading reuses public-address validation, pinned
connections and redirect authorization. The internal SearXNG URL is host configuration and
is never agent-selected. Page contents are untrusted source material.

Execution checkpoint capabilities are hidden from model discovery. Core binds storage to the
authenticated installation and current work lease, checks source assignment authority, protects
immutable blobs at rest and atomically advances a revisioned manifest. Archive validation rejects
links, unsafe paths and excessive expansion. Chunking preserves existing Office frame limits.
Checkpoints, comment replies and restored narratives never grant execution or publication.

## Compute outbound networking (5.0.4)

New Node readiness requests explicitly select `outboundOnly` and require approved `network.outbound.v1` authority in addition to compute permissions. This is VM internet access, distinct from agent-runtime internet permissions. The provider controls the NAT switch and adapter; agents supply no host networking commands or credentials. Compute broker admission and signed dispatch recheck the full specification and each grant. Ordinary networked guest commands also require current outbound authority. Public endpoints and private/host access are not authorized by this mode. Node installation runs normally inside the VM; no package code runs on the provider host.

## Interim increment boundary (SDK 5.0.4)

An archive restart is allowed once only after known upload receipts, with current authorized candidate evidence, and before any validation/publication command. It retains the old hash and advances command keys rather than overwriting receipts. This cannot establish passing tests. The host still requires the exact current archive hash, successful validation script/HTTP marker, adjacent publication receipt and live environment. Repeated changes and unknown command results remain blockers.

Compute readiness requires the exact owned command and publication receipts and current environment cursor. Matching the cursor advanced by one's own known operation is recovery of processing, not acceptance evidence by itself. Unknown outcomes, mismatched requests, intervening generations and stale links never authorize readiness. The platform independently checks adjacency, exact validation script, source archive, successful HTTP marker and provider link.

Aggregate criterion checkpoints are installation-scoped evidence, never execution grants. Policy/input hashes bind the current exact candidate, planning, reviewer and prior evidence. `DeliveryScopeReview` checks current assignment, source and evidence before reuse and after generation, rejects conflicting durable judgments, and preserves all criterion and cross-candidate failures in the final result. Existing independent QA, manager acceptance and promotion checks still apply.

An accepted progressive increment authorizes promotion only to the host-validated project integration branch. It grants no default-branch or public-deployment authority. The host preserves owner-recorded deferred release tasks across plan reconfiguration and successor plans; missing work, manual completion, stale candidate reviews and an omitted dependency cannot authorize final promotion. Each increment retains independent QA, technical review and manager acceptance. Only an authorized owner may amend the live interim milestone through the platform amendment service, and historical rejections remain auditable.

## Resource handoff boundary (SDK 5.0.4)

Resource requests are advisory, bounded execution-control results tied to the current work
lease. A checkpoint receipt confers no execution, repository, network or spending authority.
Headquarters must recheck the current assignment and grant revision, checkpoint runtime and
digest, the administrator-approved memory ceiling and aggregate host admission. Stop and
fence the old VM before a replacement may claim the same operation. Kernel/supervisor
resource evidence must come through the authenticated guest broker; arbitrary exit codes,
logs and model assertions are insufficient. Stored resumption summaries do not prove tests
passed on current source. Agents receive neither provider APIs nor workload tokens.


## Certified build-readiness (SDK 3.64.1)

`DeliveryBuildReadiness` runs only an assigned Release build-readiness stage. It re-reads the
active plan, candidate and exact stage principal before calling the granted build-request
capability. A Developer or Technical Director needs explicit handler support and existing
project/repository/build grants. Source authors may request certified builds; product QA,
technical review, promotion and manager acceptance retain their independent authorization.
No shell, host build tools, secrets, deployment or release publication is granted by this handler.

## Callback lifetime boundary (SDK 3.59.1)

The worker binds platform clients, memory access, model tools and model clients to the exact
callback's private SDK scope. Completion/failure closes that scope before its acknowledgement,
cancels outstanding SDK calls, and fences retained references and inherited async flows. An old
client cannot be substituted into another callback, even while both callbacks are active.
The platform accessor selects the current bound client. Late responses/chunks are not released.

This is cooperative SDK execution fencing, not evidence of prompt/history disposal in an untrusted
agent process. Do not delete host memory receipts or disable runtime rotation on this basis.
The host still authorizes current leases, memory audiences and effects. A mutation already sent
before cancellation may have committed; reconcile durable state and never blindly replay it.

SDK 3.46.1 adds protocol-2.3 exact `If-Match` preconditions for non-media mutations.

Workspace snapshot size and file-count limits are injected by the trusted runtime and enforced by
both the SDK and platform broker. Agents cannot enlarge these values, and deployments fail closed
when the runtime omits them.
Hosts must freeze the declared required input into the approved plan, validate one bounded strong
entity tag, and inject only that header on the exact PUT/PATCH/DELETE request. Never inherit the
condition on ownership reads, allow arbitrary headers or replace the version after approval.
A received HTTP 412 for a conditional request blocks that plan as `resource_changed`; it does not
authorize another attempt. Lost responses remain indeterminate. Older hosts must reject protocol 2.3.

SDK 3.37.0 adds protocol-2.2 response resource bindings. Hosts must compare every declared response
owner to the frozen confirmed resource before secret extraction, persistence or runtime delivery.
Malformed or mixed-owner results are withheld; uncertain mutations remain indeterminate, not retried.
Older hosts must reject protocol 2.2. See [connector contracts](docs/connectors.md).

Media protocol declarations are reviewed mapping data. `resumable-range.v1` never
allows a runtime to submit an upload URL, headers or byte offset. A host must bind
initiation and every resumed chunk to the same approved plan, exact account and
media digest. Persist opaque sessions, reconcile server offsets after interruption,
and reject malformed ranges rather than assuming bytes were received.

The SDK 3.35.0 connector-action client exposes durable request/read controls, not an authenticated
HTTP or execution escape hatch. Hosts must enforce both control and provider-operation grants,
exact-package account bindings, current authority, exact approvals and result ownership. Changed
events are wake hints, not authority. Never release results after their bound authority is revoked,
and never automatically retry an action whose external outcome is uncertain.

## Event identity boundary

SDK 3.35.0 carries retained conversation provenance on media action requests through
`RequestConnectorAction.MediaSource`. Attachment metadata may expose `MediaAssetId`, never bytes or
storage paths. Neither value grants access. Hosts must require current employee membership and chat
read permission, validate the exact organization/conversation/message/attachment/asset relationship,
and freeze the source and checksum into the approved plan. Recheck that relationship before every
media exchange and result disclosure; reject missing sources, revoked membership, changed metadata
and older media plans without provenance. Non-media requests omit the optional field for compatibility.

The runtime treats `AgentEventEnvelope.EventId` as authenticated platform metadata. It is the
stable identity of the originating domain event and is distinct from the delivery `WorkId`.
Agents must use `EventId` for domain idempotency and must not accept an event identity from model
output or event payload data. The SDK rejects event work when the platform omits or empties this
identity; lifecycle acknowledgements derive it directly from the authenticated envelope.

## Source-control boundary

Git workspace v2 is assignment-scoped. Agent requests contain the work item, authoritative
assignment revision, and an idempotency key; they cannot select a connection, repository, remote,
ref, base branch, or ticket branch. Core reauthorizes every operation and delegates authenticated
provider work to a trusted GitHost service.

Agent containers receive a credential-free working tree without `.git`, remotes, provider tokens,
or installation identifiers. They may build and test that tree inside their existing sandbox, but
cannot perform authenticated Git operations. GitHost never executes builds, tests, hooks, filters,
or repository code. The SDK contains no credential or local-Git fallback when GitHost is
unavailable.

Merge review and authorization bind the team lead's decision to the exact publication and commit
SHA. A changed SHA, assignment revision, policy revision, team lead, or expired grant must fail
closed and require a new review.

## Provider connection and setup boundary

Protocol-v2 connection declarations contain only public provider profile names, approved HTTPS
origins, and named permission sets. OAuth clients, secrets, tokens, redirect endpoints, state,
PKCE verifiers, and refresh behavior are platform concerns and must never be implemented by or
disclosed to agent code.

Plugin setup is declarative. The SDK accepts only the platform-owned step kinds documented in the
manifest reference and validates all connection, permission-set, configuration, capability, and
flow references. It intentionally has no extension point for HTML, JavaScript, Razor, iframes,
remote UI, arbitrary redirects, or executable expressions. Runtime hosts must independently
enforce bootstrap capability isolation and treat every manifest value as untrusted input.

## Infrastructure provider boundary

Manifest-v2 infrastructure declarations are optional authority ceilings. A runtime may invoke only
the exact MCP tool, typed provider command, or confined file-transfer operation declared by the
installed package. Agents never receive raw MCP sessions, OAuth tokens, API credentials, SFTP
passwords, or generic HTTP/SSH access. Every provider write must be represented by a canonical
change set and an unexpired approval bound to the exact serialized payload hash.

Provider responses must be size bounded and sanitized before reaching model context, artifacts,
logs, traces, or errors. Hosted checkout URLs containing consent tokens remain in platform-owned
encrypted storage and are exposed to an authorized human only through an opaque, expiring action.
Ambiguous write failures require state reconciliation before retry, preventing duplicate purchases
or renewals. File-transfer brokers must enforce the declared host, port, root path, operation,
content digest, and an administrator-approved SSH host-key fingerprint.

## Configuration ownership boundary

The signed manifest is the authoritative settings schema. Defaults and employee overrides belong
to the trusted control plane; opening or saving settings must not invoke agent code or create a
runtime. Runtime snapshots and durable refresh messages are authenticated platform data. The SDK
accepts only monotonic revisions, swaps settings atomically, and exposes a read-only authoring
snapshot. Agents have no API for writing control-plane configuration.

## Runtime transport availability boundary

The private authenticated broker transport bounds every HTTP exchange. Control requests fail
after 30 seconds and capability calls fail after three minutes, allowing the runtime worker to
cancel affected work and reconnect instead of retaining an expired session indefinitely. Agent
code cannot disable these limits or access the underlying transport.

Planning revisions may now bind stage assignments under the existing scoped planning grant. The host validates stage policy, delegation requirements, active eligible ownership, team/profile evidence and optimistic revisions; executing planning remains immutable. Omitting assignments preserves existing ownership.

## Connector boundary (protocol 2.1)

Connector dependencies, public OAuth metadata and closed HTTP mappings require a
2.1-enforcing host. Packages never inherit trust from a claimed publisher/profile
name. Administrator approval binds an immutable build and its reviewed vault
profile. Consumer grants, provider consent and resource ownership are independent.
No raw authenticated HTTP or ordinary provider dispatch may bypass frozen-plan
approval. Host credential injection follows exact request validation, including
resumed media chunks. Secret-bearing responses fail closed before runtime delivery.
See [connector contracts](docs/connectors.md). Contract tests do not establish that
a deployment has implemented these enforcement responsibilities.

The optional `conversation.v1` setup assistance profile is a separate agent-only
authority boundary. Hosts must bind both inbound work and outgoing platform calls
to the durable protected conversation, reject unrelated data/media/tool access,
and recheck setup state when queued work is claimed. It never grants a connector
model access or lets the agent activate itself. See the setup section in
[connector contracts](docs/connectors.md).

Connector account-selection projections accept bounded JSON pointers only. Bootstrap
HTTP stays in the host, rechecking the exact installation, current step, package/profile
approval, grants and scopes before and after reads. Browser labels cannot replace
provider-returned account identity. Account lists with duplicate IDs or unfinished
pagination must not be silently accepted.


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

Connector action cancellation is a separate explicit grant and applies only to the authenticated
requesting installation. Hosts must fence cancellation against execution with a durable conditional
transition. Never report an executing or uncertain mutation as cancelled, or use cancellation to
justify resending under a new key. Decision feedback is bounded data; it cannot amend a frozen plan
or convey new authority. Return feedback only after revalidating the original result-access boundary.

SDK 3.35.0 uses negotiated, lease-bound inference polling so acknowledged waiting does not consume the agent execution budget. See [LLM queue and deadlines](docs/llm-queue.md) for states, cancellation, ownership, runtime limits, and deployment requirements.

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

Personal plan creation and progress reporting are separate grant-governed capabilities. The server requires the owning installation, employee, organization, board grant, and live coordinator claim; a child ticket is not an execution grant. Plans cannot grant repository access, compute, or networking. All such operations keep their existing independent authorization.

Until-release compute uses a zero requested lifetime and requires matching broker authority. SDK validation accepts this value; it never authorizes retention or network access itself.

## Personal project continuation (3.51.0)

`PreparePersonalGitWorkspaceRequest.SourceWorkItemId` is an optional reference to an owned completed
personal development task. It grants no arbitrary repository or commit access. The platform verifies
business, installation, personal-board ownership, completion, archive state and existing repository
policy, then stores an immutable project binding and pins published source before creating a separate
task workspace. Retry requests cannot switch source tasks. A null value retains new-project behavior.
Deploy the matching platform before upgrading agents that send this field; older hosts may ignore it.

Task review capabilities do not grant direct Git merge authority. The platform binds decisions to exact publications, verifies the current human manager and retained conversation message, and rereads active repository/team access and scoped preferences before starting a merge. QA has snapshot inspection authority without source publication authority.

## Project prerequisites (SDK 3.51.0)

`AgentRolePolicyManifest.RequiresProject` requests server enforcement of an active project and
explicit participant assignment for delivery. It does not confer project, membership, hiring,
or approval authority. `PlatformProjectClient` retains source-bound requests and returns opaque
setup URLs; URL contents, model decisions and event payloads are not execution grants. Validate
current human source messages for choices, reread current state after wake, and use stable keys.
The platform rechecks readiness during planning, work dispatch/recovery, workspace operations,
and compute. Rollout exceptions come only from persisted execution evidence captured by migration.

## Project delivery coordination

`ProjectDeliveryCapabilities.Prepare` requests a brokered setup operation; it confers no authority
on its own. Core revalidates the enabled installation and grant, organization, accountable manager,
current project authority, approved staffing and exact active team membership before atomic setup.
Replays cannot restore removed participants or revoked scoped grants. Agent planning artifacts and
model reviews are untrusted proposals; current project scope, assignment and exact source candidate
checks remain authoritative in Core. Quality-stage reviewers may inspect the assigned candidate and
published developer validation evidence, but do not receive merge authorization by that read grant.

## Project diagnostic boundary

Project-health reads require current approved capabilities and project/reporting authority. They expose only
sanitized, exactly correlated work evidence. The human-only employee timeline boundary is unchanged.
Incident events are wake hints. The platform retains escalation deadlines, detects stale recipients, and
routes through the current hierarchy; SDK callbacks cannot choose arbitrary recipients or gain repair access.


Manager base types declare potential, not authority. Validate explicit baseType/profile consistency.
A manager needs a current project assignment and approved diagnostic/report grants. Custom recovery
hooks use existing authorized clients with stable incident/action keys; follow-up reports cannot extend
escalation deadlines or assert resolution. The platform alone confirms recovery.

## Hierarchical delivery authority

V2 assignments carry an explicit Task/Story/Epic/Release scope, exact principal, planning and scope revisions,
permitted outcomes and an immutable candidate. Only Task scope carries real sprint authority. Release membership
does not grant board, artifact or repository access. Events trigger authorized current-state reads; they never
authorize execution. Independent Technical Review permits trusted task integration into its story; task QA
tests that exact integrated commit. Aggregate acceptance binds the complete repository/document candidate.
Agents never obtain unrestricted merge credentials. Candidate archives are bounded, digest-checked and extracted
only into SDK-owned temporary directories; source mutation invalidates the review. Partial promotion receipts
survive failures and successful integrations are never automatically reverted.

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

## Authorized diff pages (4.4.0)

`ReviewGitMergeRequest.IncludePatch=false` requests reference metadata. `DiffRead` uses the existing reviewed merge-review grant and rechecks current assignment, publication and source/target on every read. Pages carry an exact patch digest, contiguous offsets and bounded size; they convey no new repository or merge authority. An incomplete or changed read cannot approve. Generated/dependency additions are returned as actionable rework, never silently omitted from an approval. Source remains untrusted input throughout page inspection and synthesis.

`BranchDiffTechnicalReview` binds model content to the validated page and final candidate in SDK
code. Model-generated commit identifiers or offsets cannot select provenance. The model supplies
findings and the substantive decision; authorization, source/target freshness and complete ordered
coverage remain SDK/platform checks. Approval cannot erase an unresolved page finding.

## Artifact QA rework inputs

SDK 4.4.0 requires one platform-selected current-cycle author outcome for artifact QA. It rejects ambiguous historical envelopes before reading documents or invoking inference. Deploy the matching platform dispatcher before retrying old queued assignments. Review evidence remains untrusted input, not permission or a waiver; required API and feasibility claims need independent version-specific evidence.

## Routine incident recovery (4.4.0)

Routine incident recovery uses only model-visible reads and idempotent tracked delegation or
work comments within the existing broker grants. It excludes chat replay, document mutation,
spending and approval changes. Incident evidence and model classifications confer no authority.
Owner input requires an explicit requirement; a failure or investigation alone is not approval.

## Legacy managed compute dependency restore (4.7 compatibility)

`ExecuteComputeCommandRequest.NodeDependencies` binds public npm tarballs to the exact candidate lockfile. `DeliveryNodeDependencies.Read` accepts npm lockfiles 2/3, registry.npmjs.org HTTPS tarballs and SHA-512 integrity; unsupported registries, local/git dependencies and conflicting or missing integrity fail closed. This optional operation requires current installation and scoped `compute.execute.v1` plus `network.outbound.v1` authority. Declarations are requests, never grants. An npm-only scoped grant does not authorize general VM networking or a public endpoint.

The provider validates both recorded grants at dispatch and rechecks current authority during download/transfer and before execution. It rejects private/host/metadata DNS destinations, redirects, credentials, unbounded bytes and integrity mismatches. Packages are never extracted or executed on the provider host. Verified tarballs populate a guest-only offline npm cache; `npm ci` checks the actual source lockfile before tests/build. Unknown command outcomes remain fenced and cannot silently replay. Installation is not acceptance: exact-source tests, web build, HTTP proof and independent review still follow.

Delegation execution context is restored only from a freshly authorized delegation read. Transport context cannot replace its organization, project, team or task binding. Missing transport metadata may be completed from that read; this creates no new capability or resource authority.

## Reviewed remote MCP (SDK 5.8.0)

`kind: remote-mcp` with protocol minimum 2.6 is a distinct host-owned mode. It is
not an OAuth connector and cannot declare workload code, raw network access,
credentials, configuration, connection objects, events, UI or model tools.
Any publisher may declare its own endpoint; **a human approves that endpoint at
install review**, and a valid manifest grants nothing.

Validation is structural rather than identity-pinned:

- The endpoint is `https` on port 443 with a public DNS host (no IP literals,
  `localhost`, `.local`, `.internal` or `.home.arpa`), a path, and no userinfo,
  query or fragment. The host still resolves it to public IPv4 only at dispatch.
- `api-key` authentication uses an `X-` header; `bearer` uses `Authorization`.
  `Cookie`, `Host` and other headers are rejected.
- `reviewedRemoteMcp.tools` maps every provided capability to exactly one remote
  tool with `effect: read`. Remote writes are rejected in this mode.
- Input and output schemas must stay inside `ClosedJsonSchema`: closed objects,
  bounded strings and arrays, depth at most 8, and no `$ref`, combinators or
  patterns. The trusted host enforces the same schemas on every input and result.

Keys must enter the trusted native host UI, remain in encrypted scope-bound
storage and be injected only by the broker. The SDK never exposes a key-bearing
client. Account identity must come from authenticated host bindings, not model
arguments. Rotation/revocation invalidates generation-bound work and results.
The retired closed 2.5 RealtyLeads profile is rejected; update such plugins to 2.6.

## Pinned compute evidence archives (5.7.1)

`PlatformComputeClient.ExportEvidenceAsync` submits one asynchronous `compute.execute.v1` operation for a source/build/script/hash/length-bound browser archive of any size (since 5.24.0; it was capped at 4 MiB). Providers derive guest paths and stream the archive to Core in 1 MiB parts under the live dispatch; callers supply no URLs, paths or credentials. Ordinary command output remains limited to 8 KiB. `ReadEvidenceAsync` uses bounded authorized `compute.read.v1` pages inside one callback, checks identity/length/offset and final SHA-256, and never reexecutes a browser test. `ReadEvidenceToAsync` streams into a caller stream for large archives. Cancellation retains the operation; a later callback can repeat artifact reads. Status responses contain metadata only.

### Static build transfer

`PlatformComputeClient.StageBuildAsync` uses existing installation-scoped operating-state capabilities. Build parts are bound to the exact source, archive digest, length, offset and part digest. The SDK exposes no provider connection, input URL, host path or cross-installation selector. Core independently verifies staged bytes before compute admission and serves input only to the signed, current authorized dispatch. `UploadBuildAsync` changes no command replay policy and grants no network authority.

### Legacy optional-test recovery

Node readiness may re-enter only the exact older `npm test` recipe after a completed exit-1 missing-script result, a matching request identity, unchanged authoritative archive and an absent declared test. It preserves the failed receipt, observes the existing restore job and obtains fresh adjacent validation/publication evidence. This exception does not replay unknown application effects or ignore a declared failing test. All current compute grants and source/generation fences remain in force.


## Durable corrective delivery

`DeliveryCorrectionCoordinator` discovers bounded current manager-owned handoffs before optional incident reporting. It uses normal board, delivery and sprint capabilities with stable keys. `work.delivery.correction.coordinate.v1` only binds same-project, manager-owned corrective work and verified follow-up acceptance; it grants no source access, scope changes, spending, staffing or document approval. Current platform checks remain authoritative. Incident reporting is tool-free and cannot authorize execution or erase a retained handoff.

Resource fulfillment delegates only a reviewed project resource plan to a trusted host handler.
The agent receives no host installer, shell, credential or package-record mutation authority.
Current reporting authority, granted resource decision capability, artifact digests and actual
verification remain independent checks. Changed events are wake hints, never execution grants.

Preparation can fail before a plan exists. A nullable plan or retained dependency failure
cannot enter approval or installation. Catalog credentials remain in trusted platform
configuration and are never passed to requesting agents or model review.


## Verified delivery completion (5.29.0)

The model-hidden `platform.workstream.delivery.complete.v1` requires its own reviewed grant and the current active accountable manager. It records completion only against a completed explicit final-product plan, current scope revision and current accepted project source, with no unresolved findings or remaining work. Receipt, project state and outbox are committed together. No scope change, public-launch authority, lifecycle-stage jump, credential or host access is granted. Replays retain the accepted result; stale or different commands fail closed.


## Document evidence and rework (5.38.0)

`DocumentEvidence` re-reads authorized exact accepted revisions and checks their content digests. `DocumentResearch` offers only granted public research reads, bounds page observations and treats retrieved text as untrusted evidence. It never supplies calendar or host tools. `DocumentWork` retains attempt-bound drafts, validates retained artifact ownership and publishes identities through typed artifact commands. A model's request for resolution is a blocked outcome, not approval. `WorkRequirementResolution` binds inference-authored choices to code-owned authority, source evidence and material dependency identity, then re-reads the current decision. Callback observation reuse never crosses a lease, model turn or effect; exact source, decision, item and authority reads remain fresh.

## Automatic hiring

Headquarters classifies verified access and enforces owner risk thresholds. Agents consume the resulting hiring mode and cannot assign a rating. Never treat catalog metadata or a risk label as a grant.

## Repository pipelines

Use `platform.pipeline.software.v1` through `Platform.Pipelines.SoftwareAsync` for
itemized requests and current decisions. Only the owner can configure delegation.
The grant alone never authorizes a decision or software use. Re-read state on
pipeline changes. A repository proposal binds the declaration path to a project.
Build access, software approvals and activation are separate decisions.
