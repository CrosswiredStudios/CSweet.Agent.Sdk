# Generated capability reference

`PlatformCapabilities.WorkstreamAdvanceLifecycle` requests `platform.workstream.lifecycle.advance.v1` for the accountable manager to record verified phase changes.

`platform.workstream.outcomes.read.v1` reads approved project requirements. An assigned team member sees the current brief with an explicit coverage restriction. The accountable manager and active supervisors can inspect evidence references and retained revisions.

`platform.workstream.outcomes.reconcile.v1` lets the current accountable manager reconcile project links against a reviewed basis. It requires a separate grant and is hidden from the model. It cannot decide a policy or mark an outcome verified.

`platform.workstream.delivery.complete.v1` records verified project delivery. The current accountable manager must supply a completed final-product plan, its current scope revision and the exact current accepted scope source. It cannot change scope, skip lifecycle approvals or authorize public launch. This native operation is hidden from models; installations require an explicit reviewed grant.

`work.delivery.correction.coordinate.v1` binds manager-authorized corrective tasks and exact follow-up acceptance. It does not grant board creation, staffing, spending or scope changes; their existing grants remain required.

## Enterprise account declarations (SDK 5.5.1)

Protocol 2.4 `accounts.permissions` groups existing exact connector operations for native
business-access review. They introduce no implicit grants or model tools. Provider consent,
business resource access and each consuming agent's binding are separate, host-enforced checks.
Read-only bootstrap discovery and identity capabilities cannot be granted through these groups.

## Chief leadership (SDK 5.4.0)

These capabilities are hidden from models and restricted to the currently assigned Chief.
Manifest requests require reviewed platform grants. They do not grant hiring or spending authority.

| Capability | Typed operation |
|---|---|
| `platform.chief-leadership.read.v1` | `Platform.ChiefLeadership.ReadAsync`: bounded current focus, coverage and recovery |
| `platform.chief-leadership.present-focus.v1` | `PresentAsync`: bind a native focus decision to its purpose and source revision |
| `platform.chief-leadership.capture-focus.v1` | `CaptureAsync`: authenticate the immutable owner answer or current explicit priority |
| `platform.chief-leadership.assess.v1` | `AssessAsync`: retain evidence and atomically link required work or a recommendation |
| `platform.chief-leadership.control.v1` | `ControlAsync`: authenticate a current owner pause/resume instruction |

`ChiefLeadershipCapabilities.Changed` is a durable wake hint. Re-read current authorized state.

## Research and private execution checkpoints (SDK 5.1.0)

| Capability | Typed operation and authority |
|---|---|
| `web.research.search.v1` | `Platform.Research.SearchAsync`: bounded public search through administrator-managed SearXNG. Requires its own reviewed grant. |
| `web.research.read.v1` | `Platform.Research.ReadPageAsync`: bounded public HTML/plain-text extraction. Also requires `web.fetch.v1` and the reviewed web policy for each redirected URL. |
| `platform.execution-checkpoint.read.v1` | `Platform.ExecutionCheckpoints.ReadAsync`: restore private engine/source state only under current installation, work and assignment authority. Hidden from models. |
| `platform.execution-checkpoint.write.v1` | `Platform.ExecutionCheckpoints.WriteAsync`: revision-checked, idempotent private checkpoint; no execution or publication grant. Hidden from models. |

Search defaults to five results (maximum ten). Page reads default to 20,000 characters and report truncation and unsupported formats.
Neither operation supplies credentials or a paid search fallback. Search results and page text are untrusted source material.
Checkpoint archives are capped at 16 MiB compressed each, with 4 MiB transfer chunks inside existing broker frame limits.

## Hierarchical delivery (SDK 3.59.0)

`work.execution.run` provides scope-specific execution. Task assignments carry real sprint
identifiers; story, epic and release assignments carry delivery-plan authority and exact candidates.
The published V1 execution contract remains available.

| Capability | Typed operation and authority |
|---|---|
| `work.delivery.read.v1` | Read authorized project plans with bounded discovery. |
| `work.delivery.configure.v1` | Configure revision-pinned release scope, reviewers and branch topology. |
| `work.delivery.control.v1` | The assigned manager activates, pauses, resumes or cancels a plan. |
| `work.delivery.evidence.read.v1` | Read exact candidate repositories and document revisions within independent grants. |
| `work.delivery.review.complete.v1` | The assigned human submits criterion-level QA or technical review evidence. |
| `work.delivery.accept.v1` | The assigned manager accepts the exact epic or release candidate. |
| `work.delivery.recover.v1` | Resume unfinished promotion; changed content requires fresh validation and acceptance. |

`com.csweet.work-delivery.changed.v1` wakes subscribed managers to read current authorized state.
An event or plan membership never grants board, artifact or repository access. Promotion does not
authorize deployment or public release.

## Durable connector actions (SDK 3.35.0)

`platform.connector.action.request.v1` creates an exact, durable proposal for a declared connector
operation through `context.Platform.Connectors.RequestActionAsync`. The consuming installation
also needs its independent grant and binding for the requested provider capability. The host derives
the account and approver; no request can supply credentials, an installation identity or a destination.
`platform.connector.action.read.v1` reads only the caller's action through `ReadActionAsync`.
`platform.connector.action.cancel.v1` independently grants `CancelActionAsync` for the caller's
unstarted actions. It cannot undo provider effects or hide an uncertain outcome. Action reads now
include bounded authoritative decision feedback; feedback cannot modify or authorize another plan.
Use a stable domain idempotency key, persist the returned action ID, and subscribe to
`com.csweet.connector.action.changed.v1` for wake hints. Read current authoritative status before
advancing work. AwaitingApproval and Approved are not provider success. Indeterminate requires
reconciliation or a visible block, never resubmission with a new key. These controls are not model-visible tools.

