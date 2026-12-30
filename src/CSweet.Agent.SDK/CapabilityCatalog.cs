using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>
/// Canonical serialized capability names understood by C-Sweet.
/// All SDK capability helpers must reference these constants rather than repeat wire strings.
/// </summary>
public static class CapabilityNames
{
    public static class WorkIssues
    {
        public const string Read = WorkIssueCapabilities.Read;
        public const string Reconcile = WorkIssueCapabilities.Reconcile;
        public const string Commission = WorkIssueCapabilities.Commission;
        public const string Propose = WorkIssueCapabilities.Propose;
        public const string DecideProposal = WorkIssueCapabilities.DecideProposal;
    }
    public static class WorkRecovery
    {
        public const string Read = WorkRecoveryCapabilities.Read;
    }

    public static class Resources
    {
        public const string Request = "platform.resource.request.v1";
        public const string Read = "platform.resource.read.v1";
        public const string Decide = "platform.resource.decide.v1";
    }
    public static class ChiefLeadership
    {
        public const string Read = "platform.chief-leadership.read.v1";
        public const string Present = "platform.chief-leadership.present-focus.v1";
        public const string Capture = "platform.chief-leadership.capture-focus.v1";
        public const string Assess = "platform.chief-leadership.assess.v1";
        public const string Control = "platform.chief-leadership.control.v1";
    }
    public static class Research
    {
        public const string Search = "web.research.search.v1";
        public const string Read = "web.research.read.v1";
    }
    public static class ExecutionCheckpoint
    {
        public const string Read = "platform.execution-checkpoint.read.v1";
        public const string Write = "platform.execution-checkpoint.write.v1";
    }
    public static class Runtime
    {
        public const string PublicInternet = RuntimePermissions.PublicInternet;
    }
    public static class Delegation
    {
        public const string Create = DelegationCapabilities.Create;
        public const string Read = DelegationCapabilities.Read;
        public const string Respond = DelegationCapabilities.Respond;
        public const string Publish = DelegationCapabilities.Publish;
        public const string Cancel = DelegationCapabilities.Cancel;
        public const string Follow = DelegationCapabilities.Follow;
        public const string Unfollow = DelegationCapabilities.Unfollow;
        public const string ReadTracking = DelegationCapabilities.ReadTracking;
        public const string Progress = DelegationCapabilities.Progress;
        public const string Pending = DelegationCapabilities.Pending;
        public const string Processed = DelegationCapabilities.Processed;
    }
    public static class WorkDelivery
    {
        public const string Read = WorkDeliveryCapabilities.Read;
        public const string Configure = WorkDeliveryCapabilities.Configure;
        public const string Control = WorkDeliveryCapabilities.Control;
        public const string Accept = WorkDeliveryCapabilities.Accept;
        public const string Recover = WorkDeliveryCapabilities.Recover;
        public const string Correct = WorkDeliveryCapabilities.Correct;
        public const string Evidence = WorkDeliveryCapabilities.Evidence;
        public const string Review = WorkDeliveryCapabilities.Review;
    }
    public static class ProjectHealth
    {
        public const string Read = "platform.project-health.read.v1";
        public const string Diagnostics = "platform.project-health.diagnostics.read.v1";
        public const string Incidents = "platform.management.incident.read.v1";
        public const string Report = "platform.management.incident.report.v1";
        public const string Forward = "platform.management.incident.forward.v1";
        public const string Presentation = "platform.management.incident.presentation.update.v1";
        public const string Resolution = "platform.management.incident.resolution.read.v1";
    }
    public static class ProjectDelivery
    {
        public const string Prepare = "work.project-delivery.prepare.v1";
    }

    public static class ProjectIntake
    {
        public const string Retain = "work.project-intake.retain.v1";
        public const string Read = "work.project-intake.read.v1";
        public const string List = "work.project-intake.list.v1";
        public const string Discover = "work.project-intake.discover.v1";
        public const string Choose = "work.project-intake.choose.v1";
        public const string Start = "work.project-intake.start.v1";
        public const string Manager = "work.project-intake.manager-request.v1";
        public const string Staffing = "work.project-intake.staffing.v1";
        public const string AssistanceList = "work.project-intake.assistance-list.v1";
        public const string ManagerSetup = "work.project-intake.manager-setup.v1";
    }

    public static class ProjectAssignment
    {
        public const string Read = "platform.project-assignment.read.v1";
    }

    public static class TaskDelivery
    {
        public const string Submit = "source-control.task-review.submit.v1";
        public const string List = "source-control.task-review.list.v1";
        public const string Read = "source-control.task-review.read.v1";
        public const string Decide = "source-control.task-review.decide.v1";
        public const string Quality = "source-control.task-review.quality.v1";
        public const string Preferences = "source-control.merge-preference.read.v1";
        public const string ChangePreference = "source-control.merge-preference.change.v1";
    }

    public static class Compute
    {
        public const string Provision = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Provision;
        public const string Read = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Read;
        public const string List = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.List;
        public const string Start = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Start;
        public const string Stop = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Stop;
        public const string Restart = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Restart;
        public const string Destroy = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Destroy;
        public const string Execute = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Execute;
        public const string Inbound = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Inbound;
        public const string PublishPort = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.PublishPort;
        public const string Outbound = global::CSweet.Agent.SDK.Compute.ComputeCapabilities.Outbound;
    }
    public static class Calendar
    {
        public const string Read = CalendarCapabilities.Read;
        public const string Create = CalendarCapabilities.Create;
        public const string Update = CalendarCapabilities.Update;
        public const string Cancel = CalendarCapabilities.Cancel;
        public const string Schedule = CalendarCapabilities.Schedule;
    }
    public static class Assistant
    {
        public const string Converse = "assistant.converse.v1";
        public const string SummarizeActivity = "assistant.summarize-activity.v1";
        public const string PlanWork = "assistant.plan-work.v1";
    }

    public static class Agent
    {
        public const string ConfigurationDescribe = "agent.configuration.describe.v1";
        public const string ConfigurationUpdate = "agent.configuration.update.v1";
        public const string CompleteOnboarding = "agent.onboarding.complete.v1";
    }

