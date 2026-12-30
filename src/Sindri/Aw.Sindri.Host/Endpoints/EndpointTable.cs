namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// Maps every Sindri endpoint under /sindri (factory addendum §17.21 API): each binds, calls one service and maps its Result.
/// Queries are GETs and commands POSTs (ARCH-CQRS-001); each slice adds one line under its group's anchor (API spec C7).
/// </summary>
internal static class EndpointTable
{
    internal static WebApplication MapSindriEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/sindri");
        var queries = group.MapGroup(string.Empty).WithMetadata(QueryRouteMetadata.Instance);   // X-Sindri-After honoured (read-your-writes)
        var commands = group.MapGroup(string.Empty).WithMetadata(CommandRouteMetadata.Instance);   // Origin refused before binding (SND-API-008)

        _ = app.UseWebSockets();   // the terminal route (agents spec §15.8) is the one WebSocket
        _ = group.MapTerminalSocket();
        _ = MapQueries(queries);
        _ = MapCommands(commands);
        _ = queries.MapRemoteReads();
        _ = queries.MapNotificationReads();
        _ = commands.MapRemoteWrites();
        _ = app.MapRemoteApp();   // /app on the remote port (boards PR 13); 404 on this one
        return app;
    }

    private static RouteGroupBuilder MapQueries(RouteGroupBuilder queries)
    {
        // ---- queries: one line per slice, sorted ----
        _ = queries.MapGetEventCatalog();
        _ = queries.MapGetItem();
        _ = queries.MapGetJob();
        _ = queries.MapGetLaunch();
        _ = queries.MapGetLaunchTargets();
        _ = MapSandboxQueries(queries);
        _ = queries.MapListJobs();
        _ = queries.MapGetItemTimeline();
        _ = MapProjectQueries(queries);
        _ = queries.MapGetQueue().MapGetReviews().MapGetReviewPage().MapGetLibrary().MapGetLibraryDoc().MapListLinearIssues().MapGetLinearIssue().MapGetLinearTriage();
        _ = queries.MapGetSession().MapEndedSessionMessage().MapGetLastStart();
        _ = queries.MapGetRunSuspension();
        _ = queries.MapGetNeedsYou();
        _ = queries.MapListDecisions();
        _ = queries.MapListRequests();
        _ = queries.MapGetProfile();
        _ = queries.MapGetSetup().MapGetOpenRuns().MapScanRepos();
        _ = queries.MapGetStatus();
        _ = queries.MapListCommands();
        _ = queries.MapListItems();
        _ = queries.MapListServices();
        _ = queries.MapListSessions();
        _ = queries.MapPingProcess();
        _ = queries.MapReadLedger();
        _ = queries.MapGetLaunchPicks();
        _ = queries.MapStreamEvents();
        _ = MapCodeIndexQueries(queries);
        return MapContextQueries(queries);
    }

    private static RouteGroupBuilder MapProjectQueries(RouteGroupBuilder queries)
    {
        _ = queries.MapConnectionReads();
        _ = queries.MapMemoryReads();
        _ = queries.MapResourceReads();
        _ = queries.MapWorktreeReads();
        _ = queries.MapToolkitReads().MapWorkshopReads().MapWorkshopRunReads();
        _ = queries.MapProposalReads();
        _ = queries.MapGetDigest();
        _ = queries.MapListLinearProjects();
        _ = queries.MapGetLiveLinearProject();
        _ = queries.MapGetProject();
        _ = queries.MapTodoReads();
        _ = queries.MapBoardDefinitionReads().MapBoardReads().MapFixProofReads().MapWakeRead().MapMateRead().MapSessionChatRead().MapInstructionsRead();
        _ = queries.MapHomeReads();
        _ = queries.MapUsageReads();
        _ = queries.MapWorkflowReads();
        _ = queries.MapWorkflowWait();
        _ = queries.MapStepMessage();
        _ = queries.MapGetProjects();
        _ = queries.MapMessagesReads();
        _ = queries.MapResolveLinks();
        _ = queries.MapGetLinearLookups();
        _ = queries.MapGetLinearSince();
        _ = queries.MapMissionReads();
        _ = queries.MapGetLinearConnection();
        return queries;
    }

    private static RouteGroupBuilder MapSandboxQueries(RouteGroupBuilder queries)
    {
        _ = queries.MapCheckSandbox();
        _ = queries.MapGetSandboxStatus();
        _ = queries.MapGetSkills();
        _ = queries.MapListDenials();
        return queries;
    }

    private static RouteGroupBuilder MapCodeIndexQueries(RouteGroupBuilder queries)
    {
        _ = queries.MapGetCodeIndexStatus();
        _ = queries.MapFindCodeSymbols();
        _ = queries.MapGetCodeCallers();
        _ = queries.MapGetCodeCallees();
        return queries;
    }

    private static RouteGroupBuilder MapContextQueries(RouteGroupBuilder queries)
    {
        _ = queries.MapExportContextMap().MapGetIndexStatus();
        _ = queries.MapGetContextConcepts();
        _ = queries.MapGetContextPages();
        _ = queries.MapGetContextConceptMembers();
        _ = queries.MapGetContextConceptGlossary();
        _ = queries.MapGetContextPinSuggest();
        _ = queries.MapGetContextPins();
        _ = queries.MapExportContextReview();
        _ = queries.MapFindContextPath();
        _ = queries.MapGetContextFileMap();
        _ = queries.MapGetContextHistory();
        _ = queries.MapGetContextLenses();
        _ = queries.MapGetContextSubgraph();
        _ = queries.MapSearchContextMap();
        _ = queries.MapGetContextCode();
        _ = queries.MapPreviewContextPages();
        _ = queries.MapGetContextEvalMap();
        _ = queries.MapGetContextMap();
        _ = queries.MapGetContextWholeMap();
        _ = queries.MapGetMapPublishStatus();
        _ = queries.MapGetContextProposals();
        _ = queries.MapGetContextReview();
        _ = queries.MapGetContextReviewHistory();
        _ = queries.MapGetContextSources();
        _ = queries.MapListContextNeighbors();
        _ = queries.MapQueryContext();
        _ = queries.MapShowContextNode();
        return queries;
    }

    private static RouteGroupBuilder MapCommands(RouteGroupBuilder commands)
    {
        // ---- commands: one line per slice, sorted ----
        _ = commands.MapApproveProfile();
        _ = commands.MapCancelJob().MapRunWorkflow().MapCancelWorkflowRun().MapArmWorkflowTimer().MapRerunWorkflowRun().MapMarkWorkflowRunSeen().MapClearNotices().MapWorkflowWrites().MapAgentNodeControl().MapAnswerQuestion().MapResumeWorkflow().MapReopenTriage();
        _ = commands.MapResumeJob();
        _ = commands.MapCloseItem().MapProjectWrites().MapConnectionWrites().MapMemoryWrites().MapResourceWrites().MapWorktreeWrites().MapToolkitWrites().MapWorkshopWrites().MapWorkshopRunWrites().MapProposalWrites().MapChangeLinearIssue().MapLinearTriageWrites().MapTodoWrites().MapBoardWrites().MapFixProofWrites().MapBoardDefinitionWrites().MapCardMateWrites().MapMergeWrites().MapFocusRexSession().MapMintGatewayToken().MapMateWrites().MapSessionChatWrites().MapBindAgent().MapHomeWrites().MapWakeWrites().MapInstructionsWrite();
        _ = commands.MapEndLearnMode().MapAllowDenial().MapReviveSession();
        _ = commands.MapMissionWrites();
        _ = commands.MapOpenItem();
        _ = commands.MapPauseService();
        _ = commands.MapSetReviewLogin().MapReadPullRequests().MapSendReviewFix().MapPostReviewFinding().MapRunReviewAction().MapRecordReviewReceipt().MapAttachArtifact().MapKeepAttachment().MapLinearConnectionWrites();
        _ = commands.MapResumeService();
        _ = commands.MapRunService();
        _ = commands.MapSessionStarts();
        _ = commands.MapContextJobs();
        _ = commands.MapLaunchTargetJob();
        _ = commands.MapCreateItem().MapHandoff();
        _ = commands.MapDecide();
        _ = commands.MapFileRequest();
        _ = commands.MapRebuildViews();
        _ = commands.MapImportContextMap();
        _ = commands.MapPromoteContextMap().MapCheckContextMapStructure().MapPurgeIndexSource();
        _ = commands.MapProposeContextMap();
        _ = commands.MapReviewContextMap();
        _ = commands.MapStopProcess();
        _ = commands.MapFirstRunWrites();
        _ = commands.MapNotificationWrites();
        _ = commands.MapAddRepo();
        _ = commands.MapRegisterMcp();
        _ = commands.MapOnboardRepo();
        _ = commands.MapIssueAppChallenge();
        _ = commands.MapIssueChallenge();
        _ = commands.MapCompleteStep().MapLinearCommentCreate().MapLinearProjectWrites();
        _ = commands.MapSessionHeartbeat();
        _ = commands.MapSessionExit().MapRecordLimitHit().MapSandboxGhRead();   // the wrap's calls and read-only sandbox gh proxy, proven by the launch secret
        return commands;
    }
}