This file is checked against `CSweet.Agent.SDK.CapabilityCatalog` by
`CapabilityReferenceDocumentationTests`; adding a capability without documenting it fails the SDK
test gate. Agent and service code must use typed SDK constants rather than repeat wire names.

`CapabilityCatalog.ByService` provides the same names grouped by owning service or feature, while
`CapabilityCatalog.All` and `CapabilityCatalog.IsKnown(...)` support manifest validation and audit
tests.

The platform runtime registry supplies the tool name, full input/output JSON Schemas, scope
resolver, risk class, timeout and size limits, quota class, approval behavior, and owning service.
Provider capabilities supply those fields in their signed manifest-v2 descriptor. `tools/list`
returns only the intersection of this registry, the approved manifest revision, the live
installation grant, and an active same-organization provider binding. Being listed here never
grants access; even baseline operations such as `ask_user` require an explicit grant.

| Capability class | Scope | Risk | Approval | Schema source | Owner |
|---|---|---|---|---|---|
| Read/query | Server-resolved organization or installation | Read-only | None | Runtime registry | Named platform service |
| Explicit low-risk mutation | Server-resolved resource | Advisory write | Policy-dependent | Runtime registry | Named platform service |
| Proposal/action staging | Server-resolved resource | Sensitive write | Always creates an approval | Runtime registry | Named platform service |
| Provider capability | Bound provider installation in the same organization | Manifest-declared | Manifest/policy-declared | Hashed manifest-v2 descriptor | Provider package |

## Assistant

- `AssistantCapabilities.Converse` â€” `assistant.converse.v1`
- `AssistantCapabilities.SummarizeActivity` â€” `assistant.summarize-activity.v1`
- `AssistantCapabilities.PlanWork` â€” `assistant.plan-work.v1`

## Agent lifecycle and configuration

- `AgentConfigurationCapabilities.Describe` â€” `agent.configuration.describe.v1`
- `AgentConfigurationCapabilities.Update` â€” `agent.configuration.update.v1`
- `AgentLifecycleCapabilities.CompleteOnboarding` â€” `agent.onboarding.complete.v1`

## Agent catalog

- `AgentCatalogCapabilities.Search` â€” `platform.agent-catalog.search.v1`

This read-only grant allows an agent to search installed, local-directory, first-party, and
marketplace agent listings through the SDK-managed platform tool. It does not authorize preview, import,
installation, grant changes, hiring, assignment, or spending.

## Platform

- `PlatformCapabilities.LlmChatStream` â€” `platform.llm.chat-stream.v1`
- `PlatformCapabilities.BusinessProfileRead` â€” `platform.business-profile.read.v1`
- `PlatformCapabilities.BusinessProfileUpdateExplicit` â€” `platform.business-profile.update-explicit.v1`
- `PlatformCapabilities.BusinessProfileProposeUpdate` â€” `platform.business-profile.propose-update.v1`
- `PlatformCapabilities.OrganizationSnapshotRead` â€” `platform.organization.snapshot.read.v1`
- `PlatformCapabilities.BusinessPatternSearch` â€” `platform.business-pattern.search.v1`
- `PlatformCapabilities.WorkstreamPlanPropose` â€” `platform.workstream.plan.propose.v1`
- `PlatformCapabilities.WorkstreamRead` â€” `platform.workstream.read.v1`
- `PlatformCapabilities.WorkstreamPlanProposeV2` â€” `platform.workstream.plan.propose.v2`
- `PlatformCapabilities.WorkstreamChangePropose` â€” `platform.workstream.change.propose.v1`
- `PlatformCapabilities.WorkstreamGateRead` â€” `platform.workstream.gate.read.v1`
- `PlatformCapabilities.WorkstreamGateSubmit` â€” `platform.workstream.gate.submit.v1`
- `PlatformCapabilities.WorkstreamGateDecide` â€” `platform.workstream.gate.decide.v1`
- `PlatformCapabilities.PortfolioRead` â€” `platform.management.portfolio.read.v1`
- `PlatformCapabilities.TeamRosterReadV2` â€” `platform.team-roster.read.v2`
- `PlatformCapabilities.DecisionRequest` â€” `platform.decision.request.v1`
- `PlatformCapabilities.DecisionRead` â€” `platform.decision.read.v1`
- `PlatformCapabilities.DecisionDecide` â€” `platform.decision.decide.v1`
- `PlatformCapabilities.WorkforceSearch` â€” `platform.workforce.search.v1`
- `PlatformCapabilities.WorkforcePlanPropose` â€” `platform.workforce-plan.propose.v1`
- `PlatformCapabilities.FinanceProfileRead` â€” `platform.finance-profile.read.v1`
- `PlatformCapabilities.FinanceProfileProposeUpdate` â€” `platform.finance-profile.propose-update.v1`
- `PlatformCapabilities.BudgetEvaluate` â€” `platform.budget.evaluate.v1`
- `PlatformCapabilities.ApprovalPropose` â€” `platform.approval.propose.v1`
- `PlatformCapabilities.ManagementCycleRead` â€” `platform.management-cycle.read.v1`
- `PlatformCapabilities.UserInputRequest` â€” `platform.user-input.request.v1`
- `PlatformCapabilities.HiringRecommendationList` â€” `platform.hiring-recommendation.list.v1`
- `PlatformCapabilities.HiringRecommendationUpsert` â€” `platform.hiring-recommendation.upsert.v1`
- `PlatformCapabilities.HiringRecommendationResolve` â€” `platform.hiring-recommendation.resolve.v1`
- `PlatformCapabilities.HiringRecommendationWithdraw` â€” `platform.hiring-recommendation.withdraw.v1`
- `PlatformCapabilities.ResourceChangePropose` â€” `platform.management.resource-change.propose.v1`
- `PlatformCapabilities.ResourceChangeRead` â€” `platform.management.resource-change.read.v1`
- `PlatformCapabilities.ResourceChangeDecide` â€” `platform.management.resource-change.decide.v1`
- `PlatformCapabilities.HiringWorkflowStage` â€” `platform.hiring-workflow.stage.v1`
- `PlatformCapabilities.UserActionSuggest` â€” `platform.user-action.suggest.v1`