    public static class Platform
    {
        public const string LlmChatStream = "platform.llm.chat-stream.v1";
        public const string BusinessProfileRead = "platform.business-profile.read.v1";
        public const string BusinessProfileUpdateExplicit = "platform.business-profile.update-explicit.v1";
        public const string BusinessProfileProposeUpdate = "platform.business-profile.propose-update.v1";
        public const string OrganizationSnapshotRead = "platform.organization.snapshot.read.v1";
        public const string BusinessPatternSearch = "platform.business-pattern.search.v1";
        public const string WorkstreamPlanPropose = "platform.workstream.plan.propose.v1";
        public const string WorkstreamRead = WorkstreamCapabilityNames.ReadV1;
        public const string WorkstreamPlanProposeV2 = WorkstreamCapabilityNames.PlanProposeV2;
        public const string WorkstreamChangePropose = WorkstreamCapabilityNames.ChangeProposeV1;
        public const string WorkstreamOutcomesRead = WorkstreamCapabilityNames.ReadOutcomesV1;
        public const string WorkstreamOutcomesReconcile = WorkstreamCapabilityNames.ReconcileOutcomesV1;
        public const string WorkstreamCompleteDelivery = WorkstreamCapabilityNames.CompleteDeliveryV1;
        public const string WorkstreamAdvanceLifecycle = WorkstreamCapabilityNames.AdvanceLifecycleV1;
        public const string WorkstreamGateRead = WorkstreamCapabilityNames.GateReadV1;
        public const string WorkstreamGateSubmit = WorkstreamCapabilityNames.GateSubmitV1;
        public const string WorkstreamGateDecide = WorkstreamCapabilityNames.GateDecideV1;
        public const string PortfolioRead = WorkstreamCapabilityNames.PortfolioReadV1;
        public const string TeamRosterReadV2 = WorkstreamCapabilityNames.TeamRosterReadV2;
        public const string DecisionRequest = DecisionCapabilityNames.RequestV1;
        public const string DecisionRead = DecisionCapabilityNames.ReadV1;
        public const string DecisionDecide = DecisionCapabilityNames.DecideV1;
        public const string ArtifactDecideV2 = "platform.artifact.decide.v2";
        public const string ToolchainCatalogRead = DeliveryEvidenceCapabilityNames.ToolchainCatalogReadV2;
        public const string PipelineRead = ProjectPipelineCapabilities.Read;
        public const string PipelineSoftware = ProjectPipelineCapabilities.Software;
        public const string PipelinePropose = ProjectPipelineCapabilities.Propose;
        public const string PipelineQaArtifact = ProjectPipelineCapabilities.QaArtifact;
        public const string BuildRequest = DeliveryEvidenceCapabilityNames.BuildRequestV2;
        public const string BuildRead = DeliveryEvidenceCapabilityNames.BuildReadV2;
        public const string BuildClaim = DeliveryEvidenceCapabilityNames.BuildClaimV1;
        public const string BuildHeartbeat = DeliveryEvidenceCapabilityNames.BuildHeartbeatV1;
        public const string BuildReport = DeliveryEvidenceCapabilityNames.BuildReportV2;
        public const string BuildCancel = DeliveryEvidenceCapabilityNames.BuildCancelV1;
        public const string ValidationRead = DeliveryEvidenceCapabilityNames.ValidationReadV2;
        public const string PreviewCreate = DeliveryEvidenceCapabilityNames.PreviewCreateV2;
        public const string PreviewRead = DeliveryEvidenceCapabilityNames.PreviewReadV2;
        public const string MediaProviderCatalogRead = MediaCapabilityNames.ProviderCatalogReadV1;
        public const string MediaJobRequest = MediaCapabilityNames.JobRequestV1;
        public const string MediaJobRead = MediaCapabilityNames.JobReadV1;
        public const string MediaJobCancel = MediaCapabilityNames.JobCancelV1;
        public const string MediaAssetReference = MediaCapabilityNames.AssetReferenceV1;
        public const string EvaluationPlan = DeliveryEvidenceCapabilityNames.EvaluationPlanV1;
        public const string EvaluationRead = DeliveryEvidenceCapabilityNames.EvaluationReadV1;
        public const string EvaluationReport = DeliveryEvidenceCapabilityNames.EvaluationReportV1;
        public const string ReleaseReadinessRead = DeliveryEvidenceCapabilityNames.ReleaseReadinessReadV1;
        public const string ReleaseReadinessSubmit = DeliveryEvidenceCapabilityNames.ReleaseReadinessSubmitV1;
        public const string PublicationPropose = DeliveryEvidenceCapabilityNames.PublicationProposeV1;
        public const string WorkforceSearch = "platform.workforce.search.v1";
        public const string WorkforcePlanPropose = "platform.workforce-plan.propose.v1";
        public const string FinanceProfileRead = "platform.finance-profile.read.v1";
        public const string FinanceProfileProposeUpdate = "platform.finance-profile.propose-update.v1";
        public const string BudgetEvaluate = "platform.budget.evaluate.v1";
        public const string ApprovalPropose = "platform.approval.propose.v1";
        public const string InfrastructureEnvironmentRead = InfrastructureCapabilityNames.EnvironmentRead;
        public const string InfrastructureStateWrite = InfrastructureCapabilityNames.StateWrite;
        public const string InfrastructureChangePropose = InfrastructureCapabilityNames.ChangePropose;
        public const string InfrastructureChangeRead = InfrastructureCapabilityNames.ChangeRead;
        public const string InfrastructureOperationExecute = InfrastructureCapabilityNames.OperationExecute;
        public const string InfrastructureReconcile = InfrastructureCapabilityNames.Reconcile;
        public const string InfrastructureDeploymentContractPublish = InfrastructureCapabilityNames.DeploymentContractPublish;
        public const string InfrastructureFileTransfer = InfrastructureCapabilityNames.FileTransfer;
        public const string ManagementCycleRead = "platform.management-cycle.read.v1";
        public const string UserInputRequest = "platform.user-input.request.v1";
        public const string HiringPolicyRead = "platform.hiring-policy.read.v1";
        public const string HiringPolicyCaptureDecision = "platform.hiring-policy.capture-decision.v1";
        public const string HiringCandidateSelect = "platform.hiring-candidate.select.v1";
        public const string HiringDelegationSubmit = "platform.hiring-delegation.submit.v1";
        public const string HiringRecommendationList = "platform.hiring-recommendation.list.v1";
        public const string HiringRecommendationUpsert = "platform.hiring-recommendation.upsert.v1";
        public const string HiringRecommendationResolve = "platform.hiring-recommendation.resolve.v1";
        public const string HiringRecommendationWithdraw = "platform.hiring-recommendation.withdraw.v1";
        public const string ResourceChangePropose = "platform.management.resource-change.propose.v1";
        public const string ResourceChangeRead = "platform.management.resource-change.read.v1";
        public const string ResourceChangeDecide = "platform.management.resource-change.decide.v1";
        public const string HiringWorkflowStage = "platform.hiring-workflow.stage.v1";
        public const string UserActionSuggest = "platform.user-action.suggest.v1";
        public const string TeamRosterRead = "platform.team-roster.read.v1";
        public const string ManagedActionExecute = "platform.managed-action.execute.v1";
        public const string ManagedActionDecide = "platform.managed-action.decide.v1";
        public const string ConnectorActionRequest = "platform.connector.action.request.v1";
        public const string ConnectorActionRead = "platform.connector.action.read.v1";
        public const string ConnectorActionCancel = "platform.connector.action.cancel.v1";
        public const string EngagementInboxUpsert = "platform.engagement-inbox.upsert.v1";
        public const string MetricSnapshotWrite = "platform.metric-snapshot.write.v1";
        public const string SynchronizationCheckpoint = "platform.synchronization-checkpoint.v1";
        public const string AgentOperatingStateRead = "platform.agent-operating-state.read.v1";
        public const string AgentOperatingStateWrite = "platform.agent-operating-state.write.v1";
        public const string StaffingReplenishmentPropose = "platform.management.staffing-replenishment.propose.v1";
        public const string StaffingReplenishmentRead = "platform.management.staffing-replenishment.read.v1";
        public const string StaffingReplenishmentDecide = "platform.management.staffing-replenishment.decide.v1";
        public const string MediaTransfer = "platform.media.transfer.v1";
        public const string ArtifactCreate = "platform.artifact.create.v1";
        public const string ArtifactRead = "platform.artifact.read.v1";
        public const string ArtifactRevise = "platform.artifact.revise.v1";
        public const string ArtifactSubmit = "platform.artifact.submit.v1";
        public const string ArtifactDecide = "platform.artifact.decide.v1";
        public const string ArtifactRequestAccess = "platform.artifact.request-access.v1";
        public const string ArtifactPackageCreate = "platform.artifact-package.create.v1";
        public const string ArtifactPackageRead = "platform.artifact-package.read.v1";
        public const string ArtifactPackageSubmit = "platform.artifact-package.submit.v1";
        public const string ArtifactPackageDecide = "platform.artifact-package.decide.v1";
    }

