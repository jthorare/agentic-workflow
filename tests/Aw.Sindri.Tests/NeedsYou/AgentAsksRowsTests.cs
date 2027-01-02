using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.GetNeedsYou;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Sessions;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.NeedsYou;

/// <summary>A card's agent that waits for an answer is a row of GET /sindri/needs-you (issue 6878), by the rule the desk banner uses; an idle one is not.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentAsksRowsTests
{
    private const string SeedType = "test.seed";
    private readonly ViewsHarness _views = new();
    private readonly InMemorySessionSnapshot _sessions = new();
    private readonly List<ObservedSession> _observed = [];
    private long _sequence = 100_000;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_asking_agent_is_a_row_with_the_cards_title_and_what_it_asks()
    {
        await Card("crd-1", "Print the delivery list");
        await Agent("ses_1", "crd-1", SessionState.Asking, s => s with { Reason = AskingReason.Approval, Tool = "Bash" });

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal(("agent-asks:crd-1", NeedsYouKind.AgentAsks, "Print the delivery list"), (row.Id.Value, row.Kind, row.Title));
        Assert.Equal("The agent waits for your approval to use Bash.", row.Reason);
        Assert.Equal(("card/brd-1/crd-1", "demo"), (row.Open.Route, row.Repo?.Value));
        Assert.Null(row.PrimaryAction);
        Assert.Empty(row.Actions);
    }

    [Fact]
    public async Task A_launch_whose_hook_could_not_read_its_pid_is_still_a_row()
    {
        const string launch = "LCH-00000000000000000000000000000001";
        const string chosen = "3970893f-1c2d-4e5f-8a9b-0c1d2e3f4a5b";
        await Card("crd-1", "Print the delivery list");
        await _views.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From(chosen), ProjectId: null, IssueKey: null, PrimaryPr: null, BoardCardId.From("crd-1")));
        var collector = new CollectorHarness();
        collector.Launches.Started(LaunchId.From(launch), chosen);
        var now = _views.Slice.Clock.GetUtcNow();
        _ = collector.Fake.With(SessionData.Proc(10, 1, "claude", argv0: "claude") with { StartedAt = now.AddMinutes(-5) }, SessionHostData.Env(("AW_SINDRI_LAUNCH", launch)));
        _ = collector.Fleet.With(SessionData.Hook(HookState.Asking, now, AskingReason.Approval, "AskUserQuestion") with { Session = SessionId.From(chosen), AgentPid = null, AgentStartTicks = null });
        _ = await collector.Pass();
        _observed.AddRange(collector.Snapshot.Current!.Sessions);

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal(("agent-asks:crd-1", "The agent asked you a question."), (row.Id.Value, row.Reason));
    }

    [Theory]
    [InlineData(AskingReason.Input, null, "The agent asked you a question.")]
    [InlineData(AskingReason.Approval, "AskUserQuestion", "The agent asked you a question.")]
    [InlineData(AskingReason.Approval, null, "The agent waits for your approval.")]
    [InlineData(AskingReason.Auth, null, "The agent needs a login.")]
    public async Task The_row_says_what_the_agent_waits_for(AskingReason reason, string? tool, string words)
    {
        await Card("crd-1", "Print the delivery list");
        await Agent("ses_1", "crd-1", SessionState.Asking, s => s with { Reason = reason, Tool = tool });

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal((words, "agent · " + words["The agent ".Length..^1]), (row.Reason, row.Label));
    }

    [Theory]
    [InlineData(BoardAutoMoveReasons.OutcomeStays, true)]
    [InlineData(BoardAutoMoveReasons.MovedByPerson, false)]
    public async Task A_card_that_no_outcome_moves_on_asks_the_person_and_no_session(string reason, bool asks)
    {
        await Card("crd-1", "Print the delivery list");
        await _views.Fold(EventTypes.BoardBindingSettled, new BoardBindingSettled(BoardCardId.From("crd-1"), Moved: false, reason, "In Review") { Detail = "review ended with blocked." });

        var rows = (await Query()).Rows;

        Assert.Equal(asks ? ["agent-asks:crd-1"] : [], rows.Select(static r => r.Id.Value), StringComparer.Ordinal);
        Assert.Equal(asks ? "card/brd-1/crd-1" : null, rows.SingleOrDefault()?.Open.Route);
        Assert.Empty((await Query(caller: A.Caller().Session().InRepo("demo").Build())).Rows);
    }

    [Fact]
    public async Task A_chain_stopped_card_keeps_its_one_folded_row_and_gains_no_second_live_row()
    {
        await Card("crd-1", "Print the delivery list");
        await _views.Fold(EventTypes.BoardBindingSettled, new BoardBindingSettled(BoardCardId.From("crd-1"), Moved: false, BoardAutoMoveReasons.ChainStopped, "In Review"));

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal(("card-stopped:crd-1", NeedsYouKind.CardStopped), (row.Id.Value, row.Kind));
    }

    [Fact]
    public async Task A_stopped_card_whose_agent_asks_has_one_row()
    {
        await Card("crd-1", "Print the delivery list");
        await _views.Fold(EventTypes.BoardBindingSettled, new BoardBindingSettled(BoardCardId.From("crd-1"), Moved: false, BoardAutoMoveReasons.OutcomeStays) { Detail = "review ended with blocked." });
        await Agent("ses_1", "crd-1", SessionState.Asking);

        Assert.StartsWith("The agent ", Assert.Single((await Query()).Rows).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_cards_that_ask_are_two_rows_newest_first()
    {
        await Card("crd-1", "Print the delivery list");
        await Card("crd-2", "Fix the date picker");
        await Agent("ses_1", "crd-1", SessionState.Asking);
        _views.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        await Agent("ses_2", "crd-2", SessionState.Asking);

        var rows = (await Query()).Rows;

        Assert.Equal(["agent-asks:crd-2", "agent-asks:crd-1"], rows.Select(static r => r.Id.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Two_asking_agents_on_one_card_are_one_row_that_says_so()
    {
        await Card("crd-1", "Print the delivery list");
        await Agent("ses_1", "crd-1", SessionState.Asking);
        var first = await Query();
        await Agent("ses_2", "crd-1", SessionState.Asking);

        var second = await Query(first.Tag);

        Assert.False(second.NotModified);
        Assert.Equal("The agent waits for your approval. 1 more agent on this card waits too.", Assert.Single(second.Rows).Reason);
    }

    [Theory]
    [InlineData(SessionState.Idle)]
    [InlineData(SessionState.Running)]
    [InlineData(SessionState.Unknown)]
    public async Task An_agent_that_does_not_ask_has_no_row(SessionState state)
    {
        await Card("crd-1", "Print the delivery list");
        await Agent("ses_1", "crd-1", state);

        Assert.Empty((await Query()).Rows);
    }

    [Theory]
    [InlineData(SessionState.Running)]   // answered in the terminal
    [InlineData(null)]                   // the agent ended
    public async Task The_row_goes_after_an_answer_and_after_the_end_and_the_tag_says_so(SessionState? after)
    {
        await Card("crd-1", "Print the delivery list");
        await Agent("ses_1", "crd-1", SessionState.Asking);
        var first = await Query();
        Assert.True((await Query(first.Tag)).NotModified);

        _observed.Clear();
        if (after is { } state)
        {
            await Agent("ses_1", "crd-1", state);
        }

        var second = await Query(first.Tag);

        Assert.False(second.NotModified);
        Assert.Empty(second.Rows);
    }

    [Fact]
    public async Task A_session_reads_the_asking_agents_of_its_own_repo_only()
    {
        await Card("crd-1", "Print the delivery list");
        await Card("crd-2", "Fix the date picker");
        await Agent("ses_1", "crd-1", SessionState.Asking);
        await Agent("ses_2", "crd-2", SessionState.Asking, s => s with { Repo = RepoName.From("other") });

        var mine = await Query(caller: A.Caller().Session().InRepo("demo").Build());
        var none = await Query(caller: A.Caller().Session().Build());

        Assert.Equal(["agent-asks:crd-1"], mine.Rows.Select(static r => r.Id.Value), StringComparer.Ordinal);
        Assert.Empty(none.Rows);
    }

    [Fact]
    public async Task The_waiting_line_of_the_same_agent_step_is_not_a_second_row()
    {
        var run = WorkflowRunId.From("nightly@3:12");
        var step = NodeId.From("build");
        await Card("crd-1", "Print the delivery list");
        await Line(NeedsYouRowIds.WorkflowWaiting(run, step));
        await Line(NeedsYouRowIds.WorkflowWaiting(run, NodeId.From("test")));
        await Line(NeedsYouRowIds.WorkflowNotify(run, step));
        await Agent("ses_1", "crd-1", SessionState.Asking, s => s with { LaunchId = NodeRunAddress.Of(run, step).Launch() });

        var ids = (await Query()).Rows.Select(static r => r.Id.Value).Order(StringComparer.Ordinal);

        Assert.Equal(["agent-asks:crd-1", "workflow-notify:nightly@3:12:build", "workflow-waiting:nightly@3:12:test"], ids, StringComparer.Ordinal);
    }

    // why: the served card row reads the same here, so only the hidden line says that the answer changed
    [Fact]
    public async Task The_tag_changes_when_the_asking_agent_no_longer_stands_for_the_waiting_line()
    {
        var run = WorkflowRunId.From("nightly@3:12");
        var step = NodeId.From("build");
        await Card("crd-1", "Print the delivery list");
        await Line(NeedsYouRowIds.WorkflowWaiting(run, step));
        await Agent("ses_1", "crd-1", SessionState.Asking, s => s with { LaunchId = NodeRunAddress.Of(run, step).Launch() });
        var first = await Query();

        _observed.Clear();
        await Agent("ses_1", "crd-1", SessionState.Asking, s => s with { LaunchId = NodeRunAddress.Of(run, NodeId.From("test")).Launch() });
        var second = await Query(first.Tag);

        Assert.False(second.NotModified);
        Assert.Equal(2, second.Rows.Count);
    }

    [Fact]
    public async Task A_question_and_an_asking_agent_of_one_card_stay_two_rows()
    {
        await Card("crd-1", "Print the delivery list");
        await Line(NeedsYouRowIds.WorkflowQuestion(WorkflowRunId.From("nightly@3:12"), NodeId.From("ask")));
        await Agent("ses_1", "crd-1", SessionState.Asking);

        Assert.Equal(2, (await Query()).Rows.Count);
    }

    private async Task Card(string card, string title)
    {
        var board = BoardId.From("brd-1");
        if (string.Equals(card, "crd-1", StringComparison.Ordinal))
        {
            await _views.Fold(EventTypes.BoardCreated, new BoardCreated(board, "Atlas", ["To Do", "Done"], Repo: null));
        }

        await _views.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From(card), board, "To Do", title, IssueKey: null, PrimaryPr: null));
    }

    private async Task Agent(string session, string card, SessionState state, Func<ObservedSession, ObservedSession>? with = null)
    {
        await _views.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From(session), ProjectId: null, IssueKey: null, PrimaryPr: null, BoardCardId.From(card)));
        var observed = new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(session)), 1, 1, state, StateSource.Hook, _views.Slice.Clock.GetUtcNow())
        {
            Repo = RepoName.From("demo"),
        };
        _observed.Add(with is null ? observed : with(observed));
    }

    private Task Line(NeedsYouRowId id) => Seed(rows => rows.Put(ViewNames.NeedsYou, id.Value, new NeedsYouRowRecord(A.NeedsYouRow().Build() with { Id = id, Kind = NeedsYouKind.WorkflowNotify }, _sequence), Token));

    private async Task Seed(Func<IViewRows, ValueTask<Result<Unit>>> write)
    {
        var slice = _views.Slice;
        _ = (await _views.Views.Open(ViewSchema.Version, Token)).Value;
        var seed = Recorded.Of(slice.Events, SeedType, new ServiceRan(slice.Ids.New<CommandId>(), ServiceName.From("heartbeat"), slice.Clock.GetUtcNow(), ServiceOutcome.Ok, Code: null), ++_sequence);
        _ = (await _views.Views.Apply([seed], [new SeedRows(write)], slice.Clock.GetUtcNow(), Token)).Value;
    }

    private async Task<GetNeedsYouResponse> Query(string? tag = null, Core.Commands.CallerContext? caller = null)
    {
        var slice = _views.Slice;
        if (slice.Held.Current is null)
        {
            _ = await slice.HoldLease();
        }

        _sessions.Publish(new SessionSnapshot([.. _observed], [], [], slice.Clock.GetUtcNow()));
        var jobs = new InMemoryJobViews();
        var gate = new McpAutoGate(slice.Profiles, new McpEvents(slice.Held, slice.Store, slice.Events, slice.Callers), new Off(), jobs);
        var setup = new SetupNotices(jobs, slice.Profiles, new PassThroughScrubber(), slice.Clock, gate, new TurnOnMcpSighting());
        var live = new NeedsYouLiveRows(setup, new InMemoryWorkflowRunStore(slice.Clock), new PassThroughScrubber(), new BoardAskingCards(_views.Views, _sessions), slice.Clock, _views.Views);
        using var entered = slice.Callers.Enter(caller ?? A.Caller().Human().Build());
        var result = await new GetNeedsYouService(_views.Views, _views.Progress, slice.Callers, live, SliceHarness.Json, slice.Held).Handle(new GetNeedsYouRequest(tag), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return result.Value;
    }

    private sealed class SeedRows(Func<IViewRows, ValueTask<Result<Unit>>> write) : IProjection
    {
        public IReadOnlyList<string> Views => [ViewNames.NeedsYou];

        public bool Handles(string eventType) => eventType == SeedType;

        public async ValueTask<Result<Unit>> Apply(LedgerEvent recorded, IViewRows target, CancellationToken cancellationToken) => await write(target);
    }

    private sealed class Off : IMcpAutoSwitch
    {
        bool IMcpAutoSwitch.Off => true;
    }
}