### Infrastructure delivery

- `PlatformCapabilities.InfrastructureEnvironmentRead` â€” `platform.infrastructure.environment.read.v1`
- `PlatformCapabilities.InfrastructureStateWrite` â€” `platform.infrastructure.state.write.v1`
- `PlatformCapabilities.InfrastructureChangePropose` â€” `platform.infrastructure.change.propose.v1`
- `PlatformCapabilities.InfrastructureChangeRead` â€” `platform.infrastructure.change.read.v1`
- `PlatformCapabilities.InfrastructureOperationExecute` â€” `platform.infrastructure.operation.execute.v1`
- `PlatformCapabilities.InfrastructureReconcile` â€” `platform.infrastructure.reconcile.v1`
- `PlatformCapabilities.InfrastructureDeploymentContractPublish` â€” `platform.infrastructure.deployment-contract.publish.v1`
- `PlatformCapabilities.InfrastructureFileTransfer` â€” `platform.infrastructure.file-transfer.v1`
- `InfrastructureCapabilityNames.EnvironmentRead` â€” `platform.infrastructure.environment.read.v1`
- `InfrastructureCapabilityNames.StateWrite` â€” `platform.infrastructure.state.write.v1`
- `InfrastructureCapabilityNames.ChangePropose` â€” `platform.infrastructure.change.propose.v1`
- `InfrastructureCapabilityNames.ChangeRead` â€” `platform.infrastructure.change.read.v1`
- `InfrastructureCapabilityNames.OperationExecute` â€” `platform.infrastructure.operation.execute.v1`
- `InfrastructureCapabilityNames.Reconcile` â€” `platform.infrastructure.reconcile.v1`
- `InfrastructureCapabilityNames.DeploymentContractPublish` â€” `platform.infrastructure.deployment-contract.publish.v1`
- `InfrastructureCapabilityNames.FileTransfer` â€” `platform.infrastructure.file-transfer.v1`

- `PlatformCapabilities.TeamRosterRead` â€” `platform.team-roster.read.v1`

`TeamRosterRead` is resolved from the authenticated installation to its active agent employee and
sole eligible team. It exposes bounded employee IDs, display names, human/agent type, company and
team roles, relationship, presence, and complete role-coverage counts. It never exposes email,
application-user IDs, installation or package identity, permissions, credentials, costs, prompts,
memory, or unrelated employees. Team membership does not grant any other authority.

- `PlatformCapabilities.ProjectAssignmentRead` — `platform.project-assignment.read.v1`

`ProjectAssignmentRead` is resolved from the authenticated installation to its active agent
employee and single assigned project (workstream). It returns the workstream, team, board, role,
and revision, or null when unassigned. The platform guarantees at most one active project
assignment per agent. Assignment never implies chat, board, tool, memory, or agent-to-agent
access beyond the caller's scoped grants.

### Documents and design packages

- `PlatformCapabilities.ArtifactDecideV2` â€” `platform.artifact.decide.v2`

### Generic delivery evidence

- `PlatformCapabilities.ToolchainCatalogRead` â€” `platform.toolchain.catalog.read.v2`
- `PlatformCapabilities.BuildRequest` â€” `platform.build.request.v2`
- `PlatformCapabilities.BuildRead` â€” `platform.build.read.v2`
- `PlatformCapabilities.BuildClaim` â€” `platform.build.claim.v1`
- `PlatformCapabilities.BuildHeartbeat` â€” `platform.build.heartbeat.v1`
- `PlatformCapabilities.BuildReport` â€” `platform.build.report.v2`
- `PlatformCapabilities.BuildCancel` â€” `platform.build.cancel.v1`
- `PlatformCapabilities.ValidationRead` â€” `platform.validation.read.v2`
- `PlatformCapabilities.PreviewCreate` â€” `platform.preview.create.v2`
- `PlatformCapabilities.PreviewRead` â€” `platform.preview.read.v2`
- `PlatformCapabilities.EvaluationPlan` â€” `platform.evaluation-session.plan.v1`
- `PlatformCapabilities.EvaluationRead` â€” `platform.evaluation-session.read.v1`
- `PlatformCapabilities.EvaluationReport` â€” `platform.evaluation-session.report.v1`
- `PlatformCapabilities.ReleaseReadinessRead` â€” `platform.release-readiness.read.v1`
- `PlatformCapabilities.ReleaseReadinessSubmit` â€” `platform.release-readiness.submit.v1`
- `PlatformCapabilities.PublicationPropose` â€” `platform.publication.propose.v1`