    public static class AgentCatalog
    {
        public const string Search = "platform.agent-catalog.search.v1";
    }

    public static class Memory
    {
        public const string BusinessRead = "memory.business.read.v1";
        public const string BusinessPropose = "memory.business.propose.v1";
        public const string UserRead = "memory.user.read.v1";
        public const string UserPropose = "memory.user.propose.v1";
    }

    public static class Communication
    {
        public const string ChatRead = "communication.chat.read.v1";
        public const string ChatCreate = "communication.chat.create.v1";
        public const string ChatModify = "communication.chat.modify.v1";
        public const string ChatDelete = "communication.chat.delete.v1";
        public const string MessageSend = "communication.message.send.v1";
        public const string MessageIngest = "communication.message.ingest.v1";
        public const string Send = "communication.send.v1";
        public const string WorkspaceApply = "communication.workspace.apply.v1";
        public const string IdentityAssign = "communication.identity.assign.v1";
        public const string LinkCodeRegister = "communication.link-code.register.v1";
        public const string CoordinationStart = "communication.coordination.start.v1";
        public const string CoordinationStartWork = "communication.coordination.start-work.v1";
        public const string CoordinationStartBoard = "communication.coordination.start-board.v1";
        public const string CoordinationRespond = "communication.coordination.respond.v1";
        public const string CoordinationRead = "communication.coordination.read.v1";
        public const string CoordinationList = "communication.coordination.list.v1";
        public const string CoordinationResume = "communication.coordination.resume.v1";
        public const string CoordinationCancel = "communication.coordination.cancel.v1";
    }

    public static class Management
    {
        public const string StatusReport = "platform.management.status-report.v1";
        public const string CheckIn = "management.check-in.v1";
        public const string ProductRoleBrief = "management.product-role-brief.v1";
        public const string ProductPlanReview = "management.product-plan.review.v1";
        public const string ProductEscalation = "management.product-escalation.v1";
    }

    public static class ProductManagement
    {
        public const string Plan = "product-management.plan.v1";
        public const string ContextUpdate = "product-management.context.update.v1";
    }

