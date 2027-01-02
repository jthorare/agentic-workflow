using Aw.Sindri.Tests.ApiGoldens;

namespace Aw.Sindri.Tests.Catalog;

/// <summary>
/// Once every verb is open to agent sessions (PR 2 of the agent-first spec), the ledger's actor is the only record of who did a write. This runs every
/// API golden scenario (their real bodies and seeding) as a session Sindri launched and records the method and path of each request it really sent.
/// A sent request is matched to a catalog write route by method and route template (a '{x}' segment matches any one segment; the template with the
/// most literal segments wins). Every event the calls appended must carry 'session:launch:&lt;launch id&gt;', never the human's, the host's default
/// 'host:sindri' or an unlabelled 'session:...'; and a catalog write counts as covered only when some scenario sent that method and template and
/// appended an event by the launch. A write that records no event, or records the wrong actor, fails here.
/// </summary>
public sealed partial class WriteAttributionTests
{
    private const string Launch = "LCH-0000000000000000000000000000ff01";

    // Write routes ("METHOD /route/template") this check skips, each with the reason: it writes no ledger event, or no golden scenario makes it write one as a launched session.
    private static readonly Dictionary<string, string> _notSwept = new(StringComparer.Ordinal)
    {
        ["POST /sindri/worktrees/sweep"] = "no attribution fixture has a merged tree to sweep (git deletes, D13): a session's sweep drops only the trees it made (WorktreeSweepKeepsTests), and 'worktree.released' takes the caller as on a remove",
        ["POST /sindri/triage/{key}/reopen"] = "no golden scenario makes it append an event as a launched session; TriageReopenAndMetaBridgeTests covers the owner's reopen",
        ["POST /sindri/stop"] = "stops the host, so the ledger can't be read after it; its actor is covered by the stop tests",
        ["POST /sindri/sessions"] = "no golden scenario makes it append an event as a launched session; StartSessionTests covers the person's agent.op",
        ["DELETE /sindri/sessions/{actId}/worktree"] = "no golden scenario makes it append an event as a launched session; RemoveSessionWorktreeTests covers the person's agent.op",
        ["POST /sindri/linear/connection"] = "no golden scenario makes it append an event as a launched session",
        ["DELETE /sindri/linear/connection/write"] = "no golden scenario makes it append an event as a launched session",
        ["POST /sindri/linear/triage/{key}/act"] = "no golden scenario makes it append an event as a launched session; LinearTriageEndpointsTests and LinearTriageServiceTests cover the action",
        ["POST /sindri/linear/triage/on-call"] = "no golden scenario makes it append an event as a launched session: it edits boards.triage.enabled in the live profile (LinearTriageServiceTests)",
        ["POST /sindri/linear/projects/{project}/change"] = "no golden scenario makes it append an event as a launched session; LinearProjectWritesTests covers the owner's edit",
        ["POST /sindri/linear/projects/{project}/updates"] = "no golden scenario makes it append an event as a launched session; LinearProjectWritesTests covers the owner's status update",
        ["POST /sindri/sessions/{provider}/{id}/model-pick"] = "the owner's only, and the pick is a file, not an event (PickSessionModelTests)",
        ["DELETE /sindri/sessions/{provider}/{id}/model-pick"] = "the owner's only, and the pick is a file, not an event (PickSessionModelTests)",
        ["POST /sindri/remote/on"] = "only the command.handled audit row names the caller (RemoteSessionTests proves a session's)",
        ["POST /sindri/remote/off"] = "only the command.handled audit row names the caller (RemoteSessionTests proves a session's)",
        ["POST /sindri/remote/pair-codes"] = "only the command.handled audit row names the caller (RemoteSessionTests proves a session's)",
        ["POST /sindri/remote/devices/{id}/revoke"] = "only the command.handled audit row names the caller (RemoteSessionTests proves a session's)",
        ["POST /app/pair"] = "a paired device's, on the remote port only: on Sindri's own port it is refused for every caller (RemotePortIsolationAndAuthTests); on the remote port its only event is the command.handled row with the actor remote:pairing (RemotePairingExchangeTests)",
        ["POST /app/ticket"] = "a paired device's, on the remote port only: on Sindri's own port it is refused for every caller (RegisterBeforeRecheckRevokeTests), and it writes no ledger event",
        ["PUT /app/push"] = "a paired device's, for itself only: on Sindri's own port it is refused for every caller, and its only event is the command.handled row (RemotePushAddressTests)",
        ["DELETE /app/push"] = "a paired device's, for itself only: on Sindri's own port it is refused for every caller, and its only event is the command.handled row (RemotePushAddressTests)",
        ["POST /sindri/views/rebuild"] = "replays the ledger into views.db: it appends no event",
        ["POST /sindri/todos/note/check"] = "a dry check: writes nothing to the vault, the profile or the ledger (CheckTodoNoteService.cs:16)",
        ["POST /sindri/todos/note/set"] = "edits the live profile file through TodoNoteProfileEdit (SetTodoNoteService.cs:9): writes no ledger event",
        ["POST /sindri/todos/note/stop"] = "edits the live profile file through TodoNoteProfileEdit (StopTodoNoteService.cs:9): writes no ledger event",
        ["POST /sindri/linear/connection/teams"] = "reads the key's Linear teams (ListLinearTeamsService): stores nothing and writes no event",
        ["POST /sindri/needs-you/notices/clear"] = "no golden scenario makes it append an event as a launched session; ClearNoticesServiceTests covers the owner's workflow.notes.cleared, one per run",
        ["POST /sindri/workflow-runs/{run}/seen"] = "no golden scenario makes it append an event as a launched session; MarkWorkflowRunSeenServiceTests covers the owner's workflow.notes.cleared (#5368)",
        ["POST /sindri/proposals/{id}/reject"] = "sets proposal.state and writes no ledger event (#4400)",
        ["POST /sindri/proposals/{id}/release"] = "sets proposal.state, released_by and released_at, writing no ledger event",
        ["POST /sindri/workflows/{slug}/test"] = "a Workflows page P0 stub (#3191): refuses SND-GRAPH-119 and writes no event until the test phase builds it",
        ["POST /sindri/workflows/{slug}/pins"] = "a Workflows page P0 stub (#3191): refuses SND-GRAPH-119 and writes no event until the pins phase builds it",
        ["POST /sindri/boards/{board}/merge-permission"] = "a contract stub (work seam B): refuses SND-BOARD-012 and writes no event until W11 builds it",
        ["POST /sindri/board-cards/merge-permission"] = "a contract stub (work seam B): refuses SND-BOARD-012 and writes no event until W11 builds it",
        ["POST /sindri/instructions"] = "writes a file under Sindri's home for the owner only and refuses every agent session (SetStandingInstructionsService.cs): writes no ledger event",
        ["POST /sindri/board-cards/proof-check"] = "keeps the check in a file under Sindri's home with the caller's name in it (FreezeProofCheckService): writes no ledger event",
        ["POST /sindri/board-cards/prove"] = "starts the job ProveFix and writes its proof to a file under Sindri's home (ProveFixService): its only events are the job's own",
        ["POST /sindri/board-cards/proof-run"] = "refused for every agent (DeterministicProofRunnerTests); it starts the job RunBoardProof",
        ["POST /sindri/board-cards/proof-ingest"] = "refused for every agent (DeterministicProofRunnerTests); the recorded proof names the owner",
        ["POST /sindri/boards/{board}/proof-gate"] = "refused for every agent (EnableBoardProofGateTests); each of its steps is a command that names the owner itself",
        ["POST /sindri/board-cards/merge"] = "refused for every agent (MergeCardServiceTests); the owner's merge is on GitHub, and only the command.handled audit row names the caller",
        ["POST /sindri/board-cards/answer"] = "a contract stub (work W9): refuses SND-BOARD-012 and writes no event until W9 builds it",
        ["POST /sindri/boards/{board}/definition"] = "a contract stub (work seam C): refuses SND-BOARD-012 and writes no event until W3 builds it",
        ["POST /sindri/workflows/validate"] = "checks a stored spec and returns its findings (ValidateWorkflowService): stores nothing and writes no event",
        ["POST /sindri/notifications"] = "edits the live profile file (notifications.banners) through the profile key writer, like /setup/skip: writes no ledger event",
        ["POST /sindri/agents/wake"] = "keeps the message in the card's queue and types it or starts the card's agent (WakeCardAgentService.cs); no golden scenario makes it append an event as a launched session",
        ["POST /sindri/agents/wake/cancel"] = "takes a waiting message back from the card's queue (CancelCardWakeService.cs); no golden scenario makes it append an event as a launched session",
        ["POST /sindri/setup/skip"] = "edits the live profile file (setup.skipAccounts, setup.skipFirstWorkflow) through the profile key writer, like todos/note/set: writes no ledger event",
        ["POST /sindri/restart"] = "it stops the host, so the ledger can't be read after it",
        ["POST /sindri/setup/accounts/{provider}"] = "no golden scenario makes it append an event as a launched session; ConnectAccountTests covers the owner's connect",
        ["DELETE /sindri/setup/accounts/{provider}"] = "no golden scenario makes it append an event as a launched session; DisconnectAccountTests covers the owner's disconnect",
        ["POST /sindri/messages/connect"] = "it writes the token to the secret store and the 'slack:messages' connection row, not the ledger; a stub until M1d (#3272)",
        ["POST /sindri/messages/conversations/{id}/read"] = "a local write (messages spec §8.2): it moves read pointers in messages.db and writes no ledger event; a stub until M1h (#3275)",
        ["POST /sindri/messages/conversations/{id}/unread"] = "a local write (messages spec §8.2): it moves read pointers in messages.db and writes no ledger event; a stub until M1h (#3275)",
        ["POST /sindri/messages/lists/unread/read"] = "a local write (messages spec §8.2): it moves read pointers in messages.db and writes no ledger event; a stub until M1h (#3275)",
        ["POST /sindri/messages/lists/unread/unread"] = "a local write (messages spec §8.2): it moves read pointers in messages.db and writes no ledger event; a stub until M1h (#3275)",
        ["POST /sindri/attachments"] = "writes a file under Sindri's home for the owner only and writes no ledger event (KeepAttachmentService.cs)",
        ["POST /sindri/artifacts/attach"] = "posts a forge comment and writes no ledger event (AttachArtifactService.cs)",
        ["POST /sindri/mate/restart"] = "starts or replaces the Centralized Mate session and forwarder (RestartMateService.cs): writes no ledger event",
        ["POST /sindri/mate/switch"] = "lets another agent go on as the Mate and refuses every agent session (SwitchMateService.cs): writes no ledger event",
        ["POST /sindri/mate/messages"] = "types the owner's message into the Mate's terminal and refuses every agent session (MessageMateService.cs): writes no ledger event of its own",
        ["POST /sindri/sessions/{provider}/{id}/messages"] = "types the owner's message into a session's terminal and refuses every agent session (MessageSessionService.cs): writes no ledger event of its own",
        ["POST /sindri/mate/asks"] = "keeps card-agent questions in MateAskGate and notifies the Mate terminal once (AskMateService.cs): writes no ledger event of its own",
        ["POST /sindri/mate/asks/{id}/answer"] = "records the Mate's or owner's answer in MateAskGate and refuses every agent session (AnswerMateAskService.cs): writes no ledger event of its own",
        ["POST /sindri/launches/{launchId}/revive"] = "only a person brings a lost agent back: ReviveSessionService refuses every agent session, so none appends an event",
    };