These grants operate on generic Workstream-scoped resources. Profile and type keys carry domain
meaning; capability names must not be specialized for individual industries.

- `PlatformCapabilities.ArtifactCreate` â€” `platform.artifact.create.v1`
- `PlatformCapabilities.ArtifactRead` â€” `platform.artifact.read.v1`
- `PlatformCapabilities.ArtifactRevise` â€” `platform.artifact.revise.v1`
- `PlatformCapabilities.ArtifactSubmit` â€” `platform.artifact.submit.v1`
- `PlatformCapabilities.ArtifactDecide` â€” `platform.artifact.decide.v1`
- `PlatformCapabilities.ArtifactRequestAccess` â€” `platform.artifact.request-access.v1`
- `PlatformCapabilities.ArtifactPackageCreate` â€” `platform.artifact-package.create.v1`
- `PlatformCapabilities.ArtifactPackageRead` â€” `platform.artifact-package.read.v1`
- `PlatformCapabilities.ArtifactPackageSubmit` â€” `platform.artifact-package.submit.v1`
- `PlatformCapabilities.ArtifactPackageDecide` â€” `platform.artifact-package.decide.v1`

Artifact tool exposure is only the first authorization check. Except for organization-scoped
creation, every agent operation also requires an active grant for the exact artifact and action;
folders, chats, assignments, packages, and job titles do not confer access. Package operations
check every member independently. Agents use `ArtifactRequestAccess` to create a human-reviewed
request and can resume from `ArtifactEvents.AccessDecision`, whose payload deliberately excludes
document content.

## Memory

- `MemoryCapabilities.BusinessRead` â€” `memory.business.read.v1`
- `MemoryCapabilities.BusinessPropose` â€” `memory.business.propose.v1`
- `MemoryCapabilities.UserRead` â€” `memory.user.read.v1`
- `MemoryCapabilities.UserPropose` â€” `memory.user.propose.v1`

## Communication

- `CommunicationCapabilities.ChatRead` â€” `communication.chat.read.v1`
- `CommunicationCapabilities.ChatCreate` â€” `communication.chat.create.v1`
- `CommunicationCapabilities.ChatModify` â€” `communication.chat.modify.v1`
- `CommunicationCapabilities.ChatDelete` â€” `communication.chat.delete.v1`
- `CommunicationCapabilities.MessageSend` â€” `communication.message.send.v1`
- `CommunicationCapabilities.CoordinationStart` â€” `communication.coordination.start.v1`
- `CommunicationCapabilities.CoordinationStartWork` â€” `communication.coordination.start-work.v1`
- `CommunicationCapabilities.CoordinationStartBoard` â€” `communication.coordination.start-board.v1`
- `CommunicationCapabilities.CoordinationRespond` â€” `communication.coordination.respond.v1`
- `CommunicationCapabilities.CoordinationRead` â€” `communication.coordination.read.v1`
- `CommunicationCapabilities.CoordinationList` â€” `communication.coordination.list.v1`
- `CommunicationCapabilities.CoordinationResume` â€” `communication.coordination.resume.v1`
- `CommunicationCapabilities.CoordinationCancel` â€” `communication.coordination.cancel.v1`
- `CommunicationCapabilities.MessageIngest` â€” `communication.message.ingest.v1`
- `CommunicationCapabilities.Send` â€” `communication.send.v1`
- `CommunicationCapabilities.WorkspaceApply` â€” `communication.workspace.apply.v1`
- `CommunicationCapabilities.IdentityAssign` â€” `communication.identity.assign.v1`
- `CommunicationCapabilities.LinkCodeRegister` â€” `communication.link-code.register.v1`

## Management and product leadership

- `CapabilityNames.Management.StatusReport` — `platform.management.status-report.v1`: submit the caller's report for an authorized management review. A manifest request requires installation approval; it does not grant reporting authority by itself.

- `ManagementCapabilities.CheckIn` â€” `management.check-in.v1`
- `ProductManagementCapabilities.RoleBrief` â€” `management.product-role-brief.v1`
- `ProductManagementCapabilities.PlanReview` â€” `management.product-plan.review.v1`
- `ProductManagementCapabilities.Escalation` â€” `management.product-escalation.v1`
- `ProductManagementCapabilities.Plan` â€” `product-management.plan.v1`
- `ProductManagementCapabilities.ContextUpdate` â€” `product-management.context.update.v1`

## Work management

New governed software-board mutations:

- `WorkBoardCapabilities.Configure` â€” `work.board.configure`
- `WorkBoardCapabilities.ConfigureColumns` â€” `work.board.columns.configure`
- `WorkOrchestrationCapabilities.ConfigureSoftwareTemplate` â€” `work.orchestration.software-template.configure`
- `WorkOrchestrationCapabilities.ConfigureProfile` â€” `work.orchestration.profile.configure.v1`
- `WorkFlowMetricCapabilities.Read` â€” `work.flow-metrics.read.v1`

Work-management capabilities require both an approved package capability and a live scoped grant
on the organization or board. SDK calls never bypass the board grant model. Mutation requests
include an idempotency key and, where applicable, the last observed resource revision.
Comment updates and deletions are author-scoped: the platform permits an agent to change only
comments its own installation created, and rejects a stale expected revision rather than
overwriting a concurrent edit. Deletion is soft, so the comment's activity and audit history
remain durable while the body disappears from reads.