    public static class WorkManagement
    {
        public const string BoardRead = WorkManagementCapabilityNames.BoardRead;
        public const string BoardCreate = WorkManagementCapabilityNames.BoardCreate;
        public const string BoardConfigure = WorkManagementCapabilityNames.BoardConfigure;
        public const string BoardConfigureColumns = WorkManagementCapabilityNames.BoardConfigureColumns;
        public const string ItemRead = WorkManagementCapabilityNames.ItemRead;
        public const string ItemStart = WorkManagementCapabilityNames.ItemStart;
        public const string ItemCreate = WorkManagementCapabilityNames.ItemCreate;
        public const string ItemTypesReadV1 = WorkManagementCapabilityNames.ItemTypesReadV1;
        public const string ItemPlanningReviseV1 = WorkManagementCapabilityNames.ItemPlanningReviseV1;
        public const string ItemApprovalDecideV1 = WorkManagementCapabilityNames.ItemApprovalDecideV1;
        public const string ItemFinalizeDelivery = WorkManagementCapabilityNames.ItemFinalizeDelivery;
        public const string ItemComment = WorkManagementCapabilityNames.ItemComment;
        public const string ItemCommentsRead = WorkManagementCapabilityNames.ItemCommentsRead;
        public const string ItemCommentUpdateV1 = WorkManagementCapabilityNames.ItemCommentUpdateV1;
        public const string ItemCommentDeleteV1 = WorkManagementCapabilityNames.ItemCommentDeleteV1;
        public const string ItemEstimate = WorkManagementCapabilityNames.ItemEstimate;
        public const string ItemMove = WorkManagementCapabilityNames.ItemMove;
        public const string ItemComplete = WorkManagementCapabilityNames.ItemComplete;
        public const string ItemCancel = WorkManagementCapabilityNames.ItemCancel;
        public const string ItemReopen = WorkManagementCapabilityNames.ItemReopen;
        public const string PlanningChangeSetV1 = WorkManagementCapabilityNames.PlanningChangeSetV1;
        public const string ItemTransfer = WorkManagementCapabilityNames.ItemTransfer;
        public const string ItemQualitySubmit = WorkManagementCapabilityNames.ItemQualitySubmit;
        public const string SprintRead = WorkManagementCapabilityNames.SprintRead;
        public const string SprintCreate = WorkManagementCapabilityNames.SprintCreate;
        public const string SprintStart = WorkManagementCapabilityNames.SprintStart;
        public const string SprintComplete = WorkManagementCapabilityNames.SprintComplete;
        public const string SprintCancel = WorkManagementCapabilityNames.SprintCancel;
        public const string SprintManageScope = WorkManagementCapabilityNames.SprintManageScope;
        public const string SprintManageCapacity = WorkManagementCapabilityNames.SprintManageCapacity;
        public const string SprintCarryOver = WorkManagementCapabilityNames.SprintCarryOver;
        public const string SprintReadReports = WorkManagementCapabilityNames.SprintReadReports;
        public const string AutomationRead = WorkManagementCapabilityNames.AutomationRead;
        public const string AutomationManage = WorkManagementCapabilityNames.AutomationManage;
        public const string ExecutionRun = WorkManagementCapabilityNames.ExecutionRun;
        public const string OrchestrationRead = WorkManagementCapabilityNames.OrchestrationRead;
        public const string OrchestrationPreflight = WorkManagementCapabilityNames.OrchestrationPreflight;
        public const string OrchestrationStart = WorkManagementCapabilityNames.OrchestrationStart;
        public const string OrchestrationPause = WorkManagementCapabilityNames.OrchestrationPause;
        public const string OrchestrationResume = WorkManagementCapabilityNames.OrchestrationResume;
        public const string OrchestrationReplanV1 = WorkManagementCapabilityNames.OrchestrationReplanV1;
        public const string OrchestrationCancel = WorkManagementCapabilityNames.OrchestrationCancel;
        public const string OrchestrationDecideApproval = WorkManagementCapabilityNames.OrchestrationDecideApproval;
        public const string OrchestrationRetry = WorkManagementCapabilityNames.OrchestrationRetry;
        public const string OrchestrationConfigureSoftwareTemplate =
            WorkManagementCapabilityNames.OrchestrationConfigureSoftwareTemplate;
        public const string OrchestrationConfigureProfileV1 =
            WorkManagementCapabilityNames.OrchestrationConfigureProfileV1;
        public const string FlowMetricsReadV1 = WorkManagementCapabilityNames.FlowMetricsReadV1;
        public const string PersonalTodoRead = WorkManagementCapabilityNames.PersonalTodoRead;
        public const string PersonalTodoAdd = WorkManagementCapabilityNames.PersonalTodoAdd;
        public const string PersonalTodoReorder = WorkManagementCapabilityNames.PersonalTodoReorder;
        public const string PersonalTodoRequeue = WorkManagementCapabilityNames.PersonalTodoRequeue;
        public const string PersonalTodoActivate = WorkManagementCapabilityNames.PersonalTodoActivate;
        public const string PersonalTodoClaim = WorkManagementCapabilityNames.PersonalTodoClaim;
        public const string PersonalTodoComplete = WorkManagementCapabilityNames.PersonalTodoComplete;
        public const string PersonalTodoBlock = WorkManagementCapabilityNames.PersonalTodoBlock;
        public const string PersonalTodoRelease = WorkManagementCapabilityNames.PersonalTodoRelease;
        public const string PersonalTodoDefer = WorkManagementCapabilityNames.PersonalTodoDefer;
        public const string PersonalTodoUpdate = WorkManagementCapabilityNames.PersonalTodoUpdate;
        public const string PersonalTodoArchive = WorkManagementCapabilityNames.PersonalTodoArchive;
        public const string PersonalTodoRestore = WorkManagementCapabilityNames.PersonalTodoRestore;
        // This capability was added after the SDK's minimum shared-contract dependency.
        // Keep the canonical wire name here so SDK 3.46.1 can build against both contract versions.
        public const string PersonalTodoCancel = "work.personal-todo.cancel.v1";
    }

    public static class Web
    {
        public const string Fetch = "web.fetch.v1";
        public const string Request = "web.request.v1";
        public const string Render = "web.render.v1";
        public const string Socket = "web.socket.v1";
    }

    public static class Plugin
    {
        public const string State = "plugin.state.v1";
    }

    public static class GitWorkspace
    {
        public const string Sync = "git.workspace.sync.v1";
        public const string ReservePersonal = "source-control.personal-work.reserve.v1";
        public const string PreparePersonal = "source-control.personal-work.prepare.v1";
        public const string Prepare = "git.workspace.prepare.v2";
        public const string Refresh = "git.workspace.refresh.v2";
        public const string Inspect = "git.workspace.inspect.v2";
        public const string History = "git.history.read.v1";
        public const string Publish = "git.workspace.publish.v2";
        public const string Cleanup = "git.workspace.cleanup.v2";
        public const string ListLocks = "git.workspace.locks.read.v2";
        public const string LockFile = "git.workspace.locks.create.v2";
        public const string UnlockFile = "git.workspace.locks.release.v2";
    }

    public static class GitMerge
    {
        public const string Review = "git.merge.review.v2";
        public const string Authorize = "git.merge.authorize.v2";
    }

    public static class SourceControl
    {
        public const string TeamRepositoryOptions = "source-control.repository.team-options.v2";
        public const string ProvisionRepository = "source-control.repository.provision.v2";
    }
}

