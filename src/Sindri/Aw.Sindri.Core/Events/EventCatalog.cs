using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>Every event type Sindri records (API spec §3.4): the phase that adds an event registers it here.</summary>
public static class EventCatalog
{
    /// <summary>Every entry.</summary>
    public static IReadOnlyList<EventCatalogEntry> All { get; } =
    [
        // one row per event type; phases append
        new(EventTypes.ProcessStarted, Public: true, typeof(ProcessStarted), "process.started:<epoch>") { Invalidates = [ApiViews.Status] },
        new(EventTypes.ProcessStopped, Public: true, typeof(ProcessStopped), "process.stopped:<epoch>") { Invalidates = [ApiViews.Status] },
        new(EventTypes.ProfileApproved, Public: true, typeof(ProfileApproved), "profile.approved:<hash>:after:<seq>")
            { Invalidates = [ApiViews.Status, ApiViews.Profile, ApiViews.Services, ApiViews.NeedsYou] },
        new(EventTypes.ProfileApprovalsRemoved, Public: false, PublicPayload: null, "profile.approvals.removed"),
        new("service.heartbeat", Public: true, typeof(Heartbeat), "service.heartbeat:<epoch>:<slot>") { Invalidates = [ApiViews.Status] },
        new(EventTypes.ContextSourcesSynced, Public: true, typeof(ContextSourcesSynced), "context.sources.synced:<epoch>:<source>:<slot>"),
        new(EventTypes.ContextMapImported, Public: true, typeof(ContextMapImported), "context.map.imported:<hash>:v<version>"),
        new(EventTypes.ContextMapReviewed, Public: true, typeof(ContextMapReviewed), "context.map.reviewed:<overrideId>"),
        new(EventTypes.ContextMapPromoted, Public: true, typeof(ContextMapPromoted), "context.map.promoted:<repo>:v<version>"),
        new(EventTypes.ContextMapRefreshed, Public: true, typeof(ContextMapRefreshed), "context.map.refreshed:<repo>:v<version>")
            { Invalidates = [ApiViews.Jobs] },
        new(EventTypes.ContextMapHeld, Public: false, PublicPayload: null, "context.map.held:<repo>:v<version>"),
        new(EventTypes.ContextMapPublished, Public: true, typeof(ContextMapPublishedPublic), "context.map.published:<repo>:v<version>")
            { Invalidates = [ApiViews.Jobs] },
        new(EventTypes.ContextMapHoldDropped, Public: false, PublicPayload: null, "context.map.hold.dropped:<repo>:v<version>:<ulid>"),
        new(EventTypes.CodeIndexBuilt, Public: false, PublicPayload: null, "codeindex.built:<repo>:<commit>:<ulid>")
            { Invalidates = [ApiViews.CodeIndex, ApiViews.Jobs] },
        new(EventTypes.ScopingApproved, Public: true, typeof(ScopingApproved), "scoping.approved:<packetHash>"),
        new(EventTypes.ScopingEscape, Public: true, typeof(ScopingEscape), "scoping.escape:<packetHash>:<station>:<reference>"),
        new(EventTypes.ContextMapProposed, Public: true, typeof(ContextMapProposed), "context.map.proposed:<run>:<rows hash16>"),
        new(EventTypes.ContextMapBuilt, Public: true, typeof(ContextMapBuilt), "context.map.built:<epoch>:<slot>"),
        new(EventTypes.WorkflowCreated, Public: true, typeof(WorkflowChangedPublic), "workflow.created:<workflow id>"),
        new(EventTypes.WorkflowRevised, Public: true, typeof(WorkflowChangedPublic), "workflow.revised:<command id>"),
        new(EventTypes.WorkflowActivated, Public: true, typeof(WorkflowChangedPublic), "workflow.activated:<command id>"),
        new(EventTypes.WorkflowPaused, Public: true, typeof(WorkflowChangedPublic), "workflow.paused:<command id>"),
        new(EventTypes.WorkflowArchived, Public: true, typeof(WorkflowChangedPublic), "workflow.archived:<workflow id>"),
        new(EventTypes.WorkflowRunStarted, Public: true, typeof(WorkflowRunPublic), "workflow.run.started:<run id>"),
        new(EventTypes.WorkflowRunFinished, Public: true, typeof(WorkflowRunPublic), "workflow.run.finished:<run id>"),
        new(EventTypes.WorkflowRunCancelled, Public: true, typeof(WorkflowRunPublic), "workflow.run.cancelled:<run id>"),
        new(EventTypes.WorkflowNodeStarted, Public: true, typeof(WorkflowNodePublic), "workflow.node.started:<run id>:<node id>:<item index>"),
        new(EventTypes.WorkflowNodeFinished, Public: true, typeof(WorkflowNodePublic), "workflow.node.finished:<run id>:<node id>:<item index>"),
        new(EventTypes.WorkflowNodeAgentChanged, Public: true, typeof(WorkflowNodePublic),
            "workflow.node.agent.changed:<run id>:<node id>:<item index>:<sequence>"),
        new(EventTypes.WorkflowNodeFailed, Public: true, typeof(WorkflowNodePublic), "workflow.node.failed:<run id>:<node id>:<item index>"),
        new(EventTypes.WorkflowNodeTakenOver, Public: false, PublicPayload: null, "workflow.node.taken-over:<run id>:<node id>:<item index>:<command id>")
            { Invalidates = [ApiViews.Timeline] },
        new(EventTypes.WorkflowNodeHandedBack, Public: false, PublicPayload: null, "workflow.node.handed-back:<run id>:<node id>:<item index>:<command id>")
            { Invalidates = [ApiViews.Timeline] },
        new(EventTypes.WorkflowNotify, Public: false, PublicPayload: null, "workflow.notify:<run id>:<node id>[:<item>]"),
        new(EventTypes.WorkflowNotesCleared, Public: true, typeof(WorkflowNotesClearedPublic),
            "workflow.notes.cleared:<run id>:<note sequence>[:<selection hash>]")
            { Invalidates = [ApiViews.NeedsYou] },
        new(EventTypes.WorkflowQuestion, Public: true, typeof(WorkflowQuestionPublic), "workflow.question:<run id>:<node id>[:<item index>]")
            { Invalidates = [ApiViews.NeedsYou] },
        new(EventTypes.WorkflowAnswered, Public: true, typeof(WorkflowAnsweredPublic), "workflow.answered:<run id>:<node id>[:<item index>]")
            { Invalidates = [ApiViews.NeedsYou] },
        new(EventTypes.WorkflowResumeRequested, Public: false, PublicPayload: null,
            "workflow.resume.requested:<run id>:<node id>[:<item index>]:q<question sequence>"),
        new(EventTypes.WorkflowResumeStopped, Public: false, PublicPayload: null,
            "workflow.resume.stopped:<run id>:<node id>[:<item index>]:q<question sequence>"),
        new(EventTypes.CommandHandled, Public: false, PublicPayload: null, "command.handled:<commandId>[:final]"),
        new(EventTypes.RecipeRegistered, Public: true, typeof(RecipeRegistered), "recipe.registered:<hash>"),
        new(EventTypes.RecipeApproved, Public: true, typeof(RecipeApproved), "recipe.approved:<hash>:after:<seq>"),
        new(EventTypes.RecipeRevoked, Public: true, typeof(RecipeRevoked), "recipe.revoked:<hash>"),
        new(EventTypes.ItemCreated, Public: true, typeof(ItemCreatedPublic), "item.created:<itemId>")
            { Invalidates = [ApiViews.Queue, ApiViews.Items, ApiViews.Item, ApiViews.Timeline] },
        new(EventTypes.ItemStateChanged, Public: true, typeof(ItemStateChanged), "item.state-changed:<itemId>:v<version>")
            { Invalidates = [ApiViews.Queue, ApiViews.Items, ApiViews.Item, ApiViews.Timeline, ApiViews.NeedsYou, ApiViews.Requests, ApiViews.Decisions] },
        new(EventTypes.ItemHandoff, Public: false, PublicPayload: null, "item.handoff:<itemId>"),
        new(EventTypes.ItemLinked, Public: true, typeof(ItemLinked), "item.linked:<itemId>:<record>")
            { Invalidates = [ApiViews.Items, ApiViews.Item, ApiViews.Timeline] },
        new(EventTypes.ProjectAttached, Public: true, typeof(ProjectAttached), "project.attached:<projectId>") { Invalidates = [ApiViews.Projects] },
        new(EventTypes.ProjectChanged, Public: true, typeof(ProjectChanged), "project.changed:<projectId>:v<version>") { Invalidates = [ApiViews.Projects] },
        new(EventTypes.ProjectDetached, Public: true, typeof(ProjectDetached), "project.detached:<projectId>:v<version>") { Invalidates = [ApiViews.Projects] },
        new(EventTypes.ProjectHidden, Public: true, typeof(ProjectHidden), "project.hidden:<linear>:v<version>") { Invalidates = [ApiViews.Projects] },
        new(EventTypes.ProjectLedNoted, Public: true, typeof(ProjectLedNoted), "project.led.noted:<linear>:v<version>") { Invalidates = [ApiViews.Projects] },
        // issue 5255: private until the app has a digest page to refresh; one key for both, so a due time ends once
        new(EventTypes.DigestDelivered, Public: false, PublicPayload: null, "digest:<due time, UTC>"),
        new(EventTypes.DigestMarked, Public: false, PublicPayload: null, "digest:<due time, UTC>"),
        new(EventTypes.QuotaAlert, Public: false, PublicPayload: null, "quota.alert:<launchId>:<asked at, unix ms>"),
        new(EventTypes.QuotaDecision, Public: false, PublicPayload: null, "quota.decision:<launchId>:<commandId>"),
        // messages spec §5.3 (M1e writes it): counts only; private until a page reads it
        new(EventTypes.MessagesSynced, Public: false, PublicPayload: null, "messages.synced:<epoch>:<slot>"),
        new(EventTypes.LinearIssueCreated, Public: false, PublicPayload: null, "linear.issue.created:<clientId>"),
        new(EventTypes.LinearCommentPosted, Public: false, PublicPayload: null, "linear.comment.posted:<clientId>"),
        new(EventTypes.LinearIssueChanged, Public: false, PublicPayload: null, "linear.issue.changed:<issue key>:<commandId>"),
        new(EventTypes.LinearProjectCreated, Public: false, PublicPayload: null, "linear.project.created:<clientId>"),
        new(EventTypes.LinearProjectChanged, Public: false, PublicPayload: null, "linear.project.changed:<project key>:<commandId>"),
        new(EventTypes.LinearProjectUpdatePosted, Public: false, PublicPayload: null, "linear.project.update.posted:<clientId>"),
        new(EventTypes.TodoAdded, Public: false, PublicPayload: null, "todo.added:<by>:client:<clientId> | todo.added:<todoId>"),
        new(EventTypes.TodoChanged, Public: false, PublicPayload: null, "todo:<todoId>:v<version>"),
        new(EventTypes.TodoDone, Public: false, PublicPayload: null, "todo:<todoId>:v<version>"),
        new(EventTypes.TodoReopened, Public: false, PublicPayload: null, "todo:<todoId>:v<version>"),
        new(EventTypes.TodoRemoved, Public: false, PublicPayload: null, "todo:<todoId>:v<version>"),
        new(EventTypes.TodoRestored, Public: false, PublicPayload: null, "todo:<todoId>:v<version>"),
        new(EventTypes.TodoConflicted, Public: false, PublicPayload: null, "todo.conflicted:<todoId>:<noteHash>"),
        new(EventTypes.TodoConflictResolved, Public: false, PublicPayload: null, "todo.conflict.resolved:<todoId>:<ulid>"),
        new(EventTypes.TodoConflictReopened, Public: false, PublicPayload: null, "todo.conflict.reopened:<todoId>:<ulid>"),
        new(EventTypes.TodoNoteHeld, Public: false, PublicPayload: null, "todo.note.held:<noteHash>"),
        new(EventTypes.TodoNoteHeldResolved, Public: false, PublicPayload: null, "todo.note.held.resolved:<noteHash>:<ulid>"),
        new(EventTypes.TodoNoteHeldReopened, Public: false, PublicPayload: null, "todo.note.held.reopened:<noteHash>:<ulid>"),
        new(EventTypes.TodoNoteImported, Public: false, PublicPayload: null, "todo.note.imported:<vault>:<ulid>"),
        new(EventTypes.TodoNoteSynced, Public: false, PublicPayload: null, "todo.note.synced:<noteHash>:<ulid>"),
        new(EventTypes.HomeRowRaised, Public: true, typeof(HomeEventPublic), "home.row.raised:<rowId>:<slot>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeRowChanged, Public: true, typeof(HomeEventPublic), "home.row.changed:<rowId>:v<version>:<slot>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeRowCleared, Public: true, typeof(HomeEventPublic), "home.row.cleared:<rowId>:<slot>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeRowSeen, Public: true, typeof(HomeEventPublic), "home.row.seen:<rowId>:v<version>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeRowSnoozed, Public: true, typeof(HomeEventPublic), "home.row.snoozed:<rowId>:v<version>:<slot>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeRowWoke, Public: true, typeof(HomeEventPublic), "home.row.woke:<rowId>:v<version>:<slot>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeRowDone, Public: true, typeof(HomeEventPublic), "home.row.done:<rowId>:v<version>:<slot>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeRowRevived, Public: true, typeof(HomeEventPublic), "home.row.revived:<rowId>:v<version>:<slot>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeRowMuted, Public: true, typeof(HomeEventPublic), "home.row.muted:<rowId>:v<version>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeDecisionClarified, Public: true, typeof(HomeEventPublic), "home.decision.clarified:<rowId>:<at>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeActSent, Public: true, typeof(HomeEventPublic), "home.act.sent:<actId>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeActLanded, Public: true, typeof(HomeEventPublic), "home.act.landed:<actId>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeActFailed, Public: true, typeof(HomeEventPublic), "home.act.failed:<actId>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeBriefWritten, Public: true, typeof(HomeEventPublic), "home.brief.written:<ulid>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.HomeCursorMoved, Public: true, typeof(HomeEventPublic), "home.cursor.moved:<ulid>") { Invalidates = [ApiViews.Home] },
        new(EventTypes.RequestFiled, Public: true, typeof(RequestFiledPublic), "request.filed:<requestId>")
            { Invalidates = [ApiViews.NeedsYou, ApiViews.Requests, ApiViews.Decisions, ApiViews.Queue, ApiViews.Items, ApiViews.Item, ApiViews.Timeline] },
        new(EventTypes.DecisionRecorded, Public: true, typeof(DecisionRecordedPublic), "decision.recorded:<decisionId>")
            { Invalidates = [ApiViews.NeedsYou, ApiViews.Requests, ApiViews.Decisions, ApiViews.Queue, ApiViews.Items, ApiViews.Item, ApiViews.Timeline] },
        new(EventTypes.WorkflowStarted, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:<run id>:<activity id>[:<content hash>]"),
        new(EventTypes.WorkflowTransition, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:<run id>:<activity id>[:<content hash>]"),
        new(EventTypes.WorkflowRefused, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:<run id>:<activity id>[:<content hash>]"),
        new(EventTypes.WorkflowShifted, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:<run id>:<activity id>[:<content hash>]"),
        new(EventTypes.WorkflowNotified, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:<run id>:<activity id>[:<content hash>]"),
        new(EventTypes.WorkflowExpired, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:<run id>:<activity id>[:<content hash>]"),
        new(EventTypes.WorkflowHeavy, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:<run id>:<activity id>[:<content hash>]"),
        new(EventTypes.WorkflowInjection, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:<run id>:<activity id>[:<content hash>]"),
        new(EventTypes.WorkflowRetired, Public: true, typeof(WorkflowEventPayload), "workflow:<workflow id>:retired"),
        new(EventTypes.WorkflowRetireDone, Public: false, PublicPayload: null, "workflow:retire-pass:done"),
        new(EventTypes.ServiceRan, Public: true, typeof(ServiceRan), "service.ran:<name>:<epoch>:<slot> | service.ran:<name>:manual:<jobId>")
            { Invalidates = [ApiViews.Status, ApiViews.Services, ApiViews.NeedsYou] },
        new(EventTypes.JobStarted, Public: true, typeof(JobStarted), "job.started:<jobId>")
            { Invalidates = [ApiViews.Job, ApiViews.Jobs, ApiViews.Services, ApiViews.ContextLenses, ApiViews.ContextHistory] },
        new(EventTypes.JobProgress, Public: true, typeof(JobProgress), "job.progress:<jobId>:<n>") { Invalidates = [ApiViews.Job, ApiViews.Jobs] },
        new(EventTypes.JobFinished, Public: true, typeof(JobFinishedPublic), "job.finished:<jobId>")
            { Invalidates = [ApiViews.Job, ApiViews.Jobs, ApiViews.Services, ApiViews.ContextLenses, ApiViews.ContextHistory] },
        new(EventTypes.JobWaiting, Public: true, typeof(JobWaiting), "job.waiting:<jobId>:<n>") { Invalidates = [ApiViews.Job, ApiViews.Jobs, ApiViews.Setup] },
        new(EventTypes.JobResumed, Public: true, typeof(JobResumed), "job.resumed:<jobId>:<n>") { Invalidates = [ApiViews.Job, ApiViews.Jobs, ApiViews.Setup] },
        new(EventTypes.JobCancelled, Public: true, typeof(JobCancelled), "job.cancelled:<jobId>")
            { Invalidates = [ApiViews.Job, ApiViews.Jobs, ApiViews.Services, ApiViews.ContextLenses, ApiViews.ContextHistory] },
        new(EventTypes.AgentOp, Public: false, PublicPayload: null, "agent.op:<actId>"),
        new(EventTypes.ServicePaused, Public: true, typeof(ServicePaused), "service.paused:<name>:<commandId>")
            { Invalidates = [ApiViews.Services, ApiViews.Status] },
        new(EventTypes.ServiceResumed, Public: true, typeof(ServiceResumed), "service.resumed:<name>:<commandId>")
            { Invalidates = [ApiViews.Services, ApiViews.Status] },
        new(EventTypes.ProfileChecked, Public: true, typeof(ProfileChecked), "profile.checked:<previousCheckSequence>")
            { Invalidates = [ApiViews.Status, ApiViews.Profile, ApiViews.NeedsYou] },
        new(EventTypes.FleetChanged, Public: true, typeof(FleetChanged), "fleet.changed:<provider>:<id>:<change>:<observedAtMs>")
            { Invalidates = [ApiViews.Status] },
        new(EventTypes.ItemOpenRequested, Public: true, typeof(ItemOpenRequestedPublic), "item.open-requested:<launchId>")
            { Invalidates = [ApiViews.Launch, ApiViews.Item, ApiViews.Items, ApiViews.Timeline] },
        new(EventTypes.LaunchStarted, Public: true, typeof(LaunchStartedPublic), "launch.outcome:<launchId>")
            { Invalidates = [ApiViews.Launch, ApiViews.LaunchPicks, ApiViews.Item, ApiViews.Items, ApiViews.Timeline, ApiViews.NeedsYou] },
        new(EventTypes.LaunchWaiting, Public: true, typeof(LaunchWaiting), "launch.waiting:<launchId>") { Invalidates = [ApiViews.Launch, ApiViews.Item] },
        new(EventTypes.LaunchOwnerWaiting, Public: true, typeof(LaunchOwnerWaiting), "launch.owner-waiting:<launchId>:<turnEndedAtMs>")
            { Invalidates = [ApiViews.Launch, ApiViews.Item, ApiViews.Timeline, ApiViews.NeedsYou] },
        new(EventTypes.ModelPicked, Public: true, typeof(ModelPicked), "model.pick:<launchId>")
            { Invalidates = [ApiViews.Launch, ApiViews.LaunchPicks, ApiViews.Timeline] },
        new(EventTypes.ContextModelCalled, Public: true, typeof(ContextModelCalled), "context.model.called:<callId>") { Invalidates = [ApiViews.Jobs] },
        new(EventTypes.ModelPicking, Public: true, typeof(ModelPicking), "model.picking:<launchId>")
            { Invalidates = [ApiViews.Launch, ApiViews.LaunchPicks, ApiViews.Timeline] },
        new(EventTypes.LaunchFailed, Public: true, typeof(LaunchFailed), "launch.outcome:<launchId>")
            { Invalidates = [ApiViews.Launch, ApiViews.LaunchPicks, ApiViews.Item, ApiViews.Items, ApiViews.Timeline, ApiViews.NeedsYou,
                ApiViews.LaunchTargets], },
        new(EventTypes.LaunchProbed, Public: true, typeof(LaunchProbed), "launch.probed:<probe>") { Invalidates = [ApiViews.LaunchTargets, ApiViews.Item] },
        new(EventTypes.SessionEnded, Public: true, typeof(SessionEnded), "session.ended:<launch>")
            { Invalidates = [ApiViews.Launch, ApiViews.LaunchPicks, ApiViews.Item, ApiViews.Items, ApiViews.Timeline] },
        new(EventTypes.LaunchReturned, Public: true, typeof(LaunchReturned), "launch.returned:<launch>:<time>:<running>") { Invalidates = [ApiViews.Item] },
        new(EventTypes.LaunchRevived, Public: true, typeof(LaunchRevived), "launch.revived:<launch>:<n>")
            { Invalidates = [ApiViews.Launch, ApiViews.LaunchPicks, ApiViews.Item, ApiViews.Items, ApiViews.Timeline] },
        new(EventTypes.SessionUsage, Public: false, PublicPayload: null, "session.usage:<launch>:<n>"),
        new(EventTypes.LaunchSessionReported, Public: true, typeof(LaunchSessionReported), "launch.session-reported:<launch>")
            { Invalidates = [ApiViews.Launch, ApiViews.Item] },
        new(EventTypes.LaunchViewerAttached, Public: true, typeof(LaunchViewerAttached), "launch.viewer-attached:<launch>")
            { Invalidates = [ApiViews.Launch, ApiViews.Item] },
        new(EventTypes.SandboxDenied, Public: true, typeof(SandboxDenied), "sandbox.denied:<launch>:<kind>:<targetHash>:<count>")
            { Invalidates = [ApiViews.Launch, ApiViews.Item] },
        new(EventTypes.SandboxLimitHit, Public: true, typeof(SandboxLimitHit), "sandbox.limit-hit:<launch>:<kind>:<n>")
            { Invalidates = [ApiViews.Launch, ApiViews.Item] },
        new(EventTypes.SandboxAllowed, Public: true, typeof(SandboxEntryAllowed), "sandbox.allowed:<command id>"),
        new(EventTypes.ReviewLoginSet, Public: true, typeof(ReviewLoginSet), "review.login-set:<command id>"),
        new(EventTypes.SandboxLearnEnded, Public: true, typeof(SandboxLearnEnded), "sandbox.learn-ended:<repo|all>:<atTicks>"),
        new(EventTypes.LaunchTakeoverOpened, Public: true, typeof(LaunchTakeoverOpened), "launch.takeover-opened:<nonce>")
            { Invalidates = [ApiViews.Launch, ApiViews.Item] },
        new(EventTypes.SetupStepChanged, Public: true, typeof(SetupStepChanged), "setup.step.changed:<id>:<state>:<n>") { Invalidates = [ApiViews.Setup] },
        new(EventTypes.RepoAdded, Public: true, typeof(RepoAddedPublic), "repo.added:<repo>") { Invalidates = [ApiViews.Setup] },
        new(EventTypes.RepoOnboarded, Public: true, typeof(RepoOnboarded), "repo.onboarded:<repo>:<hash>") { Invalidates = [ApiViews.Setup] },
        new(EventTypes.ContextPinWritten, Public: true, typeof(ContextPinWritten), "context.pin.written:<hash>")
            { Invalidates = [ApiViews.Profile, ApiViews.NeedsYou] },
        new(EventTypes.ReviewFixSent, Public: false, PublicPayload: null, "review.fix-sent:<itemId>:<commandId>"),
        new(EventTypes.ContextPageWritten, Public: true, typeof(ContextPageWritten), "context.page.written:<hash>")
            { Invalidates = [ApiViews.Profile, ApiViews.NeedsYou] },
        new(EventTypes.RecipeRegistrationCompleted, Public: true, typeof(RecipeRegistrationCompleted), "recipe.registration.completed:<epoch>")
            { Invalidates = [ApiViews.Setup, ApiViews.Recipes] },
        new(EventTypes.McpRegistered, Public: true, typeof(McpRegistered), "mcp.registered:<commandId>") { Invalidates = [ApiViews.Setup] },
        new(EventTypes.SetupConsentGiven, Public: true, typeof(SetupConsentGiven), "setup.consent.given:<profileHash>") { Invalidates = [ApiViews.Setup] },
        new(EventTypes.SetupFirstWorkflowCreated, Public: true, typeof(SetupFirstWorkflowCreated), "setup.first_workflow.created")
            { Invalidates = [ApiViews.Setup] },
        new(EventTypes.ConnectionNeedsSignIn, Public: true, typeof(ConnectionNeedsSignIn), "connection.needs-sign-in:<name>:<atTicks>")
            { Invalidates = [ApiViews.NeedsYou] },
        new(EventTypes.ConnectionSignedIn, Public: true, typeof(ConnectionSignedIn), "connection.signed-in:<name>:<atTicks>")
            { Invalidates = [ApiViews.NeedsYou] },
        new(EventTypes.ConnectionRemoved, Public: false, PublicPayload: null, "connection.removed:<name>:<atTicks>"),
        new(EventTypes.ConnectionSignInRequested, Public: false, PublicPayload: null, "connection.sign-in-requested:<name>:<atTicks>"),
        new(EventTypes.MemoryFactsForgotten, Public: false, PublicPayload: null, "memory.facts.forgotten:<memory>:<selector>:<atTicks>"),
        new(EventTypes.ConnectionPolled, Public: false, PublicPayload: null, "connection.polled:<name>:<kind>:<atTicks>"),
        new(EventTypes.WorkflowTriggerSkipped, Public: false, PublicPayload: null, "workflow.trigger.skipped:<workflow>:<deliveryKey>:<reason>"),
        new(EventTypes.CatchUpCapped, Public: false, PublicPayload: null, "catchup.capped:<name>:<kind>:<atTicks>"),
        new(EventTypes.ViewsRebuilt, Public: false, PublicPayload: null, "views.rebuilt:<commandId>"),
        new(EventTypes.BoardCreated, Public: true, typeof(BoardEventPublic), "board.created:<board>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardAdded, Public: true, typeof(BoardEventPublic), "board.card.added:<card>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardMoved, Public: true, typeof(BoardEventPublic), "board.card:<card>:v<version>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardPrBound, Public: true, typeof(BoardEventPublic), "board.card:<card>:v<version>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardDetailsSet, Public: true, typeof(BoardEventPublic), "board.card.details.set:<card>:<commandId>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardFlagsSet, Public: true, typeof(BoardEventPublic), "board.card:<card>:v<version>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardReplyRequested, Public: true, typeof(BoardEventPublic), "board.card.reply.requested:<card>:<replyId>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardReplied, Public: true, typeof(BoardEventPublic), "board.card.replied:<card>:<replyId>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardReplyRejected, Public: true, typeof(BoardEventPublic), "board.card.reply.rejected:<card>:<replyId>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardReplyReconciled, Public: true, typeof(BoardEventPublic), "board.card.reply.reconciled:<card>:<replyId>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardRemoved, Public: true, typeof(BoardEventPublic), "board.card.removed:<card>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardAgentStopped, Public: true, typeof(BoardEventPublic), "board.card.agent.stopped:<card>:<launch>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardColumnStarted, Public: true, typeof(BoardEventPublic), "board.column.started:<card>:<rule>:<entry>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardColumnBriefSent, Public: true, typeof(BoardEventPublic), "board.column.brief.sent:<card>:<entry>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardColumnReported, Public: true, typeof(BoardEventPublic), "board.column.reported:<card>:<entry>:<position>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardArchiveSet, Public: true, typeof(BoardEventPublic), "board.card:<card>:v<version>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardUpdated, Public: true, typeof(BoardEventPublic), "board.card.updated:<card>:<textHash>:<afterSeq>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardLinked, Public: true, typeof(BoardEventPublic), "board.card.linked:<card>:<kind>:<refHash>[:<pickedAfter>]")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardLinkConflicted, Public: true, typeof(BoardEventPublic), "board.card.link.conflicted:<card>:<kind>:<refHash>:<heldBy>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardMergeUnanswered, Public: true, typeof(BoardEventPublic), "board.card.merge.unanswered:<card>:<prHash>:<head>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardProofRecorded, Public: true, typeof(BoardEventPublic), "board.card.proof.recorded:<card>:<headCommit>:<checkOrPackHash>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardProofPolicySet, Public: true, typeof(BoardEventPublic), "board.card.proof-policy.set:<card>:<afterSeq>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardProofBaselineAccepted, Public: true, typeof(BoardEventPublic),
            "board.card.proof.baseline.accepted:<card>:<headCommit>:<key>:<sha256>:<afterSeq>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardMerged, Public: true, typeof(BoardEventPublic), "board.card.merged:<card>:<prHash>:<head>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardCardReopened, Public: true, typeof(BoardEventPublic), "board.card.reopened:<card>:<revertHash> | board.card:<card>:v<version>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardPrClosed, Public: true, typeof(BoardEventPublic), "board.pr.closed:<owner/name#number>:<slot>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.SessionLinked, Public: true, typeof(BoardEventPublic), "session.linked:<session>:<ulid>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.SessionUnlinked, Public: true, typeof(BoardEventPublic), "session.unlinked:<session>:<ulid>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.WorktreeTracked, Public: true, typeof(BoardEventPublic), "worktree.tracked:<worktree>:<madeAtTicks>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.WorktreePrBound, Public: true, typeof(BoardEventPublic), "worktree.pr.bound:<worktree>:<slotTicks>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.WorktreeReleased, Public: true, typeof(BoardEventPublic), "worktree.released:<worktree>:<trackedAtTicks>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.CollisionDetected, Public: true, typeof(BoardEventPublic),
            "collision.detected:<firstWorktree>:<secondWorktree>:<fileSetHash>:<severity>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.RexFocusAttempted, Public: false, PublicPayload: null, "rex.focus.attempted:<commandId>"),
        new(EventTypes.RexWallSynced, Public: false, PublicPayload: null, "rex.wall.synced:<commandId>"),
        new(EventTypes.BoardAssigneeSet, Public: true, typeof(BoardEventPublic), "board.assignee.set:<board>") { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardAssigneeSynced, Public: true, typeof(BoardEventPublic), "board.assignee.synced:<board>:<snapshot>")
            { Invalidates = [ApiViews.Boards] },
        new(
            EventTypes.BoardSettingsUpdated,
            Public: true,
            typeof(BoardEventPublic),
            "board.settings.updated:<board>:<autoMove>:<maxConcurrentAgents>:<atTicks>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardArchived, Public: true, typeof(BoardEventPublic), "board.archived:<board>:<archived>:<atTicks>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardBindingSaved, Public: true, typeof(BoardEventPublic), "board.binding.saved:<binding>:r<revision>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardColumnRuleSaved, Public: true, typeof(BoardEventPublic), "board.column.rule.saved:<binding>:r<revision>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.TriageReopened, Public: false, PublicPayload: null, "triage.reopened:<command id>"),
        new(EventTypes.BoardBindingStateSet, Public: true, typeof(BoardEventPublic), "board.binding.state:<binding>:r<revision>")
            { Invalidates = [ApiViews.Boards] },
        new(EventTypes.BoardBindingDispatched, Public: false, PublicPayload: null,
            "board.binding.dispatch:<binding>:r<revision>:<card>:v<version>:<event>:<column>"),
        new(EventTypes.BoardBindingSettled, Public: false, PublicPayload: null, "board.binding.settled:<run id>"),
        new(EventTypes.BoardPrObserved, Public: false, PublicPayload: null, "board.pr.observed:<kind>:<owner/name>#<number>:<delivery>"),
        new(EventTypes.ReviewCiChanged, Public: true, typeof(ReviewCiChanged), "review.ci.changed:<atTicks>"),
        new(EventTypes.ReviewSubmitted, Public: true, typeof(ReviewSubmitted), "review.submitted:<marker>:<outcome>"),
        new(EventTypes.CanvasPublished, Public: true, typeof(BoardEventPublic), "canvas.published:<canvas>:v<version>"),
        new(EventTypes.CanvasRemoved, Public: true, typeof(BoardEventPublic), "canvas.removed:<canvas>"),
        new(EventTypes.GatewayTokenMinted, Public: false, PublicPayload: null, "gateway.token.minted:<commandId>"),
    ];
}