- `WorkBoardCapabilities.Read` â€” `work.board.read`
- `WorkBoardCapabilities.Create` â€” `work.board.create`
- `WorkItemCapabilities.Read` â€” `work.item.read`
- `WorkItemCapabilities.Start` â€” `work.item.start`
- `WorkItemCapabilities.Create` â€” `work.item.create`
- `WorkItemCapabilities.ReadTypes` â€” `work.item.types.read.v1`
- `WorkItemCapabilities.RevisePlanning` â€” `work.item.planning.revise.v1`
- `WorkItemCapabilities.PlanningChangeSet` â€” `work.item.planning.change-set.v1`
- `WorkItemCapabilities.DecideApproval` â€” `work.item.approval.decide.v1`
- `WorkItemCapabilities.FinalizeDelivery` â€” `work.item.delivery.finalize`
- `WorkItemCapabilities.Comment` â€” `work.item.comment`
- `WorkItemCapabilities.ReadComments` â€” `work.item.comments.read`
- `WorkItemCapabilities.CommentUpdate` â€” `work.item.comment.update.v1`
- `WorkItemCapabilities.CommentDelete` â€” `work.item.comment.delete.v1`
- `WorkItemCapabilities.Estimate` â€” `work.item.estimate`
- `WorkItemCapabilities.Move` â€” `work.item.move`
- `WorkItemCapabilities.Complete` â€” `work.item.complete`
- `WorkItemCapabilities.Cancel` â€” `work.item.cancel`
- `WorkItemCapabilities.Reopen` â€” `work.item.reopen`
- `WorkItemCapabilities.Transfer` â€” `work.item.transfer`
- `WorkItemCapabilities.QualitySubmit` â€” `work.item.quality.submit`
- `WorkSprintCapabilities.Read` â€” `work.sprint.read`
- `WorkSprintCapabilities.Create` â€” `work.sprint.create`
- `WorkSprintCapabilities.Start` â€” `work.sprint.start`
- `WorkSprintCapabilities.Complete` â€” `work.sprint.complete`
- `WorkSprintCapabilities.Cancel` â€” `work.sprint.cancel`
- `WorkSprintCapabilities.ManageScope` â€” `work.sprint.scope.manage`
- `WorkSprintCapabilities.ManageCapacity` â€” `work.sprint.capacity.manage`
- `WorkSprintCapabilities.CarryOver` â€” `work.sprint.carryover`
- `WorkSprintCapabilities.ReadReports` â€” `work.sprint.report.read`
- `WorkAutomationCapabilities.Read` â€” `work.automation.read`
- `WorkAutomationCapabilities.Manage` â€” `work.automation.manage`
- `PersonalTodoCapabilities.Read` â€” `work.personal-todo.read.v1`
- `PersonalTodoCapabilities.Add` â€” `work.personal-todo.add.v1`
- `PersonalTodoCapabilities.Reorder` â€” `work.personal-todo.reorder.v1`
- `PersonalTodoCapabilities.Requeue` â€” `work.personal-todo.requeue.v1`
- `PersonalTodoCapabilities.Activate` â€” `work.personal-todo.activate.v1`
- `PersonalTodoCapabilities.Claim` â€” `work.personal-todo.claim.v1` (SDK runtime only)
- `PersonalTodoCapabilities.Complete` â€” `work.personal-todo.complete.v1` (SDK runtime only)
- `PersonalTodoCapabilities.Block` â€” `work.personal-todo.block.v1` (SDK runtime only)
- `PersonalTodoCapabilities.Release` â€” `work.personal-todo.release.v1` (SDK runtime only)
- `PersonalTodoCapabilities.Defer` â€” `work.personal-todo.defer.v1` (SDK runtime only)
- `PersonalTodoCapabilities.Update` â€” `work.personal-todo.update.v1`
- `PersonalTodoCapabilities.Archive` â€” `work.personal-todo.archive.v1`
- `PersonalTodoCapabilities.Restore` â€” `work.personal-todo.restore.v1`
- `CapabilityNames.WorkManagement.PersonalTodoCancel` â€” `work.personal-todo.cancel.v1`

### Board orchestration

- `WorkOrchestrationCapabilities.Read` â€” `work.orchestration.read`
- `WorkOrchestrationCapabilities.Preflight` â€” `work.orchestration.preflight`
- `WorkOrchestrationCapabilities.Start` â€” `work.orchestration.start`
- `WorkOrchestrationCapabilities.Pause` â€” `work.orchestration.pause`
- `WorkOrchestrationCapabilities.ReplanV1` — `work.orchestration.replan.v1`
- `WorkOrchestrationCapabilities.Resume` â€” `work.orchestration.resume`
- `WorkOrchestrationCapabilities.Cancel` â€” `work.orchestration.cancel`
- `WorkOrchestrationCapabilities.Retry` â€” `work.orchestration.retry`
- `WorkOrchestrationCapabilities.Execute` â€” `work.execution.run`

## Source control and Git workspace

- `SourceControlCapabilities.TeamRepositoryOptions` â€” `source-control.repository.team-options.v2`
- `SourceControlCapabilities.ProvisionRepository` â€” `source-control.repository.provision.v2`

Git workspace operations are scoped to an assigned work item and its authoritative assignment
revision. Core derives the repository, base commit, and deterministic ticket branch. Agent
containers receive a credential-free tree without `.git`; provider credentials and installation
identifiers never appear in these contracts.

