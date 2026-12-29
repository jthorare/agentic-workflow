using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Aw.Kernel.Events;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Catalog;

/// <summary>
/// Once every verb is open to agent sessions (PR 2 of the agent-first spec), the ledger's actor is the only record of who did a write. This runs every
/// API golden scenario (their real bodies and seeding) as a session Sindri launched and records the method and path of each request it really sent.
/// A sent request is matched to a catalog write route by method and route template (a '{x}' segment matches any one segment; the template with the
/// most literal segments wins). Every event the calls appended must carry 'session:launch:&lt;launch id&gt;', never the human's, the host's default
/// 'host:sindri' or an unlabelled 'session:...'; and a catalog write counts as covered only when some scenario sent that method and template and
/// appended an event by the launch. A write that records no event, or records the wrong actor, fails here.
/// </summary>
public sealed class WriteAttributionTests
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
        ["POST /sindri/workflow/challenges/app"] = "refuses every text (IssueAppChallengeService.cs:17, no ports) and its endpoint appends nothing: writes no event",
        ["POST /sindri/needs-you/notices/clear"] = "no golden scenario makes it append an event as a launched session; ClearNoticesServiceTests covers the owner's workflow.notes.cleared, one per run",
        ["POST /sindri/workflow-runs/{run}/seen"] = "no golden scenario makes it append an event as a launched session; MarkWorkflowRunSeenServiceTests covers the owner's workflow.notes.cleared (#5368)",
        ["POST /sindri/proposals/{id}/reject"] = "sets proposal.state and writes no ledger event (#4400)",
        ["POST /sindri/proposals/{id}/release"] = "sets proposal.state, released_by and released_at, writing no ledger event",
        ["POST /sindri/workflows/{slug}/test"] = "a Workflows page P0 stub (#3191): refuses SND-GRAPH-119 and writes no event until the test phase builds it",
        ["POST /sindri/workflows/{slug}/pins"] = "a Workflows page P0 stub (#3191): refuses SND-GRAPH-119 and writes no event until the pins phase builds it",
        ["POST /sindri/missions/{id}/approve"] = "a contract stub (W26): refuses SND-MISSION-020 and writes no event until the mission card builds it",
        ["PUT /sindri/missions/{id}/merge"] = "a contract stub (W26): refuses SND-MISSION-020 and writes no event until the mission card builds it",
        ["POST /sindri/missions/{id}/pause"] = "a contract stub (W26): refuses SND-MISSION-020 and writes no event until the mission card builds it",
        ["POST /sindri/missions/{id}/resume"] = "a contract stub (W26): refuses SND-MISSION-020 and writes no event until the mission card builds it",
        ["POST /sindri/missions/{id}/cancel"] = "a contract stub (W26): refuses SND-MISSION-020 and writes no event until the mission card builds it",
        ["POST /sindri/missions/{id}/retry"] = "a contract stub (W26): refuses SND-MISSION-020 and writes no event until the mission card builds it",
        ["POST /sindri/boards/{board}/merge-permission"] = "a contract stub (work seam B): refuses SND-BOARD-012 and writes no event until W11 builds it",
        ["POST /sindri/board-cards/merge-permission"] = "a contract stub (work seam B): refuses SND-BOARD-012 and writes no event until W11 builds it",
        ["POST /sindri/instructions"] = "writes a file under Sindri's home for the owner only and refuses every agent session (SetStandingInstructionsService.cs): writes no ledger event",
        ["POST /sindri/board-cards/merge"] = "refused for every agent (MergeCardServiceTests); the owner's merge is on GitHub, and only the command.handled audit row names the caller",
        ["POST /sindri/board-cards/answer"] = "a contract stub (work W9): refuses SND-BOARD-012 and writes no event until W9 builds it",
        ["POST /sindri/boards/{board}/definition"] = "a contract stub (work seam C): refuses SND-BOARD-012 and writes no event until W3 builds it",
        ["POST /sindri/workflows/validate"] = "checks a stored spec and returns its findings (ValidateWorkflowService): stores nothing and writes no event",
        ["POST /sindri/notifications"] = "edits the live profile file (notifications.banners) through the profile key writer, like /setup/skip: writes no ledger event",
        ["POST /sindri/agents/wake"] = "issue 6030, contract only: the service refuses with SND-WAKE-099 and writes nothing; the engine PR takes this row out",
        ["POST /sindri/agents/wake/cancel"] = "issue 6030, contract only: the service refuses with SND-WAKE-099 and writes nothing; the engine PR takes this row out",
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
        ["POST /sindri/workshop/approve"] = "the owner's alone; the kept approval names who said yes (WorkshopApproval.By) and no ledger event is written (ApproveWorkshopService.cs)",
        ["POST /sindri/toolkits/{name}/start"] = AuditOnlyReason,
        ["POST /sindri/toolkits/{name}/stop"] = AuditOnlyReason,
        ["POST /sindri/toolkits/{name}/pause"] = AuditOnlyReason,
        ["POST /sindri/toolkits/{name}/resume"] = AuditOnlyReason,
        ["POST /sindri/reviews/{owner}/{repo}/{number}/action"] = "a person's or an agent session's (#5765), and the route writes no ledger event",
        ["POST /sindri/reviews/{owner}/{repo}/{number}/comment"] = "the owner's press only, a session is refused; only the command.handled audit row names the caller",
        ["POST /sindri/reviews/repos"] = AuditOnlyReason,   // adds a repo to the profile file
        ["POST /sindri/rex/focus"] = "a person's or an agent session's (#5765, OwnerCaller): the click appends 'rex.focus.attempted' as the caller; the owner's is proven by FocusRexSessionSecurityTests",
        ["POST /sindri/boards/{board}/wall"] = "a person's or an agent session's (#5765, OwnerCaller): the sync appends 'rex.wall.synced' as the caller; the owner's is proven by DirectHorizontalRexWallSyncTests",
        ["POST /sindri/boards/{board}/wall/restore"] = "a person's or an agent session's (#5765, OwnerCaller): the restore appends 'rex.wall.synced' (code restored) as the caller; the owner's is proven by RestoreRexWallServiceTests",
        ["POST /sindri/handoff"] = "the golden scenarios send it as the human; a launched session's handoff is proven by HandoffEndpointTests.A_launched_session_hands_off_without_the_human_token_and_keeps_its_actor (item.handoff's actor is session:launch:<id>)",
        ["POST /sindri/boards/{board}/assignee"] = "a launched session's opt-in is proven by BoardAssigneeSyncTests.A_launched_sessions_opt_in_is_recorded_under_that_session (board.assignee.set actor is session:launch:<id>)",
        ["POST /sindri/board-cards"] = "a launched session's card upsert is proven by BoardCardAttributionTests.A_launched_session_writes_every_board_card_route_and_keeps_its_actor (board.card.added actor is session:launch:<id>)",
        ["POST /sindri/board-cards/many"] = "a launched session's call that adds several cards is proven by BoardCardAttributionTests.A_launched_session_writes_every_board_card_route_and_keeps_its_actor (board.card.added actor is session:launch:<id>)",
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
        ["POST /sindri/boards/{board}/layout"] = "a launched session's board icon write is proven by BoardIconTests.Http_sets_a_board_icon_fenced_for_a_session_and_keeps_its_actor (board.layout.updated actor is session:launch:<id>)",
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

    [Fact, Trait("Lane", "integration")]
    public async Task The_skip_tables_name_only_catalog_write_routes()
    {
        var catalog = (await CatalogWriteTemplates(TestContext.Current.CancellationToken)).Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        var report = StaticProblems(catalog);
        Assert.True(report.Count == 0, string.Join("\n\n", report));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_shards_partition_the_sweep_rows_exactly_once()
    {
        var all = SweepRows();
        var union = Enumerable.Range(0, Shards).SelectMany(s => ApiGoldenRows.Slice(all, s, Shards)).ToList();

        Assert.NotEmpty(all);
        Assert.Equal(all.Count, union.Count);
        Assert.Equal(all.Order(), union.Order());
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_shard_has_its_class()
    {
        var shards = typeof(WriteAttributionTests).Assembly.GetTypes().Select(static t => t.Name).Where(static n => n.StartsWith("WriteAttributionShard", StringComparison.Ordinal)).Order(StringComparer.Ordinal);

        Assert.Equal(Enumerable.Range(0, Shards).Select(static i => string.Create(CultureInfo.InvariantCulture, $"WriteAttributionShard{i}Tests")).Order(StringComparer.Ordinal), shards);   // why: a shard with no class would skip its rows silently
    }

    [Fact, Trait("Lane", "unit")]
    public void A_route_whose_only_event_by_the_launch_is_its_audit_row_stays_uncovered()
    {
        var sweep = new Sweep([new Template("POST", "/sindri/things/{id}"), new Template("POST", "/sindri/other")]);
        List<Callers.CallerRequests.SentRequest> sent = [new("POST", "/sindri/things/a", Task.FromResult(0L)), new("POST", "/sindri/other", Task.FromResult(2L))];
        List<LedgerEvent> events = [Event(1, EventTypes.CommandHandled), Event(2, "item.created"), Event(3, EventTypes.CommandHandled), Event(4, "item.created")];

        Cover(sweep, ("things", "refused"), sent, [0L, 1L], events);

        Assert.False(sweep.Covered.ContainsKey("POST /sindri/things/{id}"), "an audit row alone covered the route");
        Assert.Equal("things/refused (item.created)", sweep.Covered["POST /sindri/other"]);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_uncovered_route_says_what_each_scenario_got_back()
    {
        var sweep = new Sweep([new Template("POST", "/sindri/things/{id}"), new Template("POST", "/sindri/other")]);
        Callers.CallerRequests.SentRequest busy = new("POST", "/sindri/things/a", Task.FromResult(0L)) { Status = HttpStatusCode.ServiceUnavailable };

        Cover(sweep, ("things", "busy"), [busy], [0L], []);

        Assert.Equal("POST /sindri/things/{id}: things/busy answered 503", Uncovered(sweep, "POST /sindri/things/{id}"));
        Assert.Equal("POST /sindri/other: no scenario sent it", Uncovered(sweep, "POST /sindri/other"));
    }

    private static string Uncovered(Sweep sweep, string key) => key + ": " + (
        sweep.Answers.TryGetValue(key, out var got) ? string.Join(", ", Sorted(got))
        : sweep.Sent.ContainsKey(key) ? "sent only by scenarios that threw"
        : "no scenario sent it");

    private static LedgerEvent Event(long sequence, string type)
    {
        var envelope = new EventEnvelope<string>(
            Id: Guid.Empty, Type: type, SchemaVersion: 1, OccurredAt: DateTimeOffset.UnixEpoch, Actor: "session:launch:" + Launch, Tenant: "local", Ring: 0,
            CorrelationId: Guid.Empty, CausationId: null, TraceId: null, Payload: "{}");
        return new LedgerEvent(sequence, Epoch: 1, envelope, IdempotencyKey: type + ":" + sequence.ToString(CultureInfo.InvariantCulture), Item: null);
    }

    private static List<string> OwnProblems(ShardProblems own) => Sections(
    [
        ("these scenarios threw as a launched session:", Sorted(own.Broken)),
        ($"these events were written during a launched session's calls without 'session:launch:{Launch}' as actor:", Sorted(own.Strays)),
    ]);

    /// <summary>What the catalog and the skip tables decide alone, with no scenario run.</summary>
    private static List<string> StaticProblems(HashSet<string> catalog) => Sections(
    [
        ("these _notSwept and _otherProof keys name no catalog write route (misspelt, or the route is gone):",
            Sorted(_notSwept.Keys.Concat(_otherProof.Keys).Where(k => !catalog.Contains(k)))),
        ("_noGolden guard: these entries are not a catalog write; delete the entry:",
            Sorted(_noGolden.Keys.Where(k => !catalog.Contains(k)))),
        ("_onlyRefusals guard: these entries are not a catalog write:",
            Sorted(_onlyRefusals.Keys.Where(k => !catalog.Contains(k)))),
        ("these _noGolden and _onlyRefusals entries do not name #2434:",
            Sorted(_noGolden.Concat(_onlyRefusals).Where(e => !e.Value.Contains("#2434", StringComparison.Ordinal)).Select(e => e.Key))),
    ]);

    /// <summary>What needs the result of every scenario: which routes some scenario sent, and which it covered.</summary>
    private static List<string> CoverageProblems(Sweep sweep, HashSet<string> catalog) => Sections(
    [
        ("UNCOVERED: these catalog write routes appended no event by the launched session in any scenario that sent them (no event, no scenario, or another actor; a route that writes no event goes in _notSwept with its reason, one no golden sends goes in _noGolden with #2434). Only a run of all shards checks this, so repeat it with --filter-class '*WriteAttribution*': one shard alone always passes it:",
            [.. Sorted(catalog.Where(k => !_notSwept.ContainsKey(k) && !_noGolden.ContainsKey(k) && !_otherProof.ContainsKey(k) && !_onlyRefusals.ContainsKey(k) && !sweep.Covered.ContainsKey(k))).Select(k => Uncovered(sweep, k))]),
        ("_noGolden guard: a scenario now sends these entries; move them into the sweep (delete the entry):",
            Sorted(_noGolden.Keys.Where(sweep.Sent.ContainsKey))),
        ("_onlyRefusals guard: no scenario sends these entries, or a scenario now covers them; move them into the sweep or _noGolden:",
            Sorted(_onlyRefusals.Keys.Where(catalog.Contains).Select(k => (k, Why: OnlyRefusalBroken(k, catalog, sweep))).Where(e => e.Why is not null).Select(e => $"{e.k}: {e.Why}"))),
    ]);

    private static List<string> Sections(List<(string Heading, List<string> Items)> sections) =>
        [.. sections.Where(s => s.Items.Count > 0).Select(s => s.Heading + "\n" + string.Join('\n', s.Items))];

    private static string? OnlyRefusalBroken(string key, HashSet<string> catalog, Sweep sweep) =>
        !catalog.Contains(key) ? "not a catalog write"
        : !sweep.Sent.ContainsKey(key) ? "no scenario sent it as the launch"
        : sweep.Covered.TryGetValue(key, out var by) ? "covered by " + by
        : null;

    private static List<string> Sorted(IEnumerable<string> items) => [.. items.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static async Task RunAsLaunchedSession((string Slug, string Scenario) row, Sweep sweep, ShardProblems own, CancellationToken token)
    {
        await using var host = await ApiScenarios.Start(row.Slug, row.Scenario, token);
        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");
        var before = (await ledger.ReadAfter(0, 100_000, token)).Value.Count;
        Exception? failure = null;
        IReadOnlyCollection<Callers.CallerRequests.SentRequest> sent;
        using (Callers.CallerRequests.AsLaunchedSession(Launch, async () => (await ledger.Head(token)).Value, out sent))   // the scenario's own call, with the seeding it does through Human(), as the launched session
        {
            try
            {
                _ = await ApiScenarios.Body(host, row.Slug, row.Scenario, token);
            }
            catch (Exception e) when (e is not OperationCanceledException)   // why: one run lists every broken case, not just the first
            {
                failure = e;
            }
        }

        var keys = sent.Select(s => MatchTemplate(sweep.Templates, s.Method, s.Path)).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        keys.ForEach(k => sweep.Sent[k] = true);
        if (failure is not null)
        {
            own.Broken.Add($"{row.Slug}/{row.Scenario}: {failure.GetType().Name}: {failure.Message.ReplaceLineEndings(" ")}");
            return;
        }

        var marks = await Task.WhenAll(sent.Select(r => r.HeadBefore));
        var events = (await ledger.ReadAfter(0, 100_000, token)).Value.Skip(before).ToList();
        Cover(sweep, row, [.. sent], marks, events);

        // why: setup the human does before the session's first call (a typed-confirmation import) is not the session's; from that call on, every event must be the launch's
        var from = marks.Length == 0 ? long.MaxValue : marks[0];
        foreach (var envelope in events.Where(e => e.Sequence > from).Select(e => e.Envelope).Where(e => IsWrongActor(e.Actor)))
        {
            own.Strays.Add($"{row.Slug}/{row.Scenario}: {envelope.Type} by {envelope.Actor}");
        }
    }

    /// <summary>Each request sent as the launch covers its route when an event by the launch lands between its mark and the next request's, so no request's write can cover another's.</summary>
    // why: a write that lands after its own response (a job's later events) falls into the next request's window; harmless while every seeding job is
    // followed by a GET (FetchAfterBuild), which matches no write template; a seeding job followed by an own WRITE call is the gap noted on #2434
    private static void Cover(Sweep sweep, (string Slug, string Scenario) row, List<Callers.CallerRequests.SentRequest> sent, long[] marks, List<LedgerEvent> events)
    {
        for (var i = 0; i < sent.Count; i++)
        {
            var (start, end) = (marks[i], i + 1 < marks.Length ? marks[i + 1] : long.MaxValue);
            if (MatchTemplate(sweep.Templates, sent[i].Method, sent[i].Path) is not { } key)
            {
                continue;
            }

            var status = sent[i].Status is { } code ? ((int)code).ToString(CultureInfo.InvariantCulture) : "(status not read)";
            sweep.Answers.GetOrAdd(key, static _ => []).Add($"{row.Slug}/{row.Scenario} answered {status}");
            if (events.Find(e => e.Sequence > start && e.Sequence <= end && IsByLaunch(e.Envelope.Actor) && !IsAuditRow(e)) is { } by)
            {
                sweep.Covered[key] = $"{row.Slug}/{row.Scenario} ({by.Envelope.Type})";
            }
        }
    }

    // why: every attempt, a refused one too, appends its 'command.handled' audit row with the caller's actor (AuditTrail.Record), so that row proves
    // nothing about the route's own write; strays still count it, so an audit row by the wrong actor fails
    private static bool IsAuditRow(LedgerEvent e) => string.Equals(e.Envelope.Type, EventTypes.CommandHandled, StringComparison.Ordinal);

    /// <summary>The catalog template a sent request belongs to: same method, same segment count, every literal segment equal; the most literal segments win.</summary>
    private static string? MatchTemplate(IReadOnlyList<Template> templates, string method, string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return templates
            .Where(t => string.Equals(t.Method, method, StringComparison.Ordinal) && t.Matches(segments))
            .OrderByDescending(static t => t.Literals)
            .Select(static t => t.Key)
            .FirstOrDefault();
    }

    private static async Task<List<Template>> CatalogWriteTemplates(CancellationToken ct)
    {
        await using var host = await GoldenHost.Start(temporary: true, ct);
        return [.. host.App.Services.GetRequiredService<ICommandCatalog>().Rows
            .Where(IsWrite)
            .Select(static row => new Template(row.Method!, row.Route!))
            .DistinctBy(static t => t.Key, StringComparer.Ordinal)];
    }

    private static bool IsWrite(CommandRow row) =>
        (string.Equals(row.Method, "POST", StringComparison.Ordinal) || string.Equals(row.Method, "PUT", StringComparison.Ordinal) || string.Equals(row.Method, "DELETE", StringComparison.Ordinal) || string.Equals(row.Method, "PATCH", StringComparison.Ordinal))
        && row.Route is { Length: > 1 }
        && row.Class is not (ActionClass.Local or ActionClass.StepReport);

    private sealed record Template(string Method, string Route)
    {
        private readonly string[] _segments = Route.Split('/', StringSplitOptions.RemoveEmptyEntries);

        public string Key => Method + " " + Route;

        public int Literals => _segments.Count(static s => !IsParameter(s));

        public bool Matches(string[] sent) =>
            sent.Length == _segments.Length && _segments.Zip(sent).All(static p => IsParameter(p.First) || string.Equals(p.First, p.Second, StringComparison.Ordinal));

        private static bool IsParameter(string segment) => segment.StartsWith('{') && segment.EndsWith('}');
    }

    private sealed class Sweep(IReadOnlyList<Template> templates)
    {
        public IReadOnlyList<Template> Templates { get; } = templates;

        /// <summary>Catalog write keys some scenario sent, whether or not the call appended an event.</summary>
        public ConcurrentDictionary<string, bool> Sent { get; } = new(StringComparer.Ordinal);

        /// <summary>Catalog write keys sent by a scenario whose calls appended an event by the launch; the value names one such scenario and the event type.</summary>
        public ConcurrentDictionary<string, string> Covered { get; } = new(StringComparer.Ordinal);

        /// <summary>What each scenario that sent a route got back.</summary>
        public ConcurrentDictionary<string, ConcurrentBag<string>> Answers { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>What one shard's own rows did wrong; each shard asserts its own, never another's.</summary>
    private sealed class ShardProblems
    {
        public ConcurrentBag<string> Strays { get; } = [];

        public ConcurrentBag<string> Broken { get; } = [];
    }

    /// <summary>
    /// Scenarios about the human's own credentials or an app origin: a launched session has no such reading. Also the 'session wrap' routes: the
    /// caller there is the wrapper of the route's own launch, proven by that launch's secret (X-Sindri-Launch-Secret), never another launched session.
    /// </summary>
    private static bool IsNotASessionCall((string Slug, string Scenario) row) =>
        string.Equals(row.Slug, "sessions-id-heartbeat", StringComparison.Ordinal)
        || string.Equals(row.Slug, "sessions-id-exit", StringComparison.Ordinal)
        || row.Scenario.StartsWith("human-", StringComparison.Ordinal)
        || row.Scenario.StartsWith("prover-", StringComparison.Ordinal)
        || row.Scenario.StartsWith("unknown-caller", StringComparison.Ordinal)
        || row.Scenario.StartsWith("refused-origin", StringComparison.Ordinal);

    private static bool IsByLaunch(string actor) => string.Equals(actor, "session:launch:" + Launch, StringComparison.Ordinal);

    /// <summary>A launched session's call must not leave the human's actor, the scope's default host actor, or a session actor without the launch.</summary>
    private static bool IsWrongActor(string actor) =>
        !IsByLaunch(actor)
        && (actor.StartsWith("human:", StringComparison.Ordinal) || actor.StartsWith("session:", StringComparison.Ordinal) || string.Equals(actor, "host:sindri", StringComparison.Ordinal));
}
