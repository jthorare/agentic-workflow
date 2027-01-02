using Aw.Kernel;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.CancelWorkflowRun;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A waiting card through the real move, starter, run store and card read (issue 6927).</summary>
public sealed partial class BoardColumnBindingTests
{
    private const string WaitingLine = "Waiting for its turn: the workflow is working on another card";

    [Fact, Trait("Lane", "integration")]
    public async Task A_second_card_says_it_waits_the_first_waits_behind_nobody_and_the_wait_ends_with_its_turn()
    {
        using var real = await RealRuns.Start();
        var (first, second) = await real.TwoCards();

        Assert.Equal(WaitingLine, await real.Line(second));

        await HumanMove(real.Rig, first, "To Do");
        await HumanMove(real.Rig, first, "In Progress");
        Assert.Equal(2, (await real.InFlight()).Count);

        await real.Finish(first);
        Assert.Equal(2, real.Launched);
        Assert.NotEqual(WaitingLine, await real.Line(second), StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("paused")]
    [InlineData("off")]
    [InlineData("another workflow")]
    public async Task A_waiting_card_whose_rule_no_longer_wants_it_is_not_started_and_says_why(string change)
    {
        using var real = await RealRuns.Start();
        var (first, second) = await real.TwoCards();
        var rig = real.Rig;
        var binding = Assert.Single((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value);
        if (change == "another workflow")
        {
            var other = WorkflowId.From("WF-00000000000000000000000000000002");
            _ = (await rig.Workflows.Create(other, WorkflowSlug.From("bug-to-doc"), Rig.SampleSpec("Bug to doc"), "owner", Token)).Value;
            _ = (await rig.Workflows.Activate(other, 1, Token)).Value;
            var saved = await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-doc", Id: binding.Id.Value), Token);
            Assert.True(saved.IsSuccess, saved.IsError ? saved.Error.ToString() : null);
        }
        else
        {
            _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(BoardCardsHarness.Bugs.Value, binding.Id.Value, Paused: change == "paused", Disabled: change == "off"), Token)).Value;
        }

        await rig.CatchUp();

        await real.Finish(first);

        Assert.Equal(1, real.Launched);
        Assert.Equal(BoardAutoMoveReasons.RuleStopped, (await rig.Harness.Detail(second)).Card.AutoMove?.Reason);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_waiting_card_that_is_removed_or_moved_away_drops_its_wait(bool removed)
    {
        using var real = await RealRuns.Start();
        var (_, second) = await real.TwoCards();
        var rig = real.Rig;

        if (removed)
        {
            using (rig.Harness.Boards.Human())
            {
                var card = (await rig.Harness.Detail(second)).Card;
                var archive = new ArchiveBoardCardService(rig.Cards, rig.Gate, rig.Port!, rig.Harness.Boards.Views.Views, new NothingClosed(), rig.Harness.Boards.Slice.Callers);
                Assert.True((await archive.Handle(new ArchiveBoardCardRequest(second.Value, Archived: true, card.Version), Token)).IsSuccess);
            }
        }
        else
        {
            await HumanMove(rig, second, "To Do");
        }

        _ = Assert.Single(await real.InFlight());
        if (!removed)
        {
            // why: a run that never started is not the card's last result
            Assert.DoesNotContain("cancelled", await real.Line(second), StringComparison.Ordinal);
        }
    }

    // why: the status line says what the card does now and the auto-move line says what happened to it, so neither replaces the other
    [Fact, Trait("Lane", "integration")]
    public async Task A_waiting_card_that_also_waits_for_main_shows_both_lines()
    {
        using var real = await RealRuns.Start();
        var (_, second) = await real.TwoCards();
        var slice = real.Rig.Harness.Boards.Slice;
        var said = new BoardBindingSettled(second, Moved: false, BoardAutoMoveReasons.MainRed, "In Progress");
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardBindingSettled, said, "main-red:test"), slice.Held.Current!, Token)).Value;
        await real.Rig.CatchUp();

        Assert.Equal(WaitingLine, await real.Line(second));
        Assert.Equal(BoardAutoMoveReasons.Text(BoardAutoMoveReasons.MainRed, column: null), (await real.Rig.Harness.Detail(second)).Card.AutoMove?.Text);
    }

    private sealed class NothingClosed : IClosedIssueIndex
    {
        public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlySet<string>>(new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }

    private sealed class RealRuns : IDisposable
    {
        private readonly TempHome _home = new();
        private readonly LedgerDatabase _database;
        private readonly SqliteWorkflowRunStore _store;
        private readonly FakeGraphRunLauncher _launcher = new();
        private readonly GraphRunStarter _starter;

        private RealRuns(Rig rig)
        {
            Rig = rig;
            var slice = rig.Harness.Boards.Slice;
            var views = rig.Harness.Boards.Views.Views;
            _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), slice.Clock);
            _store = new SqliteWorkflowRunStore(_database, slice.Clock);
            _starter = new GraphRunStarter(_store, _launcher, new GraphMirror(slice.Store, slice.Held, slice.Events), slice.Clock, NullLogger<GraphRunStarter>.Instance, rig.Gate,
                new ColumnRuleState(views, slice.Store, slice.Held, slice.Events));
            var cancel = new CancelWorkflowRunService(_store, new FakeGraphRunCanceller(), slice.Store, slice.Held, slice.Events);
            rig.UseRealRuns(_starter, new CardRunsPort(_store, cancel));
        }

        internal Rig Rig { get; }

        internal int Launched => _launcher.Launched.Count;

        internal static async Task<RealRuns> Start()
        {
            var rig = await Rig.Start();
            Assert.True((await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr"), Token)).IsSuccess);
            Assert.True((await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: true), Token)).IsSuccess);
            await rig.CatchUp();
            return new RealRuns(rig);
        }

        internal async Task<(BoardCardId First, BoardCardId Second)> TwoCards()
        {
            var first = await Rig.AddCard(BoardCardsHarness.Bugs, "To Do", "First crash", "ENG-1");
            var second = await Rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Second crash", "ENG-2");
            await HumanMove(Rig, first.Id, "In Progress");
            await HumanMove(Rig, second.Id, "In Progress");
            return (first.Id, second.Id);
        }

        internal async Task<IReadOnlyList<WorkflowRun>> InFlight() => (await _store.InFlight(Token)).Value;

        internal async Task Finish(BoardCardId card)
        {
            var run = (await InFlight()).First(r => r.Status == WorkflowRunStatus.Running && CardBoundRun.CardOf(r.Trigger) == card);
            _ = (await _store.SetStatus(run.Id, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value;
            _ = (await _starter.StartNextQueued(run.WorkflowId, Token)).Value;
            await Rig.CatchUp();
        }

        // the words on the card as the board shows it
        internal async Task<string> Line(BoardCardId card)
        {
            var harness = Rig.Harness.Boards;
            var views = harness.Views.Views;
            var snapshot = new InMemorySessionSnapshot();
            var composer = new OpenPrBoardComposer(views, new BoardPullReads(new FakeReviewFacts(), new FakeOpenPrIndex()), new NoSummaries(), harness.Slice.Profiles, harness.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), snapshot));
            var progress = new CardRunProgressReader(new LaunchLiveness(), _store, Rig.Workflows, harness.Slice.Clock, new QuestionAsks(views, harness.Slice.Store, harness.Slice.Events));
            var reading = new BoardReading(views, composer, new CardStatuses(snapshot, harness.Slice.Clock), new FakeLaunchFiles(), progress);
            using var human = harness.Human();
            var read = await reading.Read(BoardCardsHarness.Bugs, harness.Slice.Callers.Current!, Token);
            Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
            return read.Value!.Cards.Single(c => c.Card.Id == card).Status!.Line;
        }

        public void Dispose()
        {
            _starter.Dispose();
            _database.Dispose();
            _home.Dispose();
        }
    }
}