- `GitWorkspaceCapabilities.Prepare` â€” `git.workspace.prepare.v2`
- `GitWorkspaceCapabilities.Refresh` â€” `git.workspace.refresh.v2`
- `GitWorkspaceCapabilities.Inspect` â€” `git.workspace.inspect.v2`
- `GitWorkspaceCapabilities.Publish` â€” `git.workspace.publish.v2`
- `GitWorkspaceCapabilities.Cleanup` â€” `git.workspace.cleanup.v2`
- `GitMergeCapabilities.Review` â€” `git.merge.review.v2`
- `GitMergeCapabilities.Authorize` â€” `git.merge.authorize.v2`

## Web proxy

- `WebCapabilities.Fetch` â€” `web.fetch.v1`
- `WebCapabilities.Request` â€” `web.request.v1`
- `WebCapabilities.Render` â€” `web.render.v1`
- `WebCapabilities.Socket` â€” `web.socket.v1`

## Plugin runtime

- `PluginCapabilities.State` â€” `plugin.state.v1`

## Secure plugin operations

These provider-neutral broker capabilities keep credentials, provider upload sessions, and
operational storage outside plugin processes. Installations receive only the individual grants
declared and approved in their manifest.

- `CapabilityNames.ManagedActionExecute` â€” `platform.managed-action.execute.v1`
- `PlatformCapabilities.ManagedActionDecide` â€” `platform.managed-action.decide.v1` (restricted to the exact assigned agent-approver installation after a durable `com.csweet.managed-action.approval-requested.v1` event)
- `CapabilityNames.EngagementInboxUpsert` â€” `platform.engagement-inbox.upsert.v1`
- `CapabilityNames.MetricSnapshotWrite` â€” `platform.metric-snapshot.write.v1`
- `CapabilityNames.SynchronizationCheckpoint` â€” `platform.synchronization-checkpoint.v1`
- `PlatformCapabilities.AgentOperatingStateRead` â€” `platform.agent-operating-state.read.v1`
- `PlatformCapabilities.AgentOperatingStateWrite` â€” `platform.agent-operating-state.write.v1`
- `PlatformCapabilities.StaffingReplenishmentPropose` â€” `platform.management.staffing-replenishment.propose.v1`
- `PlatformCapabilities.StaffingReplenishmentRead` â€” `platform.management.staffing-replenishment.read.v1`
- `PlatformCapabilities.StaffingReplenishmentDecide` â€” `platform.management.staffing-replenishment.decide.v1`
- `CapabilityNames.MediaTransfer` â€” `platform.media.transfer.v1`

## Contribution rule

Every new platform capability must be added to the runtime registry and `CapabilityNames`, exposed
through an appropriate typed helper, included in `CapabilityCatalog.ByService`, documented here,
and covered by authorization, schema, quota, approval, and audit tests. Provider descriptors must
be valid, hashed manifest-v2 declarations.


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

`work.orchestration.approval.decide` (`WorkOrchestrationCapabilities.DecideApproval`) allows the assigned board manager to submit a reviewed approval or rejection through `Work.DecideApprovalStageAsync`. Requires a scoped board grant and stable decision idempotency key; this does not approve hiring, spending, or repository merges.

## Calendar

- `work.calendar.read.v1` â€” business scope; event ownership and reporting authority are checked on every operation.
- `work.calendar.create.v1` â€” business scope; event ownership and reporting authority are checked on every operation.
- `work.calendar.update.v1` â€” business scope; event ownership and reporting authority are checked on every operation.
- `work.calendar.cancel.v1` â€” business scope; event ownership and reporting authority are checked on every operation.
- `work.calendar.schedule.v1` â€” business scope; event ownership and reporting authority are checked on every operation.
## Generic compute

The typed compute client uses compute.provision/read/list/start/stop/restart/destroy/execute.v1 and network.publish-port.v1. Port publication additionally requires network.inbound.v1. Each action has independent current scoped constraints; provisioning alone grants neither inbound access nor port publishing. OS, template, resource, lifetime and persistence limits stay broker-owned. See [compute](docs/compute.md).


| Capability | Purpose |
| --- | --- |
| `compute.provision.v1` | Request an environment under template, resource, lifetime and persistence constraints. |
| `compute.read.v1` | Read the caller's environment or operation result. |
| `compute.list.v1` | Bounded discovery within an authorized workstream. |
| `compute.start.v1` | Start an owned environment at the expected generation. |
| `compute.stop.v1` | Stop an owned environment at the expected generation. |
| `compute.restart.v1` | Restart an owned environment at the expected generation. |
| `compute.destroy.v1` | Request destruction and await confirmed teardown. |
| `compute.execute.v1` | Queue a bounded guest command. |
| `network.inbound.v1` | Independently authorize inbound guest access; not a direct SDK mutation. |
| `network.publish-port.v1` | Publish an explicitly permitted guest port with a bounded lifetime. |
`source-control.personal-work.reserve.v1` permits an opted-in agent to reserve one deterministic private repository for its own Ready personal ticket without claiming the ticket or preparing a workspace. The request is revision-fenced and cannot select credentials, providers, refs, or another owner.

`source-control.personal-work.prepare.v1` permits preparation of an owned, actively claimed personal ticket in a private C-Sweet repository. It is a separate installation approval; it does not permit choosing repositories, credentials, refs, merging, or networking.

## On-demand source history (SDK 5.74.0)