/// <summary>
/// Authoritative capability catalog, organized by the service or feature that owns each wire name.
/// </summary>
public static class CapabilityCatalog
{
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> ByService { get; } =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            ["chief-leadership"] = ChiefLeadershipCapabilities.All,
            ["work-issues"] = Set(WorkIssueCapabilities.Read, WorkIssueCapabilities.Reconcile, WorkIssueCapabilities.Commission, WorkIssueCapabilities.Propose, WorkIssueCapabilities.DecideProposal, WorkRecoveryCapabilities.Read),
            ["project-health"] = Set(ProjectHealthCapabilities.Read, ProjectHealthCapabilities.Diagnostics, ProjectHealthCapabilities.Incidents,
                ProjectHealthCapabilities.Report, ProjectHealthCapabilities.Forward, ProjectHealthCapabilities.Presentation, ProjectHealthCapabilities.Resolution),
            ["compute"] = Set(CapabilityNames.Compute.Provision, CapabilityNames.Compute.Read, CapabilityNames.Compute.List,
                CapabilityNames.Compute.Start, CapabilityNames.Compute.Stop, CapabilityNames.Compute.Restart, CapabilityNames.Compute.Destroy,
                CapabilityNames.Compute.Execute, CapabilityNames.Compute.Inbound, CapabilityNames.Compute.PublishPort),
            ["calendar"] = Set(CalendarCapabilities.Read, CalendarCapabilities.Create, CalendarCapabilities.Update, CalendarCapabilities.Cancel, CalendarCapabilities.Schedule),
            ["assistant"] = Set(
                CapabilityNames.Assistant.Converse,
                CapabilityNames.Assistant.SummarizeActivity,
                CapabilityNames.Assistant.PlanWork),
            ["agent"] = Set(
                CapabilityNames.Agent.ConfigurationDescribe,
                CapabilityNames.Agent.ConfigurationUpdate,
                CapabilityNames.Agent.CompleteOnboarding),
            ["agent-catalog"] = Set(
                CapabilityNames.AgentCatalog.Search),
            ["platform"] = Set(
                CapabilityNames.ExecutionCheckpoint.Read,
                CapabilityNames.ExecutionCheckpoint.Write,
                CapabilityNames.Platform.LlmChatStream,
                CapabilityNames.Platform.BusinessProfileRead,
                CapabilityNames.Platform.BusinessProfileUpdateExplicit,
                CapabilityNames.Platform.BusinessProfileProposeUpdate,
                CapabilityNames.Platform.OrganizationSnapshotRead,
                CapabilityNames.Platform.BusinessPatternSearch,
                CapabilityNames.Platform.WorkstreamPlanPropose,
                CapabilityNames.Platform.WorkstreamRead,
                CapabilityNames.Platform.WorkstreamPlanProposeV2,
                CapabilityNames.Platform.WorkstreamChangePropose,
                CapabilityNames.Platform.WorkstreamOutcomesRead,
                CapabilityNames.Platform.WorkstreamOutcomesReconcile,
                CapabilityNames.Platform.WorkstreamCompleteDelivery,
                CapabilityNames.Platform.WorkstreamAdvanceLifecycle,
                CapabilityNames.Platform.WorkstreamGateRead,
                CapabilityNames.Platform.WorkstreamGateSubmit,
                CapabilityNames.Platform.WorkstreamGateDecide,
                CapabilityNames.Platform.PortfolioRead,
                CapabilityNames.Platform.TeamRosterReadV2,
                CapabilityNames.Platform.DecisionRequest,
                CapabilityNames.Platform.DecisionRead,
                CapabilityNames.Platform.DecisionDecide,
                CapabilityNames.Platform.WorkforceSearch,
                CapabilityNames.Platform.WorkforcePlanPropose,
                CapabilityNames.Platform.FinanceProfileRead,
                CapabilityNames.Platform.FinanceProfileProposeUpdate,
                CapabilityNames.Platform.BudgetEvaluate,
                CapabilityNames.Platform.ApprovalPropose,
                CapabilityNames.Platform.InfrastructureEnvironmentRead,
                CapabilityNames.Platform.InfrastructureStateWrite,
                CapabilityNames.Platform.InfrastructureChangePropose,
                CapabilityNames.Platform.InfrastructureChangeRead,
                CapabilityNames.Platform.InfrastructureOperationExecute,
                CapabilityNames.Platform.InfrastructureReconcile,
                CapabilityNames.Platform.InfrastructureDeploymentContractPublish,
                CapabilityNames.Platform.InfrastructureFileTransfer,
                CapabilityNames.Platform.ManagementCycleRead,
                CapabilityNames.Platform.UserInputRequest,
                CapabilityNames.Platform.HiringPolicyRead,
                CapabilityNames.Platform.HiringPolicyCaptureDecision,
                CapabilityNames.Platform.HiringCandidateSelect,
                CapabilityNames.Platform.HiringDelegationSubmit,
                CapabilityNames.Platform.HiringRecommendationList,
                CapabilityNames.Platform.HiringRecommendationUpsert,
                CapabilityNames.Platform.HiringRecommendationResolve,
                CapabilityNames.Platform.HiringRecommendationWithdraw,
                CapabilityNames.Platform.ResourceChangePropose,
                CapabilityNames.Platform.ResourceChangeRead,
                CapabilityNames.Platform.ResourceChangeDecide,
                CapabilityNames.Platform.UserActionSuggest,
                CapabilityNames.Platform.HiringWorkflowStage,
                CapabilityNames.Platform.TeamRosterRead,
                CapabilityNames.Platform.ManagedActionExecute,
                CapabilityNames.Platform.ManagedActionDecide,
                CapabilityNames.Platform.ConnectorActionRequest,
                CapabilityNames.Platform.ConnectorActionRead,
                CapabilityNames.Platform.ConnectorActionCancel,
                CapabilityNames.Platform.EngagementInboxUpsert,
                CapabilityNames.Platform.MetricSnapshotWrite,
                CapabilityNames.Platform.SynchronizationCheckpoint,
                CapabilityNames.Platform.AgentOperatingStateRead,
                CapabilityNames.Platform.AgentOperatingStateWrite,
                CapabilityNames.Platform.StaffingReplenishmentPropose,
                CapabilityNames.Platform.StaffingReplenishmentRead,
                CapabilityNames.Platform.StaffingReplenishmentDecide,
                CapabilityNames.Platform.MediaTransfer,
                CapabilityNames.Platform.ArtifactCreate,
                CapabilityNames.Platform.ArtifactRead,
                CapabilityNames.Platform.ArtifactRevise,
                CapabilityNames.Platform.ArtifactSubmit,
                CapabilityNames.Platform.ArtifactDecide,
                CapabilityNames.Platform.ArtifactDecideV2,
                CapabilityNames.Platform.ArtifactRequestAccess,
                CapabilityNames.Platform.ArtifactPackageCreate,
                CapabilityNames.Platform.ArtifactPackageRead,
                CapabilityNames.Platform.ArtifactPackageSubmit,
                CapabilityNames.Platform.ArtifactPackageDecide,
                CapabilityNames.Platform.ToolchainCatalogRead,
                CapabilityNames.Platform.PipelineRead,
                CapabilityNames.Platform.PipelineSoftware,
                CapabilityNames.Platform.PipelinePropose,
                CapabilityNames.Platform.PipelineQaArtifact,
                CapabilityNames.Platform.BuildRequest,
                CapabilityNames.Platform.BuildRead,
                CapabilityNames.Platform.BuildReport,
                CapabilityNames.Platform.ValidationRead,
                CapabilityNames.Platform.PreviewCreate,
                CapabilityNames.Platform.PreviewRead,
                CapabilityNames.Platform.EvaluationPlan,
                CapabilityNames.Platform.EvaluationRead,
                CapabilityNames.Platform.EvaluationReport,
                CapabilityNames.Platform.ReleaseReadinessRead,
                CapabilityNames.Platform.ReleaseReadinessSubmit,
                CapabilityNames.Platform.PublicationPropose,
                CapabilityNames.ProjectAssignment.Read),
            ["memory"] = Set(
                CapabilityNames.Memory.BusinessRead,
                CapabilityNames.Memory.BusinessPropose,
                CapabilityNames.Memory.UserRead,
                CapabilityNames.Memory.UserPropose),
            ["communication"] = Set(
                CapabilityNames.Communication.ChatRead,
                CapabilityNames.Communication.ChatCreate,
                CapabilityNames.Communication.ChatModify,
                CapabilityNames.Communication.ChatDelete,
                CapabilityNames.Communication.MessageSend,
                CapabilityNames.Communication.MessageIngest,
                CapabilityNames.Communication.Send,
                CapabilityNames.Communication.WorkspaceApply,
                CapabilityNames.Communication.IdentityAssign,
                CapabilityNames.Communication.LinkCodeRegister,
                CapabilityNames.Communication.CoordinationStart,
                CapabilityNames.Communication.CoordinationStartWork,
                CapabilityNames.Communication.CoordinationStartBoard,
                CapabilityNames.Communication.CoordinationRespond,
                CapabilityNames.Communication.CoordinationRead,
                CapabilityNames.Communication.CoordinationList,
                CapabilityNames.Communication.CoordinationResume,
                CapabilityNames.Communication.CoordinationCancel),
            ["management"] = Set(
                CapabilityNames.Management.StatusReport,
                CapabilityNames.Management.CheckIn,
                CapabilityNames.Management.ProductRoleBrief,
                CapabilityNames.Management.ProductPlanReview,
                CapabilityNames.Management.ProductEscalation),
            ["product-management"] = Set(
                CapabilityNames.ProductManagement.Plan,
                CapabilityNames.ProductManagement.ContextUpdate),
            ["work-management"] = Set(
                CapabilityNames.WorkManagement.BoardRead,
                CapabilityNames.WorkManagement.BoardCreate,
                CapabilityNames.WorkManagement.BoardConfigure,
                CapabilityNames.WorkManagement.BoardConfigureColumns,
                CapabilityNames.WorkManagement.ItemRead,
                CapabilityNames.WorkManagement.ItemCreate,
                CapabilityNames.WorkManagement.ItemTypesReadV1,
                CapabilityNames.WorkManagement.ItemPlanningReviseV1,
                CapabilityNames.WorkManagement.ItemApprovalDecideV1,
                CapabilityNames.WorkManagement.ItemFinalizeDelivery,
                CapabilityNames.WorkManagement.ItemComment,
                CapabilityNames.WorkManagement.ItemCommentsRead,
                CapabilityNames.WorkManagement.ItemCommentUpdateV1,
                CapabilityNames.WorkManagement.ItemCommentDeleteV1,
                CapabilityNames.WorkManagement.ItemEstimate,
                CapabilityNames.WorkManagement.ItemMove,
                CapabilityNames.WorkManagement.ItemTransfer,
                CapabilityNames.WorkManagement.ItemCancel,
                CapabilityNames.WorkManagement.PlanningChangeSetV1,
                CapabilityNames.WorkManagement.SprintRead,
                CapabilityNames.WorkManagement.SprintCreate,
                CapabilityNames.WorkManagement.SprintManageScope,
                CapabilityNames.WorkManagement.SprintManageCapacity,
                CapabilityNames.WorkManagement.SprintCarryOver,
                CapabilityNames.WorkManagement.SprintReadReports,
                CapabilityNames.WorkManagement.OrchestrationRead,
                CapabilityNames.WorkManagement.OrchestrationPreflight,
                CapabilityNames.WorkManagement.OrchestrationStart,
                CapabilityNames.WorkManagement.OrchestrationPause,
                CapabilityNames.WorkManagement.OrchestrationResume,
                CapabilityNames.WorkManagement.OrchestrationReplanV1,
                CapabilityNames.WorkManagement.OrchestrationCancel,
                CapabilityNames.WorkManagement.OrchestrationRetry,
                CapabilityNames.WorkManagement.OrchestrationDecideApproval,
                CapabilityNames.WorkManagement.OrchestrationConfigureSoftwareTemplate,
                CapabilityNames.WorkManagement.OrchestrationConfigureProfileV1,
                CapabilityNames.WorkManagement.FlowMetricsReadV1,
                CapabilityNames.WorkManagement.ExecutionRun,
                CapabilityNames.WorkManagement.PersonalTodoRead,
                CapabilityNames.WorkManagement.PersonalTodoAdd,
                CapabilityNames.WorkManagement.PersonalTodoReorder,
                CapabilityNames.WorkManagement.PersonalTodoRequeue,
                CapabilityNames.WorkManagement.PersonalTodoActivate,
                CapabilityNames.WorkManagement.PersonalTodoClaim,
                CapabilityNames.WorkManagement.PersonalTodoComplete,
                CapabilityNames.WorkManagement.PersonalTodoBlock,
                CapabilityNames.WorkManagement.PersonalTodoRelease,
                CapabilityNames.WorkManagement.PersonalTodoDefer,
                CapabilityNames.WorkManagement.PersonalTodoUpdate,
                CapabilityNames.WorkManagement.PersonalTodoArchive,
                CapabilityNames.WorkManagement.PersonalTodoRestore,
                CapabilityNames.WorkManagement.PersonalTodoCancel),
            ["project-intake"] = Set(ProjectIntakeCapabilities.All),
            ["work-delivery"] = Set(WorkDeliveryCapabilities.All.ToArray()),
            ["delegation"] = Set(DelegationCapabilities.All.ToArray()),
            ["project-delivery"] = Set(ProjectDeliveryCapabilities.All),
            ["source-control"] = Set(
                CapabilityNames.SourceControl.TeamRepositoryOptions,
                CapabilityNames.SourceControl.ProvisionRepository,
                CapabilityNames.TaskDelivery.Submit, CapabilityNames.TaskDelivery.List, CapabilityNames.TaskDelivery.Read, CapabilityNames.TaskDelivery.Decide, CapabilityNames.TaskDelivery.Quality, CapabilityNames.TaskDelivery.Preferences, CapabilityNames.TaskDelivery.ChangePreference),
            ["git-workspace"] = Set(
                CapabilityNames.GitWorkspace.Sync,
                CapabilityNames.GitWorkspace.ReservePersonal,
                CapabilityNames.GitWorkspace.PreparePersonal,
                CapabilityNames.GitWorkspace.Prepare,
                CapabilityNames.GitWorkspace.Refresh,
                CapabilityNames.GitWorkspace.Inspect,
                CapabilityNames.GitWorkspace.Publish,
                CapabilityNames.GitWorkspace.Cleanup),
            ["git-file-locks"] = Set(CapabilityNames.GitWorkspace.ListLocks, CapabilityNames.GitWorkspace.LockFile, CapabilityNames.GitWorkspace.UnlockFile),
            ["git-merge"] = Set(
                CapabilityNames.GitMerge.Review,
                CapabilityNames.GitMerge.Authorize),
            ["web"] = Set(
                CapabilityNames.Research.Search,
                CapabilityNames.Research.Read,
                CapabilityNames.Web.Fetch,
                CapabilityNames.Web.Request,
                CapabilityNames.Web.Render,
                CapabilityNames.Web.Socket),
            ["resources"] = Set(ResourceCapabilities.Request, ResourceCapabilities.Read, ResourceCapabilities.Decide),
            ["plugin"] = Set(CapabilityNames.Plugin.State)
        };

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(
        ByService.Values.SelectMany(x => x),
        StringComparer.Ordinal);

    public static bool IsKnown(string capability) =>
        !string.IsNullOrWhiteSpace(capability) && All.Contains(capability);

    private static IReadOnlySet<string> Set(params string[] values) =>
        new HashSet<string>(values, StringComparer.Ordinal);
}

