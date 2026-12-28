using System.Text;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Issue 6340: a card says whether its pull request merged once that is no longer open, as the stored records say it, and says nothing when they don't.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardPullStateTests
{
    private const string Pr = BoardPulls.Repo + "#7";

    private static readonly BoardId _board = BoardId.From("brd-1");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly FakeOpenPrIndex _index = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardCardView> Card(string? pr = Pr, bool handsOff = false, IReadOnlyList<ReviewPull>? open = null)
    {
        var profile = new SindriProfile(1, "thor", Review: new PrReviewSettings(Login: "thor"));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "In Review", "Done"], Repo: null));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-1"), _board, "In Review", "Radar", IssueKey: null, PrimaryPr: pr));
        if (handsOff)
        {
            await _h.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(BoardCardId.From("crd-1"), HandsOff: true, Version: 2));
        }

        _ = _facts.With(new ReviewFactsSnapshot(open ?? [], new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
        var composer = new OpenPrBoardComposer(_h.Views, new BoardPullReads(_facts, _index, _h.Slice.Store), new Summaries(), _h.Slice.Profiles, _h.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), new InMemorySessionSnapshot()));
        return Assert.Single((await composer.Compose(_board, Token)).Value!.Cards);   // why: the board was made above
    }

    private static string Wire(BoardCardView card) => Encoding.UTF8.GetString(AwJson.Serialize(card, SliceHarness.Json));

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task A_closed_pull_request_says_whether_it_merged_also_on_a_hands_off_card(bool merged, bool handsOff)
    {
        _ = _index.Answer((Pr, merged));

        var card = await Card("JThorare/Agentic-Workflow#7", handsOff);

        Assert.Equal((null, merged), (card.Pr, card.PrMerged));
        Assert.Contains(merged ? "\"prMerged\":true" : "\"prMerged\":false", Wire(card), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_open_pull_request_is_not_asked_about_and_says_nothing()
    {
        _ = _index.Answer((Pr, true));   // an old record of a PR that was opened again

        var card = await Card(open: [BoardPulls.Open(7)]);

        Assert.Equal((true, null, 0), (card.Pr is not null, card.PrMerged, _index.Reads));
        Assert.DoesNotContain("prMerged", Wire(card), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_card_with_no_pull_request_asks_nothing()
    {
        var card = await Card(pr: null);

        Assert.Equal((null, 0), (card.PrMerged, _index.Reads));
    }

    [Theory]
    [InlineData("no record")]
    [InlineData("untrusted")]
    [InlineData("failed")]
    public async Task What_no_record_says_stays_unknown_and_the_board_still_reads(string answer)
    {
        _ = answer switch
        {
            "untrusted" => _index.Untrusted(),
            "failed" => _index.Fail(SindriErrors.ServiceFailed.With("the records can't be read")),
            _ => _index,
        };

        var card = await Card();

        Assert.Equal((null, 1), (card.PrMerged, _index.Reads));
        Assert.DoesNotContain("prMerged", Wire(card), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_merge_the_board_wrote_down_shows_before_the_GitHub_records_have_it()
    {
        var grant = await _h.Slice.HoldLease();
        var said = new BoardPrClosed(Pr, Merged: true, BoardPrCloseReason.Binding, []);
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.BoardPrClosed, said, "board.pr.closed:" + Pr + ":merged"), grant, Token)).Value;

        var card = await Card();   // _index answers nothing

        Assert.Equal((null, true), (card.Pr, card.PrMerged));
    }

    private sealed class Summaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