Declare `GitWorkspaceCapabilities.History` (`git.history.read.v1`) with `modelVisible: false`.
Workspace and deployment reads also require `GitWorkspaceCapabilities.Inspect`.
Review publication reads also require `GitMergeCapabilities.Review`.
The SDK supplies assignment-bound functions after source selection.

## Isolated source snapshots (SDK 3.46.1)

`git.workspace.sync.v1` transfers an authorized workspace snapshot through Core. `context.Platform.Git.MaterializeAsync` creates a runtime-local writable copy and returns its local path; the platform path from Prepare is an opaque workspace location, not a shared filesystem mount. `UploadAsync` sends edited files back before inspection/publication. Existing edits are preserved on repeated materialization; after runtime loss, the latest uploaded snapshot is restored.

SDK 5.17.0 adds Git access for the same assigned workspace: `context.Platform.Git.CloneAsync`, `FetchAsync`, `CommitAsync`, and `PushAsync`. They need no additional capability declaration. The platform authorizes each Git exchange for the assignment: reading needs the authority that `MaterializeAsync` needs, and pushing needs the authority that `PublishAsync` needs, so a role that cannot publish can clone and fetch but not push. The calls throw `NotSupportedException` on a platform that does not serve Git to runtimes; fall back to `MaterializeAsync` and `UploadAsync`.

Transfer requires the sync declaration plus existing preparation/publication authority for the exact assignment. No repository coordinates or credentials are accepted. Limits are 512 KiB compressed per snapshot, 16 MiB content and 4,096 files. Git metadata, redirected paths and traversal are rejected; local `.csweet` control files are excluded from uploads. An uploaded snapshot does not itself publish a commit.

## Task delivery and merge preferences (3.51.0)

- `TaskDeliveryCapabilities.Submit` — `source-control.task-review.submit.v1`
- `TaskDeliveryCapabilities.List` — `source-control.task-review.list.v1`
- `TaskDeliveryCapabilities.Read` — `source-control.task-review.read.v1`
- `TaskDeliveryCapabilities.Decide` — `source-control.task-review.decide.v1`
- `TaskDeliveryCapabilities.Quality` — `source-control.task-review.quality.v1`
- `TaskDeliveryCapabilities.Preferences` — `source-control.merge-preference.read.v1`
- `TaskDeliveryCapabilities.ChangePreference` — `source-control.merge-preference.change.v1`

These grants permit only current assigned review work and manager-authorized decisions. They do not grant an agent direct merge authority. Scope preferences require the current manager’s retained instruction and expected revision. QA snapshot sync does not permit publication.

## Project intake

Project intake operations do not grant project creation, membership changes, or hiring approval.

| Capability | Scope |
| --- | --- |
| `work.project-intake.retain.v1` | Agent's own source-bound human request |
| `work.project-intake.read.v1` | Agent's own source-bound human request |
| `work.project-intake.list.v1` | Agent's own source-bound human request |
| `work.project-intake.discover.v1` | Agent's own source-bound human request |
| `work.project-intake.choose.v1` | Agent's own source-bound human request |
| `work.project-intake.start.v1` | Agent's own source-bound human request |
| `work.project-intake.manager-request.v1` | Agent's own source-bound human request |
| `work.project-intake.staffing.v1` | Assigned Chief of Staff or project manager |
| `work.project-intake.assistance-list.v1` | Assigned Chief of Staff or project manager |
| `work.project-intake.manager-setup.v1` | Assigned Chief of Staff or project manager |

### Approved project delivery setup (3.59.0)

`work.project-delivery.prepare.v1` (`ProjectDeliveryCapabilities.Prepare`) attaches existing approved
staffing to an already approved project. Use `Platform.Projects.PrepareDeliveryAsync` with the current
project revision, staffing approval, explicit participant IDs and a stable project setup key. The host
revalidates the current installation grant, accountable manager, unexpired routine-staffing authority,
approved team, active memberships and removals. It never hires or moves employees. Setup, board-scoped
grants and assignment event outbox records commit together. Replay returns current setup without
restoring revoked participants or grants. The response includes an available profile reference; this
is discovery only, and a profile upgrade still uses the separate governed workstream change proposal.

## Project health and incidents (SDK 3.59.0)

- `platform.project-health.read.v1`: current health of an assigned project.
- `platform.project-health.diagnostics.read.v1`: bounded, sanitized incident evidence within current reporting authority.
- `platform.management.incident.read.v1`: discover pending incidents or read an authorized incident.
- `platform.management.incident.report.v1`: record a diagnosis and atomically route it to the reporter's manager.
- `platform.management.incident.forward.v1`: forward an incident outside the current recipient's responsibility.

Use `context.Platform.ProjectHealth`. Grants are independently reviewed; manifests never grant access.
Report and forward require the current revision and a stable idempotency key. No endpoint permits repairs,
caller-selected recipients, or resolving an incident by acknowledgement.

## Owner-controlled Chief hiring delegation

| Capability | Authority |
|---|---|
| `platform.hiring-policy.read.v1` | Read this active Chief’s authoritative owner preferences. |
| `platform.hiring-policy.capture-decision.v1` | Capture an immutable owner answer bound to this Chief and business. |
| `platform.hiring-candidate.select.v1` | Select an eligible candidate for this Chief’s recommendation; does not grant installation authority. |
| `platform.hiring-delegation.submit.v1` | Fill approved roles only under the owner’s plan-bound delegation and current limits. |

Policy changes cannot expand authority on old plans without an explicit owner action. Memory and events are context and wake hints; they are never execution grants.

