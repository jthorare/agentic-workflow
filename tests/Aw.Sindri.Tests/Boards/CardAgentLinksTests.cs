using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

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

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_step_of_a_cards_run_links_its_session_and_its_branch()
    {
        await Links("o/repo").Link(Run(Named, WorkflowRunMode.Live), _stepLaunch, _agent, "/checkout", "wf/nightly/1-1-build/work", Token);

        Assert.Equal(
            [(BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_stepLaunch)), (BoardCardLinkKind.Branch, "o/repo:wf/nightly/1-1-build/work")],
            _cards.Links.Select(static l => (l.Kind, l.Reference)));
        Assert.All(_cards.Links, static l => Assert.Equal("run nightly@1:1", l.From));
    }

    [Fact]
    public async Task A_checkout_with_no_origin_links_the_session_only()
    {
        await Links(repo: null).Link(Run(Named, WorkflowRunMode.Live), _stepLaunch, _agent, "/checkout", "wf/x/work", Token);

        Assert.Equal(BoardCardLinkKind.Session, Assert.Single(_cards.Links).Kind);
    }

    [Theory]
    [InlineData("""{"kind":"manual"}""", WorkflowRunMode.Live)]
    [InlineData(Named, WorkflowRunMode.Test)]
    public async Task A_run_with_no_card_and_a_test_run_link_nothing(string trigger, string mode)
    {
        await Links("o/repo").Link(Run(trigger, mode), _stepLaunch, _agent, "/checkout", "wf/x/work", Token);

        Assert.Empty(_cards.Links);
    }

    [Fact]
    public void A_persons_own_linked_agent_keeps_the_replies_while_a_run_has_an_agent_too()
    {
        LaunchRow[] launches = [Launch(_ownLaunch, run: null, sequence: 1), Launch(_stepLaunch, "nightly@1:1", sequence: 2)];
        BoardCardLinkView[] links = [Session(_ownLaunch, from: null), Session(_stepLaunch, "run nightly@1:1")];

        Assert.Equal(_ownLaunch, CardReplyTargets.Pick(launches, "nightly@1:1", links)?.Id);
        Assert.Equal(_ownLaunch, CardReplyTargets.Pick(launches, run: null, links)?.Id);
    }

    [Fact]
    public void With_no_agent_of_a_persons_own_the_runs_agent_gets_the_replies_until_it_ends()
    {
        BoardCardLinkView[] links = [Session(_stepLaunch, "run nightly@1:1")];

        Assert.Equal(_stepLaunch, CardReplyTargets.Pick([Launch(_stepLaunch, "nightly@1:1", sequence: 1)], "nightly@1:1", links)?.Id);
        Assert.Null(CardReplyTargets.Pick([Launch(_stepLaunch, "nightly@1:1", sequence: 1, ended: true)], "nightly@1:1", links));
    }

    private CardAgentLinks Links(string? repo) => new(_cards, (_, _) => ValueTask.FromResult(repo));

    private static WorkflowRun Run(string trigger, string mode) =>
        new(WorkflowRunId.From("nightly@1:1"), WorkflowId.From("WF-" + new string('1', 32)), 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null) { Mode = mode };

    private static BoardCardLinkView Session(LaunchId launch, string? from) =>
        new("session", "claude-code/" + LaunchSessionName.For(launch), KnownInstants.Epoch, from, Primary: false);

    private static LaunchRow Launch(LaunchId id, string? run, long sequence, bool ended = false) => new(
        id, A.FirstItemId, Repo: null, LaunchMode.Open, _agent, "engine", LaunchState.Started,
        KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: null, ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null,
        ended ? new LaunchEnd(SessionEndReason.Exit, ExitCode: 0, KnownInstants.Epoch) : null,
        new LaunchStep(Run: run), sequence);

    private sealed class Port : IBoardWritePort
    {
        public List<BoardCardToLink> Links { get; } = [];

        public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken)
        {
            Links.Add(link);
            return ValueTask.FromResult(Results.Success(new BoardCardLinkedResult(link.Card, Version: 1, PrimaryPr: null, Changed: true)));
        }
    }
}