    // Write routes that do append events but whose caller is proven another way than a launched session's header; not swept here.
    private static readonly Dictionary<string, string> _otherProof = new(StringComparer.Ordinal)
    {
        ["POST /sindri/sessions/{launchId}/heartbeat"] = WrapReason,
        ["POST /sindri/sessions/{launchId}/exit"] = WrapReason,
        ["POST /sindri/connections"] = "the store row carries the caller (Connection.CreatedBy, AddConnectionService.cs:169); proven by AddConnectionServiceTests.A_launched_session_adding_a_connection_is_the_rows_creator",
        ["POST /sindri/memories"] = "the store row carries the caller (MemoryInfo.CreatedBy, CreateMemoryService.cs:30); proven by MemoryReadsAndCreateTests.A_launched_session_creating_a_memory_is_its_creator",
        ["POST /sindri/memories/{name}/facts"] = "the store row carries the caller (MemoryFact.WrittenBy, WriteMemoryFactService.cs); proven by WriteMemoryFactTests.A_launched_session_writing_a_fact_is_its_writer_whatever_the_request_says (#2460)",
        ["POST /sindri/resources/purge"] = AuditOnlyReason,
        ["POST /sindri/worktrees"] = "the tracked record carries the caller (ManagedWorktree.Owner, CreateWorktreeService); proven by CreateWorktreeTests.A_launched_session_owns_what_it_creates",
        ["DELETE /sindri/worktrees/{worktreeId}"] = AuditOnlyReason,
        ["DELETE /sindri/library/roots/{name}"] = "the owner's alone (SND-AUTH-002 to a session); edits the live profile file through the vault writer, writes no ledger event",
        ["POST /sindri/library/aw"] = "the owner's alone (SND-AUTH-002 to a session); edits the live profile file through the vault writer, writes no ledger event",
        ["POST /sindri/library/roots"] = "the owner's alone (SND-AUTH-002 to a session); edits the live profile file through the vault writer, writes no ledger event",
        ["POST /sindri/workshop/start"] = "the owner's alone; the run is in memory and its record is deleted when it ends, no ledger event (WorkshopRunner.cs)",
        ["POST /sindri/workshop/runs/{run}/stop"] = "the owner's alone; ends a run Sindri started, no ledger event (WorkshopRunner.cs)",
        ["POST /sindri/workshop/approve"] = "the owner's alone; the kept approval names who said yes (WorkshopApproval.By) and no ledger event is written (ApproveWorkshopService.cs)",
        ["POST /sindri/workshop/draft/write"] = "the owner's alone; it writes a new file in the checkout, which git records, and nothing runs before an approval (WriteWorkshopDraftService.cs)",
        ["POST /sindri/toolkits/{name}/start"] = AuditOnlyReason,
        ["POST /sindri/toolkits/{name}/stop"] = AuditOnlyReason,
        ["POST /sindri/toolkits/{name}/pause"] = AuditOnlyReason,
        ["POST /sindri/toolkits/{name}/resume"] = AuditOnlyReason,
        ["POST /sindri/reviews/{owner}/{repo}/{number}/action"] = "a person's or an agent session's (#5765), and the route writes no ledger event",
        ["POST /sindri/reviews/{owner}/{repo}/{number}/comment"] = "the owner's press only, a session is refused; only the command.handled audit row names the caller",
        ["POST /sindri/reviews/{owner}/{repo}/{number}/submit"] = "the owner's press in the app only (or paired device), a session is refused; review.submitted carries the caller's actor (SubmitPullReviewServiceTests)",
        ["POST /sindri/reviews/login"] = "only a person (owner or paired device) saves review.login, a session is refused; review.login-set carries the caller's actor (SetReviewLoginTests)",
        ["POST /sindri/reviews/repos"] = AuditOnlyReason,   // adds a repo to the profile file
        ["POST /sindri/rex/focus"] = "a person's or an agent session's (#5765, OwnerCaller): the click appends 'rex.focus.attempted' as the caller; the owner's is proven by FocusRexSessionSecurityTests",
        ["POST /sindri/boards/{board}/wall"] = "a person's or an agent session's (#5765, OwnerCaller): the sync appends 'rex.wall.synced' as the caller; the owner's is proven by DirectHorizontalRexWallSyncTests",
        ["POST /sindri/boards/{board}/wall/restore"] = "a person's or an agent session's (#5765, OwnerCaller): the restore appends 'rex.wall.synced' (code restored) as the caller; the owner's is proven by RestoreRexWallServiceTests",
        ["POST /sindri/handoff"] = "the golden scenarios send it as the human; a launched session's handoff is proven by HandoffEndpointTests.A_launched_session_hands_off_without_the_human_token_and_keeps_its_actor (item.handoff's actor is session:launch:<id>)",
        ["POST /sindri/boards/{board}/assignee"] = "a launched session's opt-in is proven by BoardAssigneeSyncTests.A_launched_sessions_opt_in_is_recorded_under_that_session (board.assignee.set actor is session:launch:<id>)",
        ["POST /sindri/board-cards"] = "a launched session's card upsert is proven by BoardCardAttributionTests.A_launched_session_writes_every_board_card_route_and_keeps_its_actor (board.card.added actor is session:launch:<id>)",
        ["POST /sindri/board-cards/finish-skill"] = "a launched session's report is proven by BoardCardAttributionTests.A_launched_session_reports_its_columns_skill_and_keeps_its_actor (board.column.reported actor is session:launch:<id>)",
        ["POST /sindri/board-cards/link"] = "a launched session's card link is proven by BoardCardAttributionTests.A_launched_session_writes_every_board_card_route_and_keeps_its_actor (board.card.linked actor is session:launch:<id>)",
        ["POST /sindri/board-cards/reopen"] = "a launched session's card reopen is proven by BoardCardAttributionTests.A_launched_session_writes_every_board_card_route_and_keeps_its_actor (board.card.reopened actor is session:launch:<id>)",
        ["POST /sindri/board-cards/archive"] = "the removal's actor is the caller: board.card.archive.set carries it in its envelope, shown in the card's history (ArchiveBoardCardTests)",
        ["POST /sindri/board-cards/details"] = "a launched session's card details save is proven by BoardCardAttributionTests.A_launched_session_writes_every_board_card_route_and_keeps_its_actor (board.card.details.set actor is session:launch:<id>)",
        ["POST /sindri/board-cards/hands-off"] = "a launched session's card hands-off is proven by BoardCardAttributionTests.A_launched_session_writes_every_board_card_route_and_keeps_its_actor (board.card.flags.set actor is session:launch:<id>)",
        ["POST /sindri/board-cards/move"] = "a launched session's card move is proven by BoardCardAttributionTests.A_launched_session_writes_every_board_card_route_and_keeps_its_actor (board.card.moved actor is session:launch:<id>)",
        ["POST /sindri/boards/{board}/sync-linear"] = "a launched session's Linear project sync is proven by BoardLinearProjectSyncTests.A_launched_session_syncs_a_linear_project_board_and_keeps_its_actor (board.card.added actor is session:launch:<id>)",
        ["POST /sindri/boards/{board}/bindings"] = "a launched session's binding save is proven by BoardCardAttributionTests.A_launched_session_writes_board_bindings_and_settings_and_keeps_its_actor (board.binding.saved actor is session:launch:<id>)",
        ["POST /sindri/boards/{board}/bindings/{binding}/state"] = "a launched session's binding state change is proven by BoardCardAttributionTests.A_launched_session_writes_board_bindings_and_settings_and_keeps_its_actor (board.binding.state.set actor is session:launch:<id>)",
        ["POST /sindri/boards/{board}/settings"] = "a launched session's board settings update is proven by BoardCardAttributionTests.A_launched_session_writes_board_bindings_and_settings_and_keeps_its_actor (board.settings.updated actor is session:launch:<id>)",
    };

