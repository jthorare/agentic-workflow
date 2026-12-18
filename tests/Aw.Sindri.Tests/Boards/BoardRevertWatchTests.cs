using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.Reviews;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The revert watch of the PR sweep (issue 5247): an open PR on a branch 'revert-&lt;N&gt;-...' is linked to the card that holds #N, and only a MERGED revert reopens the card, once.
/// A revert closed without merging, a PR the index doesn't know yet and a revert of the revert reopen nothing.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardRevertWatchTests
{
    private const string Repo = "jthorare/agentic-workflow";
    private const string Fix = Repo + "#101";
    private const string Revert = Repo + "#109";
    private const string RevertOfRevert = Repo + "#115";
    private const string SecondFix = Repo + "#120";
    private const string SecondRevert = Repo + "#121";

    private readonly Facts _facts = new();
    private readonly Index _index = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(BoardCardsHarness H, BoardCardId Card)> Fixed()
    {
        var h = await BoardCardsHarness.Start();
        // why: the harness's issue ids are uuids
        var card = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(BoardCardsHarness.Issue, "acme")!, "Login times out", "AW-12"), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Fix, Primary: true), Token)).Value;
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 3), "done");
        return (h, card);
    }

    private async Task<int> Tick(BoardCardsHarness h) => (await Run(h)).Value;

    // one tick, five minutes after what the last one wrote was folded
    private async Task<Result<int>> Run(BoardCardsHarness h)
    {
        await h.Boards.CatchUp();
        return await new BoardRevertWatch(_facts, _index, h.Cards(), h.Boards.Views.Views).Run(Token);
    }

    // a card whose fix #101 was reverted by #109: the tick after the merge reopened it
    private async Task<(BoardCardsHarness H, BoardCardId Card)> Reverted()
    {
        var (h, card) = await Fixed();
        _facts.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _facts.Open();
        _index.Answer(Revert, merged: true);
        Assert.Equal(1, await Tick(h));
        return (h, card);
    }

    [Fact]
    public async Task A_merged_revert_reopens_the_card_that_holds_the_fix_once()
    {
        var (h, card) = await Fixed();
        _facts.Open(Repo, 109, "revert-101-fix/login");

        var open = await Tick(h);
        var linked = await h.Detail(card);
        _facts.Open();
        _index.Answer(Revert, merged: true);
        var first = await Tick(h);
        var second = await Tick(h);
        var detail = await h.Detail(card);

        Assert.Equal(0, open);
        Assert.Contains(linked.Links, static l => l.Reference == Revert && !l.Primary && l.From == "revert of " + Fix);
        Assert.Equal((1, 0), (first, second));
        Assert.Equal(1, h.Count(EventTypes.BoardCardReopened));
        Assert.Equal(("In Progress", Revert), (detail.Card.Column, detail.Card.Reopened?.RevertPr));
        Assert.Equal(card, Assert.Single(await h.AllCards()).Id);
    }

    [Fact]
    public async Task A_revert_closed_without_merging_does_not_reopen_the_card()
    {
        var (h, card) = await Fixed();
        _facts.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _facts.Open();
        _index.Answer(Revert, merged: false);

        var reopened = await Tick(h);

        Assert.Equal(0, reopened);
        Assert.Equal(("Done", 0), ((await h.Detail(card)).Card.Column, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task A_revert_the_index_does_not_know_or_cannot_say_does_nothing_yet()
    {
        var (h, card) = await Fixed();
        _facts.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _facts.Open();

        var unknown = await Tick(h);   // the index has no answer: a source that can't be trusted
        _index.Answer();
        var noRecord = await Tick(h);   // the source answers, but holds no record of the PR

        Assert.Equal((0, 0), (unknown, noRecord));
        Assert.Equal(("Done", 0), ((await h.Detail(card)).Card.Column, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task A_revert_of_the_revert_that_reopened_the_card_reopens_nothing()
    {
        var (h, card) = await Fixed();
        _facts.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _facts.Open();
        _index.Answer(Revert, merged: true);
        _ = await Tick(h);
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 5), "done-again");
        _facts.Open(Repo, 115, "revert-109-revert-101-fix/login");   // the fix is back
        _ = await Tick(h);
        _facts.Open();
        _index.Answer((Revert, true), (RevertOfRevert, true));

        var reopened = await Tick(h);

        Assert.Equal(0, reopened);
        Assert.Equal(("Done", 1), ((await h.Detail(card)).Card.Column, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task Two_reverted_fixes_reopen_the_card_once_each_and_a_later_tick_reopens_nothing()
    {
        var (h, card) = await Reverted();
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, SecondFix, Primary: true), Token)).Value;
        _facts.Open(Repo, 121, "revert-120-fix/login-again");
        _ = await Tick(h);
        _facts.Open();
        _index.Answer((Revert, true), (SecondRevert, true));

        var second = await Tick(h);
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 7), "done-again");
        var third = await Tick(h);
        var detail = await h.Detail(card);

        Assert.Equal((1, 0), (second, third));
        Assert.Equal(("Done", SecondRevert, 2), (detail.Card.Column, detail.Card.Reopened?.RevertPr, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task A_reopen_by_hand_after_a_revert_does_not_make_the_revert_new_again()
    {
        var (h, card) = await Reverted();
        _ = (await h.Cards().Reopen(new BoardCardReopening(card, "QA found it again"), Token)).Value;
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 6), "done-again");

        var reopened = await Tick(h);
        var detail = await h.Detail(card);

        Assert.Equal(0, reopened);
        Assert.Equal(("Done", "QA found it again", 2), (detail.Card.Column, detail.Card.Reopened?.Reason, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task A_link_whose_note_says_revert_of_something_that_is_no_pr_name_is_skipped()
    {
        var (h, card) = await Fixed();
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Revert, Primary: false, "revert of #101"), Token)).Value;   // typed by the owner
        _index.Answer(Revert, merged: true);

        var run = await Run(h);

        Assert.True(run.IsSuccess, run.IsError ? run.Error.Message : null);
        Assert.Equal(0, run.Value);
        Assert.Equal(("Done", 0), ((await h.Detail(card)).Card.Column, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task A_revert_of_a_pr_no_card_holds_links_nothing()
    {
        var (h, card) = await Fixed();
        _facts.Open(Repo, 120, "revert-999-other");

        var reopened = await Tick(h);

        Assert.Equal(0, reopened);
        Assert.DoesNotContain((await h.Detail(card)).Links, static l => l.From?.StartsWith("revert of", StringComparison.Ordinal) == true);
    }

    private sealed class Facts : IReviewFacts
    {
        private IReadOnlyList<ReviewPull> _pulls = [];

        public void Open(string repo, int number, string headRef) => _pulls = [ReviewPulls.Pull(repo, number) with { HeadRef = headRef }];

        public void Open() => _pulls = [];

        public ValueTask<Result<ReviewFactsSnapshot>> Read(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<ReviewFactsSnapshot>>(new ReviewFactsSnapshot(_pulls, Github: null, new ReviewLibraryFacts(Reading: false, 0, 0, [])));
    }

    private sealed class Index : IOpenPrIndex
    {
        private Dictionary<string, ClosedPull>? _answer;

        public void Answer(params (string Pr, bool Merged)[] closed) => _answer = closed.ToDictionary(static c => c.Pr, static c => new ClosedPull(c.Merged), StringComparer.Ordinal);

        public void Answer(string pr, bool merged) => Answer((pr, merged));

        public ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(_answer));
    }
}
