using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>An agent that a Start or a Resume linked on its card shows on the board, like a bound session does.</summary>
[Lane(TestLane.Unit)]
public sealed partial class BoardStartedAgentTests
{
    private const string Agent = "claude-code";
    private const string Block = "block:01a285c6-dc87-7b00-937d-435834b3d14d";

    private static readonly LaunchId _first = LaunchId.From("LCH-" + new string('1', 32));
    private static readonly LaunchId _second = LaunchId.From("LCH-" + new string('2', 32));
    private static readonly ItemId _item = ItemId.From("ITM-" + new string('3', 32));

    private readonly InMemorySessionSnapshot _snapshot = new();
    private BoardCardsHarness _h = null!;
    private readonly FakeLaunchFiles _files = new();
    private readonly FakeTranscripts _transcripts = new();
    private readonly SilentLaunches _silent = new();
    private readonly NoWakes _wakes = new();
    private BoardCardId _card;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => _h.Boards.Slice.Clock.GetUtcNow();

    private static string Named(LaunchId launch) => Agent + "/" + LaunchSessionName.For(launch);

    private async Task Start()
    {
        _h = await BoardCardsHarness.Start();
        _card = await Card("Ship it", issue: null);
    }

    private async Task<BoardCardId> Card(string title, string? issue)
    {
        var card = BoardCardId.From("crd-" + title.Replace(' ', '-'));
        await _h.Record(EventTypes.BoardCardAdded, new BoardCardAdded(card, BoardCardsHarness.Work, "In Progress", title, issue, PrimaryPr: null), "added:" + card.Value);
        await _h.Boards.CatchUp();
        return card;
    }