    private const string AuditOnlyReason = "only the command.handled audit row carries the caller; the store keeps no actor";

    private const string WrapReason = "the caller is the wrapper of the route's own launch, proven by that launch's secret; actor follow-up #2430";

    // Write routes no API golden scenario sends yet; the follow-up is #2434. A route here that a scenario now sends must move into the sweep.
    private static readonly Dictionary<string, string> _noGolden = new(StringComparer.Ordinal)
    {
        ["POST /sindri/context/map/checks"] = NoGoldenReason,
        ["POST /sindri/workflow-runs/{run}/timers"] = NoGoldenReason,
        ["POST /sindri/missions"] = "#2434: no scenario sends it; the route ships with the mission events (Missions PR 3)",
        ["POST /sindri/reviews/receipts"] = NoGoldenReason,   // a launched reviewer's receipt (#5222) is a file under $AW_SINDRI_HOME/reviews/receipts, not a ledger event; CliReviewReceiptVerbsTests covers the verb
        ["POST /sindri/context/map/import"] = NoGoldenReason,
        ["POST /sindri/index/purge"] = NoGoldenReason,
        ["POST /sindri/sandbox/learn-off"] = NoGoldenReason,
        ["POST /sindri/sessions/{provider}/{id}/focus"] = NoGoldenReason,
        ["POST /sindri/launches/{launchId}/limit-hit"] = NoGoldenReason,
        ["POST /sindri/workflow/challenges"] = NoGoldenReason,
        ["POST /sindri/workflow/instances/{instanceId}/runs/{run}/complete"] = NoGoldenReason,
        ["POST /sindri/jobs/{jobId}/resume"] = NoGoldenReason,
        ["POST /sindri/todos/note/hold/restore"] = NoGoldenReason,
        ["POST /sindri/context/map/refresh"] = NoGoldenReason,
        ["POST /sindri/context/eval/backtest"] = NoGoldenReason,
        ["POST /sindri/context/sources/sync"] = NoGoldenReason,
        ["POST /sindri/index/sync"] = NoGoldenReason,
        ["POST /sindri/context/pages"] = NoGoldenReason,
        ["POST /sindri/context/pins"] = NoGoldenReason,
        ["POST /sindri/boards/{board}/archive"] = NoGoldenReason,
        ["POST /sindri/gateway/tokens"] = NoGoldenReason,
    };

