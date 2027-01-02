using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What one board read asks of the stored pull requests: a fixed number of reads, however many cards are finished.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardReadCostTests
{
    private const int Finished = 300;

    private static readonly BoardId _board = BoardId.From("brd-cost");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_board_of_300_finished_cards_asks_for_the_closed_pull_requests_once()
    {
        var (facts, pulls, snapshot) = (new FakeReviewFacts(), new FakeOpenPrIndex(), new InMemorySessionSnapshot());
        var h = await BoardCardsHarness.Start();
        _ = facts.With(new ReviewFactsSnapshot([], new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
        await h.Boards.Views.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["To Do", "Done"], Repo: null));
        var prs = Enumerable.Range(1, Finished).Select(static n => string.Create(CultureInfo.InvariantCulture, $"acme/api#{n}")).ToList();
        for (var n = 0; n < Finished; n++)
        {
            var card = BoardCardId.From(string.Create(CultureInfo.InvariantCulture, $"crd-{n}"));
            await h.Boards.Views.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(card, _board, "Done", "Ship it", IssueKey: null, prs[n]));
        }

        _ = pulls.Answer([.. prs.Select(static pr => (pr, true))]);
        var composer = new OpenPrBoardComposer(h.Boards.Views.Views, new BoardPullReads(facts, pulls), new NoSummaries(), h.Boards.Slice.Profiles, h.Boards.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), snapshot));
        var reading = new BoardReading(h.Boards.Views.Views, composer, new CardStatuses(snapshot, h.Boards.Slice.Clock));
        using var human = h.Boards.Human();

        var read = await reading.Read(_board, h.Boards.Slice.Callers.Current!, Token);   // why: the human scope above sets the caller

        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        Assert.NotNull(read.Value);
        Assert.Equal(Finished, read.Value.Cards.Count(static c => c.Status?.Word == CardStatusWord.Merged));
        Assert.Equal((1, Finished), (pulls.Reads, pulls.Asked.Count));
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
