using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A workflow step's agent shows on its run's card, and never takes the replies from a person's own agent (issues 6294 and 6393).</summary>
[Lane(TestLane.Unit)]
public sealed class CardAgentLinksTests
{
    private const string Named = """{"kind":"manual","payload":{"cardId":"crd_one"}}""";

    private static readonly LaunchId _stepLaunch = LaunchId.From("LCH-00000000000000000000000000000001");
    private static readonly LaunchId _ownLaunch = LaunchId.From("LCH-00000000000000000000000000000002");
    private static readonly AgentId _agent = AgentId.From("claude-code");

    private readonly Port _cards = new();
    private readonly Lines _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_step_of_a_cards_run_links_its_session_and_its_branch()
    {
        await Links("o/repo").Link(Run(Named, WorkflowRunMode.Live), Start(), Token);

        Assert.Equal(
            [(BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_stepLaunch)), (BoardCardLinkKind.Branch, "o/repo:wf/nightly/1-1-build/work")],
            _cards.Links.Select(static l => (l.Kind, l.Reference)));
        Assert.All(_cards.Links, static l => Assert.Equal("run nightly@1:1", l.From));
    }

    [Fact]
    public async Task A_checkout_with_no_origin_links_the_session_only()
    {
        await Links(repo: null).Link(Run(Named, WorkflowRunMode.Live), Start(), Token);

        Assert.Equal(BoardCardLinkKind.Session, Assert.Single(_cards.Links).Kind);
    }

    [Theory]
    [InlineData("""{"kind":"manual"}""", WorkflowRunMode.Live)]
    [InlineData(Named, WorkflowRunMode.Test)]
    public async Task A_run_with_no_card_and_a_test_run_link_nothing(string trigger, string mode)
    {
        await Links("o/repo").Link(Run(trigger, mode), Start(), Token);

        Assert.Empty(_cards.Links);
    }

    [Theory]
    [InlineData("behind")]
    [InlineData("rebuilding")]
    public async Task A_write_refused_for_views_that_are_behind_or_rebuilding_is_tried_again(string views)
    {
        _cards.Refusals.Enqueue(NotReady(views));

        await LinkThroughThePauses();

        Assert.Equal(2, _cards.Links.Count);
        Assert.Empty(_log.Said);
    }

    [Fact]
    public async Task A_rebuild_longer_than_the_five_tries_is_waited_out()
    {
        for (var i = 0; i < CardAgentLinks.Tries * 3; i++)
        {
            _cards.Refusals.Enqueue(NotReady("rebuilding"));
        }

        await LinkThroughThePauses();

        Assert.Equal((CardAgentLinks.Tries * 3) + 1, _cards.Links.Count);
        Assert.Empty(_log.Said);
    }

    [Fact]
    public async Task A_write_is_given_up_after_five_tries_and_logged()
    {
        for (var i = 0; i < CardAgentLinks.Tries; i++)
        {
            _cards.Refusals.Enqueue(NotReady("behind"));
        }

        await LinkThroughThePauses();

        Assert.Equal(5, _cards.Links.Count);
        Assert.Contains(SindriErrors.ViewsBehind.Code, Assert.Single(_log.Said), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_the_card_refuses_is_logged_and_not_tried_again()
    {
        _cards.Refusals.Enqueue(SindriErrors.CardHandsOff.With("hands-off"));

        await Links(repo: null).Link(Run(Named, WorkflowRunMode.Live), Start(), Token);

        _ = Assert.Single(_cards.Links);
        Assert.Contains(SindriErrors.CardHandsOff.Code, Assert.Single(_log.Said), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_that_throws_never_fails_the_step()
    {
        var links = new CardAgentLinks(_cards, static (_, _) => throw new InvalidOperationException("git is gone"), TimeProvider.System, _log);

        await links.Link(Run(Named, WorkflowRunMode.Live), Start(), Token);

        _ = Assert.Single(_log.Said);
    }

    [Theory]
    [InlineData(false, "person")]
    [InlineData(true, "run")]
    public void A_persons_reply_goes_to_their_agent_and_an_automatic_message_to_the_runs(bool automatic, string expected)
    {
        LaunchRow[] launches = [Launch(_ownLaunch, run: null, sequence: 1), Launch(_stepLaunch, "nightly@1:1", sequence: 2)];
        BoardCardHistoryRow[] history = [Session(_ownLaunch, "human:cli", 2), Session(_stepLaunch, "service:workflow", 1)];
        var wanted = string.Equals(expected, "person", StringComparison.Ordinal) ? _ownLaunch : _stepLaunch;

        Assert.Equal(wanted, CardReplyTargets.Pick(launches, "nightly@1:1", history, automatic)?.Id);
        Assert.Equal(wanted, CardReplyTargets.Pick(launches, run: null, history, automatic)?.Id);
    }

    [Fact]
    public void With_no_runs_agent_live_an_automatic_message_goes_to_the_persons_agent()
    {
        LaunchRow[] launches = [Launch(_ownLaunch, run: null, sequence: 1), Launch(_stepLaunch, "nightly@1:1", sequence: 2, ended: true)];
        BoardCardHistoryRow[] history = [Session(_ownLaunch, "human:cli", 2), Session(_stepLaunch, "service:workflow", 1)];

        Assert.Equal(_ownLaunch, CardReplyTargets.Pick(launches, "nightly@1:1", history, automatic: true)?.Id);
        Assert.Null(CardReplyTargets.Pick([launches[1]], "nightly@1:1", history, automatic: true));
    }

    [Fact]
    public void Of_two_runs_agents_the_one_a_person_picked_last_gets_the_replies_from_a_paired_device_too()
    {
        LaunchRow[] launches = [Launch(_ownLaunch, "nightly@1:1", sequence: 1), Launch(_stepLaunch, "nightly@1:1", sequence: 2)];
        BoardCardHistoryRow[] history = [Session(_ownLaunch, "service:workflow", 1), Session(_stepLaunch, "service:workflow", 2), Session(_ownLaunch, "remote:dev_1", 3)];

        Assert.Equal(_ownLaunch, CardReplyTargets.Pick(launches, "nightly@1:1", history, automatic: false)?.Id);
        Assert.Equal(_stepLaunch, CardReplyTargets.Pick(launches, "nightly@1:1", history, automatic: true)?.Id);
    }

    private static Error NotReady(string views) =>
        (string.Equals(views, "behind", StringComparison.Ordinal) ? SindriErrors.ViewsBehind : SindriErrors.ViewsRebuilding).With("the views aren't ready");

    private async Task LinkThroughThePauses()
    {
        var time = new FakeTimeProvider();
        var linking = Links(repo: null, time).Link(Run(Named, WorkflowRunMode.Live), Start(), Token).AsTask();
        while (!linking.IsCompleted)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
        }

        await linking;
    }

    private CardAgentLinks Links(string? repo, TimeProvider? time = null) => new(_cards, (_, _) => ValueTask.FromResult(repo), time ?? TimeProvider.System, _log);

    private static CardAgentStart Start() => new(_stepLaunch, _agent, "/checkout", "wf/nightly/1-1-build/work");

    private static WorkflowRun Run(string trigger, string mode) =>
        new(WorkflowRunId.From("nightly@1:1"), WorkflowId.From("WF-" + new string('1', 32)), 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null) { Mode = mode };

    private static BoardCardHistoryRow Session(LaunchId launch, string actor, long sequence) =>
        new(BoardCardId.From("crd_one"), BoardId.From("brd-1"), sequence, KnownInstants.Epoch, actor, BoardCardChange.Linked,
            BoardCardTarget.Of(BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(launch)));

    private static LaunchRow Launch(LaunchId id, string? run, long sequence, bool ended = false) => new(
        id, A.FirstItemId, Repo: null, LaunchMode.Open, _agent, "engine", LaunchState.Started,
        KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: null, ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null,
        ended ? new LaunchEnd(SessionEndReason.Exit, ExitCode: 0, KnownInstants.Epoch) : null,
        new LaunchStep(Run: run), sequence);

    private sealed class Port : IBoardWritePort
    {
        public List<BoardCardToLink> Links { get; } = [];

        public Queue<Error> Refusals { get; } = new();

        public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardMovedResult>> MoveCard(BoardCardToMove move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken)
        {
            Links.Add(link);
            if (Refusals.TryDequeue(out var refused))
            {
                return ValueTask.FromResult<Result<BoardCardLinkedResult>>(refused);
            }

            return ValueTask.FromResult(Results.Success(new BoardCardLinkedResult(link.Card, Version: 1, PrimaryPr: null, Changed: true)));
        }
    }

    private sealed class Lines : ILogger<CardAgentLinks>
    {
        public List<string> Said { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Said.Add(formatter(state, exception));
    }
}