public static class AssistantCapabilities
{
    public const string Converse = CapabilityNames.Assistant.Converse;
    public const string SummarizeActivity = CapabilityNames.Assistant.SummarizeActivity;
    public const string PlanWork = CapabilityNames.Assistant.PlanWork;
}

/// <summary>Read-only discovery capabilities for installable and installed agents.</summary>
public static class AgentCatalogCapabilities
{
    public const string Search = CapabilityNames.AgentCatalog.Search;
}

public static class AgentLifecycleCapabilities
{
    public const string CompleteOnboarding = CapabilityNames.Agent.CompleteOnboarding;
}

public static class CommunicationCapabilities
{
    public const string ChatRead = CapabilityNames.Communication.ChatRead;
    public const string ChatCreate = CapabilityNames.Communication.ChatCreate;
    public const string ChatModify = CapabilityNames.Communication.ChatModify;
    public const string ChatDelete = CapabilityNames.Communication.ChatDelete;
    public const string MessageSend = CapabilityNames.Communication.MessageSend;
    public const string MessageIngest = CapabilityNames.Communication.MessageIngest;
    public const string Send = CapabilityNames.Communication.Send;
    public const string WorkspaceApply = CapabilityNames.Communication.WorkspaceApply;
    public const string IdentityAssign = CapabilityNames.Communication.IdentityAssign;
    public const string LinkCodeRegister = CapabilityNames.Communication.LinkCodeRegister;
    public const string CoordinationStart = CapabilityNames.Communication.CoordinationStart;
    public const string CoordinationStartWork = CapabilityNames.Communication.CoordinationStartWork;
    public const string CoordinationStartBoard = CapabilityNames.Communication.CoordinationStartBoard;
    public const string CoordinationRespond = CapabilityNames.Communication.CoordinationRespond;
    public const string CoordinationRead = CapabilityNames.Communication.CoordinationRead;
    public const string CoordinationList = CapabilityNames.Communication.CoordinationList;
    public const string CoordinationResume = CapabilityNames.Communication.CoordinationResume;
    public const string CoordinationCancel = CapabilityNames.Communication.CoordinationCancel;
}