    private const string NoGoldenReason = "no API golden scenario sends it yet (#2434)";

    // Write routes whose goldens are all refusals that write nothing; the succeeding scenario is #2434. An entry must be sent and must stay uncovered.
    private static readonly Dictionary<string, string> _onlyRefusals = new(StringComparer.Ordinal)
    {
        ["POST /sindri/workflows/{slug}/runs"] = "a run that starts needs the Temporal worker, which the golden host doesn't run; its goldens are refusals (#2434)",
        ["POST /sindri/workflow-runs/{run}/rerun"] = "a re-run that starts needs the Temporal worker, like a run; its goldens are refusals (bad id, unknown run, not ended, unknown step) and RerunWorkflowRunServiceTests pins the start; the succeeding scenario is #2434 (#3204)",
        ["POST /sindri/setup/mcp"] = "a job starter; its only golden is not-in-profile, a refusal; the job's mcp.registered needs a succeeding scenario (#2434)",
        ["POST /sindri/setup/repos/onboard"] = "a job starter; its only golden is not-approved, a refusal; the job's repo.onboarded needs a succeeding scenario (#2434)",
    };

    /// <summary>How many classes (WriteAttributionShardNTests) split the sweep, so no single test passes its lane's per-test cap (#2534: one test over all rows took 155 s on CI, 321 s on a loaded box).</summary>
    internal const int Shards = 20;

