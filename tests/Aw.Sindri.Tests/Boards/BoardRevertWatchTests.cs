using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;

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

    private readonly Heads _heads = new();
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
    private async Task<Result<int>> Run(BoardCardsHarness h, IBoardCards? cards = null)
    {
        await h.Boards.CatchUp();
        return await new BoardRevertWatch(_heads, _index, cards ?? h.Cards(), h.Boards.Views.Views).Run(Token);
    }

    // a card whose fix #101 was reverted by #109: the tick after the merge reopened it
    private async Task<(BoardCardsHarness H, BoardCardId Card)> Reverted()
    {
        var (h, card) = await Fixed();
        _heads.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _heads.Clear();
        _index.Answer(Revert, merged: true);
        Assert.Equal(1, await Tick(h));
        return (h, card);
    }

    [Fact]
    public async Task A_merged_revert_reopens_the_card_that_holds_the_fix_once()
    {
        var (h, card) = await Fixed();
        _heads.Open(Repo, 109, "revert-101-fix/login");

        var open = await Tick(h);
        var linked = await h.Detail(card);
        _heads.Clear();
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
    public async Task An_already_reopened_merged_revert_makes_no_index_or_writer_calls_on_later_ticks()
    {
        var (h, _) = await Reverted();
        _index.ResetReads();
        var cards = new CountingCards(h.Cards());

        var again = await Run(h, cards);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal((0, 0, 0), (again.Value, _index.Reads, cards.ReopenRevertedCalls));
    }

    [Fact]
    public async Task A_conflicted_revert_link_still_reopens_the_reverted_card_when_the_revert_merges()
    {
        var (h, card) = await Fixed();
        // why: the harness's issue ids are uuids
        var other = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(BoardCardsHarness.OtherIssue, "acme")!, "Incident for revert", "AW-13"), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(other, BoardCardLinkKind.Pr, Revert, Primary: true), Token)).Value;
        _heads.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        Assert.Contains((await h.Detail(card)).Card.Conflicts ?? [], static c => c.Target == "pr:" + Revert && c.From == "revert of " + Fix);

        _heads.Clear();
        _index.Answer(Revert, merged: true);
        var first = await Tick(h);
        _index.ResetReads();
        var cards = new CountingCards(h.Cards());
        var second = await Run(h, cards);
        var detail = await h.Detail(card);

        Assert.Equal(1, first);
        Assert.True(second.IsSuccess, second.IsError ? second.Error.Message : null);
        Assert.Equal((0, 0, 0), (second.Value, _index.Reads, cards.ReopenRevertedCalls));
        Assert.Equal(("In Progress", Revert, 1), (detail.Card.Column, detail.Card.Reopened?.RevertPr, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task A_non_pr_link_with_a_revert_of_note_is_ignored()
    {
        var (h, card) = await Fixed();
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Evidence, Revert, Primary: false, "revert of " + Fix), Token)).Value;
        _index.Answer(Revert, merged: true);
        _index.ResetReads();
        var cards = new CountingCards(h.Cards());

        var run = await Run(h, cards);

        Assert.True(run.IsSuccess, run.IsError ? run.Error.Message : null);
        Assert.Equal((0, 0, 0), (run.Value, _index.Reads, cards.ReopenRevertedCalls));
        Assert.Equal(("Done", 0), ((await h.Detail(card)).Card.Column, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task A_failed_open_pr_read_does_not_skip_reopening_merged_reverts()
    {
        var (h, card) = await Fixed();
        _heads.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _heads.Fail(SindriErrors.InvalidInput.With("boom"));
        _index.Answer(Revert, merged: true);

        var run = await Run(h);

        Assert.True(run.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, run.Error.Code);
        Assert.Equal(("In Progress", 1), ((await h.Detail(card)).Card.Column, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task An_untrusted_open_pr_source_returns_quietly_and_still_reopens_merged_reverts()
    {
        var (h, card) = await Fixed();
        _heads.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _heads.Untrusted();
        _index.Answer(Revert, merged: true);

        var run = await Run(h);

        Assert.True(run.IsSuccess, run.IsError ? run.Error.Message : null);
        Assert.Equal(1, run.Value);
        Assert.Equal("In Progress", (await h.Detail(card)).Card.Column);
    }

    [Fact]
    public async Task A_revert_closed_without_merging_does_not_reopen_the_card()
    {
        var (h, card) = await Fixed();
        _heads.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _heads.Clear();
        _index.Answer(Revert, merged: false);

        var reopened = await Tick(h);

        Assert.Equal(0, reopened);
        Assert.Equal(("Done", 0), ((await h.Detail(card)).Card.Column, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact]
    public async Task A_revert_the_index_does_not_know_or_cannot_say_does_nothing_yet()
    {
        var (h, card) = await Fixed();
        _heads.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _heads.Clear();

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
        _heads.Open(Repo, 109, "revert-101-fix/login");
        _ = await Tick(h);
        _heads.Clear();
        _index.Answer(Revert, merged: true);
        _ = await Tick(h);
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 5), "done-again");
        _heads.Open(Repo, 115, "revert-109-revert-101-fix/login");   // the fix is back
        _ = await Tick(h);
        _heads.Clear();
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
        _heads.Open(Repo, 121, "revert-120-fix/login-again");
        _ = await Tick(h);
        _heads.Clear();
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
        _heads.Open(Repo, 120, "revert-999-other");

        var reopened = await Tick(h);

        Assert.Equal(0, reopened);
        Assert.DoesNotContain((await h.Detail(card)).Links, static l => l.From?.StartsWith("revert of", StringComparison.Ordinal) == true);
    }

    private sealed class Heads : IOpenPrHeads
    {
        private Result<IReadOnlyList<OpenPrHead>?> _answer = Results.Success<IReadOnlyList<OpenPrHead>?>([]);

        public void Open(string repo, int number, string headRef) => _answer = Results.Success<IReadOnlyList<OpenPrHead>?>([new OpenPrHead(repo, number, repo, headRef)]);

        public void Clear() => _answer = Results.Success<IReadOnlyList<OpenPrHead>?>([]);

        public void Untrusted() => _answer = Results.Success<IReadOnlyList<OpenPrHead>?>(value: null);

        public void Fail(Error error) => _answer = error;

        public ValueTask<Result<IReadOnlyList<OpenPrHead>?>> Open(CancellationToken cancellationToken) => ValueTask.FromResult(_answer);
    }

    private sealed class Index : IOpenPrIndex
    {
        private Dictionary<string, ClosedPull>? _answer;

        public int Reads { get; private set; }

        public void ResetReads() => Reads = 0;

        public void Answer(params (string Pr, bool Merged)[] closed) => _answer = closed.ToDictionary(static c => c.Pr, static c => new ClosedPull(c.Merged), StringComparer.Ordinal);

        public void Answer(string pr, bool merged) => Answer((pr, merged));

        public ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
        {
            Reads++;
            return ValueTask.FromResult(Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(_answer));
        }
    }

    private sealed class CountingCards(IBoardCards inner) : IBoardCards
    {
        public int ReopenRevertedCalls { get; private set; }

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => inner.Upsert(upsert, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken) => inner.Link(link, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => inner.Reopen(reopen, cancellationToken);

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken)
        {
            ReopenRevertedCalls++;
            return inner.ReopenReverted(revertedPr, revertPr, cancellationToken);
        }

        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken) => inner.Get(card, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flagging, CancellationToken cancellationToken) => inner.SetHandsOff(flagging, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => inner.SetRemoved(archiving, cancellationToken);

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving moving, CancellationToken cancellationToken) => inner.Move(moving, cancellationToken);
    }
}