public static class MemoryCapabilities
{
    public const string BusinessRead = CapabilityNames.Memory.BusinessRead;
    public const string BusinessPropose = CapabilityNames.Memory.BusinessPropose;
    public const string UserRead = CapabilityNames.Memory.UserRead;
    public const string UserPropose = CapabilityNames.Memory.UserPropose;
}

public static class ProductManagementCapabilities
{
    public const string RoleBrief = CapabilityNames.Management.ProductRoleBrief;
    public const string PlanReview = CapabilityNames.Management.ProductPlanReview;
    public const string Escalation = CapabilityNames.Management.ProductEscalation;
    public const string Plan = CapabilityNames.ProductManagement.Plan;
    public const string ContextUpdate = CapabilityNames.ProductManagement.ContextUpdate;
}

public static class WorkBoardCapabilities
{
    public const string Read = CapabilityNames.WorkManagement.BoardRead;
    public const string Create = CapabilityNames.WorkManagement.BoardCreate;
    public const string Configure = CapabilityNames.WorkManagement.BoardConfigure;
    public const string ConfigureColumns = CapabilityNames.WorkManagement.BoardConfigureColumns;
}

public static class WorkItemCapabilities
{
    public const string Read = CapabilityNames.WorkManagement.ItemRead;
    public const string Start = CapabilityNames.WorkManagement.ItemStart;
    public const string Create = CapabilityNames.WorkManagement.ItemCreate;
    public const string ReadTypes = CapabilityNames.WorkManagement.ItemTypesReadV1;
    public const string RevisePlanning = CapabilityNames.WorkManagement.ItemPlanningReviseV1;
    public const string DecideApproval = CapabilityNames.WorkManagement.ItemApprovalDecideV1;
    public const string FinalizeDelivery = CapabilityNames.WorkManagement.ItemFinalizeDelivery;
    public const string Comment = CapabilityNames.WorkManagement.ItemComment;
    public const string ReadComments = CapabilityNames.WorkManagement.ItemCommentsRead;
    public const string CommentUpdate = CapabilityNames.WorkManagement.ItemCommentUpdateV1;
    public const string CommentDelete = CapabilityNames.WorkManagement.ItemCommentDeleteV1;
    public const string Estimate = CapabilityNames.WorkManagement.ItemEstimate;
    public const string Move = CapabilityNames.WorkManagement.ItemMove;
    public const string Complete = CapabilityNames.WorkManagement.ItemComplete;
    public const string Cancel = CapabilityNames.WorkManagement.ItemCancel;
    public const string Reopen = CapabilityNames.WorkManagement.ItemReopen;
    public const string PlanningChangeSet = CapabilityNames.WorkManagement.PlanningChangeSetV1;
    public const string Transfer = CapabilityNames.WorkManagement.ItemTransfer;
    public const string QualitySubmit = CapabilityNames.WorkManagement.ItemQualitySubmit;
}