    private static readonly Lazy<Task<Sweep>> _sweep = new(async () => new Sweep(await CatalogWriteTemplates(CancellationToken.None)));

    private static int _finished;

    /// <summary>The scenarios this sweep runs as a launched session, in <see cref="ApiScenarios.All"/>'s order.</summary>
    internal static List<(string Slug, string Scenario)> SweepRows() => [.. ApiScenarios.All.Where(r => !IsNotASessionCall(r))];

    /// <summary>
    /// Runs shard <paramref name="shard"/> of <see cref="Shards"/> (the rows whose index is the shard modulo the shard count) and asserts that shard's own rows:
    /// no case threw, no event carries a wrong actor. The checks that read the catalog and the skip tables alone are
    /// <see cref="The_skip_tables_name_only_catalog_write_routes"/>. Only what needs every row's result (which routes some scenario sent or covered)
    /// still waits for the last shard to finish, through <see cref="_finished"/>: it can't be computed without running every host.
    /// </summary>
    internal static async Task RunShard(int shard)
    {
        var ct = TestContext.Current.CancellationToken;
        var sweep = await _sweep.Value;
        var rows = ApiGoldenRows.Slice(SweepRows(), shard, Shards);
        var own = new ShardProblems();
        try
        {
            // why: each case starts its own host with file watchers; two at a time per shard (inotify limit, 128 per user)
            await Parallel.ForEachAsync(rows, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct }, async (row, token) =>
                await RunAsLaunchedSession(row, sweep, own, token));
        }
        finally
        {
            _ = Interlocked.Increment(ref _finished);
        }

        Assert.True(rows.Count > 0, "the shard reached no scenario");
        var report = OwnProblems(own);
        Assert.True(report.Count == 0, string.Join("\n\n", report));
        if (Volatile.Read(ref _finished) == Shards)
        {
            var coverage = CoverageProblems(sweep, sweep.Templates.Select(t => t.Key).ToHashSet(StringComparer.Ordinal));
            Assert.True(coverage.Count == 0, string.Join("\n\n", coverage));
        }
    }
}
