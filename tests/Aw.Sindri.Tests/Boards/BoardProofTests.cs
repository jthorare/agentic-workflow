using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Boards;

[Trait("Lane", "unit")]
public sealed class BoardProofTests
{
    private const string Pr = "acme/web#7";
    private static readonly string _head = new('a', 40);
    private static readonly BoardCardId _card = BoardCardId.From("crd-test");
    private static readonly BoardId _board = BoardCardsHarness.Work;

    [Theory]
    [InlineData(null, false)]
    [InlineData("different", false)]
    [InlineData("same", true)]
    public async Task An_external_merge_freezes_only_the_observed_proven_head(string? match, bool expected)
    {
        var h = await Start(Pr);
        var observed = string.Equals(match, "same", StringComparison.Ordinal) ? _head.ToUpperInvariant() : match;
        await h.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "merged", "d", "merged", observed), "merged");
        await h.Rebuild();
        var detail = await h.Detail(_card);
        var proof = Assert.Single(detail.History, static l => l.Change == BoardCardChange.ProofRecorded);
        Assert.Equal("proof recorded", BoardCardVerbs.Words(CliPayload<Contracts.Boards.Http.BoardCardHistoryRow>.Read(proof)));
        var summary = detail.Card.ProofSummary!;
        Assert.Equal(expected, summary.TerminalProven);
        Assert.Equal(expected ? observed : null, summary.MergedAtCommit);
        Assert.Equal(string.Equals(match, "different", StringComparison.Ordinal) ? 1 : 0, (await Numbers(h)).Stale);
        await h.Record(EventTypes.BoardCardReopened, new BoardCardReopened(_card, "Build", "reverted", RevertPr: null, 3), "reopened");
        Assert.False((await h.Detail(_card)).Card.ProofSummary!.TerminalProven);
    }

    [Theory]
    [InlineData(Pr)]
    [InlineData(null)]
    public async Task A_merge_or_a_pr_less_move_to_done_locks_until_the_card_leaves_done(string? pr)
    {
        var h = await Start(pr);
        if (pr is not null)
        {
            await h.Record(EventTypes.BoardCardMerged, new BoardCardMerged(_card, pr, _head, MergeAllowance.Press, "human:cli", DateTimeOffset.UnixEpoch, WithoutReview: false), "merge");
        }

        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(_card, "Done", 2), "done");
        await h.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "updated", "d", "updated", "squash"), "updated");
        await h.Rebuild();
        Assert.True((await h.Detail(_card)).Card.ProofSummary!.TerminalProven);
        Assert.Equal(1, (await Numbers(h)).Proven);
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(_card, "Build", 3), "build");
        Assert.False((await h.Detail(_card)).Card.ProofSummary!.TerminalProven);
        Assert.Equal(pr is null ? 0 : 1, (await Numbers(h)).Stale);
    }

    [Fact]
    public async Task A_new_primary_pr_does_not_inherit_the_previous_merge_lock()
    {
        var h = await Start(Pr);
        await h.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "merged", "d", "merged", _head), "merged");
        await h.Record(EventTypes.BoardCardPrBound, new BoardCardPrBound(_card, "acme/web#8", 3), "bound");
        await h.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 8, "updated", "d", "updated", "other"), "next");
        await h.Rebuild();
        Assert.False((await h.Detail(_card)).Card.ProofSummary!.TerminalProven);
        Assert.Equal(1, (await Numbers(h)).Stale);
    }

    [Fact]
    public async Task A_custom_final_column_locks_a_pr_less_proof_and_unlocks_it_on_return()
    {
        var h = await Start(pr: null);
        await h.Record(EventTypes.BoardCreated, new BoardCreated(_board, "Custom", ["Build", "Released"], Repo: null), "custom");
        var ct = TestContext.Current.CancellationToken;
        await h.Boards.CatchUp();
        var moved = (await h.Cards().Move(new BoardCardMoving(_card, "Released"), ct)).Value;
        Assert.True(moved.Card.ProofSummary!.TerminalProven);
        await h.Rebuild();
        Assert.True((await h.Detail(_card)).Card.ProofSummary!.TerminalProven);
        var reopened = (await h.Cards().Reopen(new BoardCardReopening(_card, "again"), ct)).Value;
        Assert.False(reopened.Card.ProofSummary!.TerminalProven);
        Assert.False((await h.Detail(_card)).Card.ProofSummary!.TerminalProven);
    }

    [Fact]
    public async Task Legacy_command_classes_do_not_hide_proof_counts_and_public_reports_drop_the_text()
    {
        var h = await Start(Pr);
        var fold = await Fold(h);
        foreach (var legacy in new[] { "\"protected\"", "2" })
        {
            var payload = $$"""{"command":"CancelWorkflowRun","caller":"human:cli","outcome":"accepted","class":{{legacy}}}""";
            var entry = h.Boards.Slice.Events.Entry(EventTypes.CommandHandled, new BoardNumberCommand(ActionId.From("CancelWorkflowRun"), "human:cli", CommandOutcome.Accepted), "test");
            Assert.Null(fold.Apply(new LedgerEvent(100, 1, entry.Envelope with { Payload = payload }, "test", Item: null)));
        }

        var counts = fold.Numbers(named: true).Proofs!;
        Assert.Equal((1, 0, 0, 1), (counts.Proven, counts.Unproven, counts.Stale, counts.WithMetricDelta));
        Assert.Equal("Smaller", Assert.Single(counts.TopOutcomes!).Headline);
        Assert.DoesNotContain("topOutcomes", BoardCardsHarness.Json(fold.Numbers(named: false).Proofs!), StringComparison.Ordinal);
        await h.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "updated", "d", "updated", "next"), "updated");
        Assert.Equal(1, (await Numbers(h)).Stale);
    }

    [Fact]
    public async Task An_exempt_card_counts_as_exempt_and_not_as_proven_until_its_pull_request_moves_on()
    {
        var h = await Start(Pr);
        await h.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "updated", "d", "updated", _head), "seen");
        await h.Record(EventTypes.BoardCardProofPolicySet,
            new BoardCardProofPolicySet(_card, ProofPolicyMode.Exempt, PreviousMode: null, "Only docs changed", _head, "human:cli"), "exempt");
        var counts = await Numbers(h);
        Assert.Equal((1, 0, 0), (counts.Exempt, counts.Proven, counts.Unproven));

        await h.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/web", 7, "updated", "d", "updated", "next"), "moved");
        counts = await Numbers(h);
        Assert.Equal((0, 0, 1), (counts.Exempt, counts.Proven, counts.Stale));
    }

    private static async Task<BoardCardsHarness> Start(string? pr)
    {
        var h = await BoardCardsHarness.Start();
        await h.Record(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Build", "Test", IssueKey: null, pr), "added");
        var outcome = new ProofOutcome("Smaller", "Size", "65.8", "9.4", "-86%", "pack.json", ProofOutcomeKind.Objective);
        await h.Record(EventTypes.BoardCardProofRecorded, new BoardCardProofRecorded(_card, _board, ProofKind.VerificationPack, _head, "digest",
            ProofVerdict.Fixed, outcome, 2, 1, HasPictures: true, "pack.json", "sindri:test", NeedsSubjectiveSignoff: false, "human:cli", DateTimeOffset.UnixEpoch, "host:sindri"), "proof");
        return h;
    }

    private static async Task<BoardProofNumbers> Numbers(BoardCardsHarness h) => (await Fold(h)).Numbers(named: true).Proofs!;

    private static async Task<BoardNumbersFold> Fold(BoardCardsHarness h)
    {
        var board = (await h.Boards.Views.Views.Get<BoardRow>(ViewNames.Boards, _board.Value, TestContext.Current.CancellationToken)).Value!;
        var fold = new BoardNumbersFold(board, BoardRow.DoneColumn(board.Columns), DateTimeOffset.MinValue, h.Boards.Slice.Clock.GetUtcNow(), h.Boards.Slice.Events);
        foreach (var entry in h.Boards.Slice.Store.Events)
        {
            Assert.Null(fold.Apply(entry));
        }

        return fold;
    }
}