/// <summary>Ticket-scoped, credential-free workspace operations brokered by C-Sweet.</summary>
public static class GitWorkspaceCapabilities
{
    public const string Sync = CapabilityNames.GitWorkspace.Sync;
    public const string ReservePersonal = CapabilityNames.GitWorkspace.ReservePersonal;
    public const string PreparePersonal = CapabilityNames.GitWorkspace.PreparePersonal;
    public const string Prepare = CapabilityNames.GitWorkspace.Prepare;
    public const string Refresh = CapabilityNames.GitWorkspace.Refresh;
    public const string Inspect = CapabilityNames.GitWorkspace.Inspect;
    public const string History = CapabilityNames.GitWorkspace.History;
    public const string Publish = CapabilityNames.GitWorkspace.Publish;
    public const string Cleanup = CapabilityNames.GitWorkspace.Cleanup;
    public const string ListLocks = CapabilityNames.GitWorkspace.ListLocks;
    public const string LockFile = CapabilityNames.GitWorkspace.LockFile;
    public const string UnlockFile = CapabilityNames.GitWorkspace.UnlockFile;
}

public static class WorkSprintCapabilities
{
    public const string Read = CapabilityNames.WorkManagement.SprintRead;
    public const string Create = CapabilityNames.WorkManagement.SprintCreate;
    public const string Start = CapabilityNames.WorkManagement.SprintStart;
    public const string Complete = CapabilityNames.WorkManagement.SprintComplete;
    public const string Cancel = CapabilityNames.WorkManagement.SprintCancel;
    public const string ManageScope = CapabilityNames.WorkManagement.SprintManageScope;
    public const string ManageCapacity = CapabilityNames.WorkManagement.SprintManageCapacity;
    public const string CarryOver = CapabilityNames.WorkManagement.SprintCarryOver;
    public const string ReadReports = CapabilityNames.WorkManagement.SprintReadReports;
}

public static class WorkAutomationCapabilities
{
    public const string Read = CapabilityNames.WorkManagement.AutomationRead;
    public const string Manage = CapabilityNames.WorkManagement.AutomationManage;
}

public static class WorkOrchestrationCapabilities
{
    public const string Read = CapabilityNames.WorkManagement.OrchestrationRead;
    public const string Preflight = CapabilityNames.WorkManagement.OrchestrationPreflight;
    public const string Start = CapabilityNames.WorkManagement.OrchestrationStart;
    public const string Pause = CapabilityNames.WorkManagement.OrchestrationPause;
    public const string Resume = CapabilityNames.WorkManagement.OrchestrationResume;
    public const string ReplanV1 = CapabilityNames.WorkManagement.OrchestrationReplanV1;
    public const string Cancel = CapabilityNames.WorkManagement.OrchestrationCancel;
    public const string Retry = CapabilityNames.WorkManagement.OrchestrationRetry;
    public const string DecideApproval = CapabilityNames.WorkManagement.OrchestrationDecideApproval;
    public const string ConfigureSoftwareTemplate =
        CapabilityNames.WorkManagement.OrchestrationConfigureSoftwareTemplate;
    public const string ConfigureProfile = CapabilityNames.WorkManagement.OrchestrationConfigureProfileV1;
    public const string Execute = CapabilityNames.WorkManagement.ExecutionRun;
}

public static class WorkFlowMetricCapabilities
{
    public const string Read = CapabilityNames.WorkManagement.FlowMetricsReadV1;
}

public static class GitMergeCapabilities
{
    public const string Review = CapabilityNames.GitMerge.Review;
    public const string Authorize = CapabilityNames.GitMerge.Authorize;
}

public static class SourceControlCapabilities
{
    public const string TeamRepositoryOptions = CapabilityNames.SourceControl.TeamRepositoryOptions;
    public const string ProvisionRepository = CapabilityNames.SourceControl.ProvisionRepository;
}

public static class WebCapabilities
{
    public const string Fetch = CapabilityNames.Web.Fetch;
    public const string Request = CapabilityNames.Web.Request;
    public const string Render = CapabilityNames.Web.Render;
    public const string Socket = CapabilityNames.Web.Socket;
}

public static class PluginCapabilities
{
    public const string State = CapabilityNames.Plugin.State;
}