## Delegation and tracking

Reviewed grants remain subject to current source, employee and resource authority.

- `work.delegation.create.v1`
- `work.delegation.read.v1`
- `work.delegation.respond.v1`
- `work.delegation.publish.v1`
- `work.delegation.cancel.v1`
- `work.tracking.follow.v1`
- `work.tracking.unfollow.v1`
- `work.tracking.read.v1`
- `work.tracking.progress.v1`
- `work.tracking.pending.v1`
- `work.tracking.processed.v1`

## Execution permissions

`runtime.internet.public.v1` (`RuntimePermissions.PublicInternet`) requests reviewed public TCP/UDP for the isolated runtime. It is hidden from callable MCP discovery and has no provider binding.

## Shared manager incident coordinator (SDK 4.4.0)

`CSweetManagerAgentBase` uses `ProjectIncidentReview` and `ManagerIncidentCoordinator` independently of specialist intake. Managers can override `GenerateIncidentOwnerReportAsync`, `CreateIncidentChatClient`, and `ExecuteIncidentResolutionAsync`; other callback-based agents can invoke the reusable coordinator explicitly.

`ProjectDiagnosticsPage.CurrentState` contains current project/work/decision facts, exact accepted document references and a server-generated evidence hash. Document references do not grant access: the coordinator reads exact revisions through `Platform.Artifacts` and verifies the project and digest. Analysis treats documents and errors as data, limits output to 2,048 tokens and two minutes, and falls back to current facts when analysis is unavailable. Owner reports carry two to four bounded intended-outcome options.

Required reviewed capabilities:
- `platform.management.incident.presentation.update.v1`: update the report or recovery outcome within current reporting authority, without changing routing or resolving the incident.
- `platform.management.incident.resolution.read.v1`: read a persisted human choice bound to the caller's durable turn or its retry lineage.

Subscribe to `ProjectHealthEvents.OwnerReportRequested` (`com.csweet.management.incident.owner-report-requested.v1`) for bounded refresh of existing open incidents. The platform persists this wake in an outbox; agents never poll for reports.

Resolution dispatch runs before delegation classification and specialist intake in both `AgentRuntimeWorker` and `AgentTestRuntime`. Only broker-derived answer context triggers it; message text cannot. Recovery uses existing granted management operations, pins mutation keys to the decision and target, and delegates execution outside the manager's remit. Longer management work uses authenticated canonical commitments, handled by the shared coordinator before specialist claim policies/task handlers. A queued request, completed inbox task, or manager assertion does not prove project recovery. Required spending, scope and document approvals remain enforced by platform services.

Deploy platform schema/broker support before package upgrades. Legacy grants keep factual reports; new grants must be reviewed rather than inferred from a manifest.

## Resource fulfillment

- `platform.resource.request.v1`: request an exact project capability and prepare its provisioning plan.
- `platform.resource.read.v1`: read own requests or requests within current project/manager authority.
- `platform.resource.decide.v1`: decide an exact request within the current reporting chain.

Approval queues trusted fulfillment; it is not evidence of readiness.

## Source-bound work issues (SDK 5.31.0)

- `work.issues.read.v1`: read authorized current issues and advice commissions.
- `work.issues.reconcile.v1`: reconcile responsibility on exact accepted sources within current board management grants.
- `work.issues.commission.v1`: persist scoped advice intent before idempotent dispatch. Advice grants no execution or acceptance.

`WorkIssueEvents.Changed` (`work.issues.changed.v1`) is a wake hint. Re-read current authorized cases;
replays and report wording do not grant authority or prove resolution.

## Owner contributions and current recovery (SDK 5.34.0)

- `work.issues.propose.v1`: contribute a source-bound finding to the current board owner without ticket-editing authority.
- `work.issues.proposal.decide.v1`: the current authorized owner accepts or declines a contribution against its exact revision.
- `work.recovery.read.v1`: read current facts about a visible blocked owner's operation. Facts are not an execution grant.

The SDK helpers are optional. Third-party agents can use these public JSON contracts and normal board/coordination commands directly.

`work.recovery.changed.v1` carries only an owner identity. Persist the wake with the authority
change, then read current authorized facts; delivery order or duplicates are not permissions.
Owner contribution decisions may supply code-bound `ReviewedIssues` references for the exact
canonical versions inspected. A platform conflict requires a fresh owner judgment.

## Project pipelines

An agent providing `work.pipeline.assess.v1` needs project scope, `platform.pipeline.read.v1`,
 `platform.pipeline.propose.v1` and `platform.build.request.v2`. Legacy recipes also use `platform.toolchain.catalog.read.v2`.
The base SDK checks the assigned assessment against current project state and proposes a matching certified
web recipe for owner review. `ProjectPipelineClient.DescribeDevelopmentAsync` gives developers the last
healthy commit, artifact identity, reference and most recent run status.

Use `platform.pipeline.read.v1` for assigned project status, `platform.pipeline.propose.v1` for reviewed build configuration and `platform.pipeline.qa-artifact.v1` for the current reviewer’s pinned site. Proposals require owner activation.

## Repository pipelines

Use `platform.pipeline.software.v1` through `Platform.Pipelines.SoftwareAsync` for
itemized requests and current decisions. Only the owner can configure delegation.
The grant alone never authorizes a decision or software use. Re-read state on
pipeline changes. A repository proposal binds the declaration path to a project.
Build access, software approvals and activation are separate decisions.