    // what a wake does: it links the launch on the card, then asks for it
    private async Task Ask(LaunchId launch, LaunchId? resumes = null)
    {
        _ = (await _h.Cards().Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, Named(launch)), Token)).Value;
        var asked = new ItemOpenRequested(launch, _item, resumes is null ? LaunchMode.Open : LaunchMode.Resume, AgentId.From(Agent), "click") { Resumes = resumes };
        await _h.Record(EventTypes.ItemOpenRequested, asked, "asked:" + launch.Value);
    }

    private Task Started(LaunchId launch, string? run = null) => _h.Record(
        EventTypes.LaunchStarted,
        new LaunchStarted(launch, _item, LaunchMode.Open, AgentId.From(Agent), SessionId.From("conversation"), "tab",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:" + new string('a', 64))
        {
            Run = run,
            Node = run is null ? null : "build",
        },
        "started:" + launch.Value);

    private Task Ended(LaunchId launch) => _h.Record(EventTypes.SessionEnded, new SessionEnded(launch, SessionEndReason.Exit, 0), "ended:" + launch.Value);

    private async Task Running(LaunchId launch)
    {
        await Ask(launch);
        await Started(launch);
    }

    private ObservedSession Seen(string id, LaunchId? launch, SessionState state) =>
        new(new SessionRef(AgentId.From(Agent), SessionId.From(id)), 1, 1, state, StateSource.Hook, Now) { LaunchId = launch };

    private void Publish(params ObservedSession[] sessions) => _snapshot.Publish(new SessionSnapshot(sessions, [], [], Now));

    private async Task<ComposedBoard> Board()
    {
        await _h.Boards.CatchUp();
        var views = _h.Boards.Views.Views;
        var facts = new FakeReviewFacts();
        _ = facts.With(new ReviewFactsSnapshot([], new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
        var composer = new OpenPrBoardComposer(views, facts, new NoSummaries(), _h.Boards.Slice.Profiles, _h.Boards.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), _snapshot)
        {
            Ended = new CardEndedAgents(
                new CardAgentProof(_h.Boards.Slice.Clock, _snapshot, _transcripts, new AgentCatalog([AgentEntries.ClaudeCode]), _files, views), new CardRunIndex(), _silent, _wakes),
        });
        using var human = _h.Boards.Human();
        var read = await new BoardReading(views, composer, new CardStatuses(_snapshot, _h.Boards.Slice.Clock)).Read(BoardCardsHarness.Work, _h.Boards.Slice.Callers.Current!, Token);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        return read.Value!;
    }

    private async Task<(IReadOnlyList<string> Sessions, int Working, CardStatusWord Word)> Shown()
    {
        var card = (await Board()).Cards.Single(c => c.Card.Id == _card);
        return (card.Sessions, card.WorkingSessions, card.Status!.Word);
    }

    private async Task Expect(int working, CardStatusWord word, params string[] sessions)
    {
        var shown = await Shown();
        Assert.Equal(sessions, shown.Sessions, StringComparer.Ordinal);
        Assert.Equal((working, word), (shown.Working, shown.Word));
    }

    [Theory]
    [InlineData(SessionState.Running, 1, CardStatusWord.Running)]
    [InlineData(SessionState.Asking, 0, CardStatusWord.NeedsYou)]
    [InlineData(SessionState.Idle, 0, CardStatusWord.Idle)]
    public async Task A_started_agent_is_a_session_of_its_card(SessionState state, int working, CardStatusWord word)
    {
        await Start();
        await Running(_first);
        Publish(Seen("ses-1", _first, state));

        await Expect(working, word, Agent + "/ses-1");
    }

    [Fact]
    public async Task An_agent_that_is_bound_and_linked_shows_once()
    {
        await Start();
        await Running(_first);
        await _h.Record(EventTypes.SessionLinked, new SessionLinked(SessionId.From("ses-1"), ProjectId: null, IssueKey: null, PrimaryPr: null, _card), "bound");
        Publish(Seen("ses-1", _first, SessionState.Running));

        await Expect(1, CardStatusWord.Running, "ses-1");
    }

    [Fact]
    public async Task An_ended_agent_does_not_count()
    {
        await Start();
        await Running(_first);
        await Ended(_first);
        Publish();

        await Expect(0, CardStatusWord.Idle);
    }

    [Fact]
    public async Task A_resumed_agent_shows_once_as_the_new_session()
    {
        await Start();
        await Running(_first);
        await Ended(_first);
        await Ask(_second, resumes: _first);
        await Started(_second);
        Publish(Seen("ses-2", _second, SessionState.Running));

        await Expect(1, CardStatusWord.Running, Agent + "/ses-2");
    }

    [Fact]
    public async Task A_start_that_is_asked_for_reads_as_running()
    {
        await Start();
        await Ask(_first);

        await Expect(1, CardStatusWord.Running, Named(_first));
    }

    [Fact]
    public async Task A_started_agent_that_no_scan_saw_reads_as_running_for_a_short_time()
    {
        await Start();
        await Running(_first);
        await Expect(1, CardStatusWord.Running, Named(_first));

        _h.Boards.Slice.Clock.Advance(LaunchRules.LostAfter);

        await Expect(0, CardStatusWord.Idle, Named(_first));
    }

    [Fact]
    public async Task A_start_that_nobody_acted_on_is_dropped()
    {
        await Start();
        await Ask(_first);
        _h.Boards.Slice.Clock.Advance(LaunchRules.Deadline + LaunchRules.StopGrace);

        await Expect(0, CardStatusWord.Idle);
    }

    [Fact]
    public async Task A_started_agent_is_not_matched_to_a_second_card_by_its_issue_key_and_keeps_its_rex_block()
    {
        await Start();
        var other = await Card("Other work", "GH-12");
        await Running(_first);
        Publish(Seen("ses-1", _first, SessionState.Running) with { Title = "GH-12 export", Host = new HostInfo("rex", "Rex") { RexBlock = Block } });

        var board = await Board();

        Assert.Empty(board.Cards.Single(c => c.Card.Id == other).Sessions);
        Assert.Equal([Block], board.Cards.Single(c => c.Card.Id == _card).RexBlocks, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(true, "claude-code/ses-1")]
    [InlineData(false, null)]
    public async Task A_runs_agent_shows_once_and_first(bool scanned, string? seenAs)
    {
        await Start();
        await _h.Record(EventTypes.SessionLinked, new SessionLinked(SessionId.From("ses-old"), ProjectId: null, IssueKey: null, PrimaryPr: null, _card), "bound");
        var run = WorkflowRunId.From("build@1:1");
        var trigger = $$$"""{"kind":"board_binding","payload":{"cardId":"{{{_card.Value}}}"}}""";
        await _h.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, WorkflowId.From("WF-" + new string('a', 32)), 1, trigger, "owner", WorkflowRunMode.Live), "run");
        await Ask(_first);
        await Started(_first, run.Value);
        Publish(scanned ? [Seen("ses-1", _first, SessionState.Running)] : []);

        var shown = await Shown();

        Assert.Equal([seenAs ?? Named(_first), "ses-old"], shown.Sessions, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_started_agent_has_a_pane_on_its_boards_rex_wall()
    {
        await Start();
        await Running(_first);
        await _h.Boards.CatchUp();
        var tmux = new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/tmux-1/default", "default", LaunchSessionName.For(_first), "%1") };
        Publish(Seen("ses-1", _first, SessionState.Running) with { Host = tmux });
        var collector = new BoardWallCollector(
            _h.Boards.Views.Views, _snapshot, new FakeFleetStates(), _h.Boards.Slice.Profiles, started: new CardLaunchNames(_h.Boards.Views.Views, _h.Boards.Slice.Clock));

        var plan = (await collector.Collect(BoardCardsHarness.Work, rebuild: false, Token)).Value;

        Assert.Equal([Agent + "/ses-1"], plan.TmuxPanes.Select(static p => p.Target), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_boards_session_list_holds_a_started_agent()
    {
        await Start();
        await Running(_first);
        await _h.Boards.CatchUp();

        var scope = (await new ListSessionsBoardScope(_h.Boards.Views.Views, started: new CardLaunchNames(_h.Boards.Views.Views, _h.Boards.Slice.Clock)).For(BoardCardsHarness.Work, Token)).Value!;

        Assert.True(BoardSessionScope.Matches(Seen("ses-1", _first, SessionState.Running), scope.Board, scope.Linked, scope.Clones));
        Assert.False(BoardSessionScope.Matches(Seen("ses-2", _second, SessionState.Running), scope.Board, scope.Linked, scope.Clones));
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
