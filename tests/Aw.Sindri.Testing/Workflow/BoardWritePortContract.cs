using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>The contract every <see cref="IBoardWritePort"/> honours (boards Ph3d): validates board names and uniqueness, upserts cards idempotently by source key, rejects unknown boards or conflicting keys, and refuses updates on hands-off cards with SND-BOARD-003.</summary>
public abstract class BoardWritePortContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates a fresh port under test and a delegate to mark a card hands-off.</summary>
    /// <returns>The port and hands-off setter.</returns>
    protected abstract ValueTask<(IBoardWritePort Port, Func<BoardCardId, ValueTask> MarkHandsOff)> Create();

    [Fact]
    public async Task Create_board_returns_id_rejects_blank_or_overlong_names_and_rejects_duplicates()
    {
        var (port, _) = await Create();

        var created = await port.CreateBoard(new BoardToCreate("Release Board"), Token);
        var dup = await port.CreateBoard(new BoardToCreate("release board"), Token);
        var blank = await port.CreateBoard(new BoardToCreate("   "), Token);
        var tooLong = await port.CreateBoard(new BoardToCreate(new string('a', 81)), Token);

        Expect.True(created.IsSuccess, created.IsError ? created.Error.ToString() : "expected success");
        Expect.Equal("Release Board", created.Value.Name);
        Expect.Equal(SindriErrors.BoardNameTaken.Code, dup.Error.Code);
        Expect.Equal(SindriErrors.InvalidInput.Code, blank.Error.Code);
        Expect.Equal(SindriErrors.InvalidInput.Code, tooLong.Error.Code);
    }

    [Fact]
    public async Task Upsert_card_is_idempotent_by_local_key_and_rejects_unknown_board_or_conflicting_keys()
    {
        var (port, _) = await Create();
        var board = (await port.CreateBoard(new BoardToCreate("Work Board"), Token)).Value.BoardId;

        var first = await port.UpsertCard(new BoardCardToUpsert(board, "Initial title", Column: "In Progress", LocalKey: "k-1"), Token);
        var repeat = await port.UpsertCard(new BoardCardToUpsert(board, "Initial title", Column: "Done", LocalKey: "k-1"), Token);
        var updated = await port.UpsertCard(new BoardCardToUpsert(board, "Updated title", Column: "Done", LocalKey: "k-1"), Token);
        var unknownBoard = await port.UpsertCard(new BoardCardToUpsert(BoardId.From("brd_0000000000000000"), "Title"), Token);
        var bothKeys = await port.UpsertCard(new BoardCardToUpsert(board, "Title", LinearIssue: "11111111-1111-1111-1111-111111111111", LocalKey: "k-2"), Token);

        Expect.True(first.IsSuccess, first.IsError ? first.Error.ToString() : "expected first success");
        Expect.Equal((true, "In Progress"), (first.Value.Changed, first.Value.Column));
        Expect.Equal((first.Value.CardId, false, "In Progress"), (repeat.Value.CardId, repeat.Value.Changed, repeat.Value.Column));
        Expect.Equal((first.Value.CardId, true, "In Progress"), (updated.Value.CardId, updated.Value.Changed, updated.Value.Column));
        Expect.Equal(SindriErrors.BoardNotFound.Code, unknownBoard.Error.Code);
        Expect.Equal(SindriErrors.InvalidInput.Code, bothKeys.Error.Code);
    }

    [Fact]
    public async Task Upsert_card_replaces_the_notes_only_when_it_carries_new_ones()
    {
        var (port, _) = await Create();
        var board = (await port.CreateBoard(new BoardToCreate("Notes Board"), Token)).Value.BoardId;
        var card = new BoardCardToUpsert(board, "Slow build", LocalKey: "notes-1");

        var first = await port.UpsertCard(card with { Notes = "Diagnosis one" }, Token);
        var same = await port.UpsertCard(card with { Notes = "Diagnosis one" }, Token);
        var without = await port.UpsertCard(card, Token);
        var still = await port.UpsertCard(card with { Notes = "Diagnosis one" }, Token);
        var newer = await port.UpsertCard(card with { Notes = "Diagnosis two" }, Token);

        Expect.True(first.IsSuccess, first.IsError ? first.Error.ToString() : "expected success");
        Expect.Equal((true, false), (first.Value.Changed, same.Value.Changed));
        Expect.Equal((false, false, true), (without.Value.Changed, still.Value.Changed, newer.Value.Changed));
        Expect.Equal((first.Value.CardId, first.Value.Version), (newer.Value.CardId, newer.Value.Version));
    }

    [Fact]
    public async Task Upsert_card_refuses_to_mutate_a_hands_off_card_with_snd_board_003()
    {
        var (port, markHandsOff) = await Create();
        var board = (await port.CreateBoard(new BoardToCreate("Gate Board"), Token)).Value.BoardId;
        var card = (await port.UpsertCard(new BoardCardToUpsert(board, "Protected card", LocalKey: "gate-1"), Token)).Value.CardId;
        await markHandsOff(card);

        var blocked = await port.UpsertCard(new BoardCardToUpsert(board, "Attempted overwrite", LocalKey: "gate-1"), Token);

        Expect.True(blocked.IsError, "expected SND-BOARD-003");
        Expect.Equal(SindriErrors.CardHandsOff.Code, blocked.Error.Code);
    }

    [Fact]
    public async Task Upsert_card_answers_with_the_card_that_already_holds_its_evidence_and_adds_none()
    {
        const string Proposal = "/state/research/strategic-7685f651c38e.md";
        var (port, markHandsOff) = await Create();
        var board = (await port.CreateBoard(new BoardToCreate("Ideas"), Token)).Value.BoardId;
        var other = (await port.CreateBoard(new BoardToCreate("Research"), Token)).Value.BoardId;
        var wanted = new BoardCardToUpsert(other, "Found again", LocalKey: "theme-1", Evidence: Proposal);
        var byHand = (await port.UpsertCard(new BoardCardToUpsert(board, "Filed by hand", LocalKey: "hand-1"), Token)).Value;
        var linked = await port.LinkCard(new BoardCardToLink(byHand.CardId, BoardCardLinkKind.Evidence, Proposal), Token);
        Expect.True(linked.IsSuccess, linked.IsError ? linked.Error.ToString() : "expected the link");

        var repeat = await port.UpsertCard(wanted, Token);
        await markHandsOff(byHand.CardId);
        var handsOff = await port.UpsertCard(wanted, Token);
        var free = await port.UpsertCard(wanted with { Evidence = "/state/research/other.md" }, Token);

        Expect.True(repeat.IsSuccess, repeat.IsError ? repeat.Error.ToString() : "expected the card that holds the file");
        Expect.Equal((byHand.CardId, board, false, true), (repeat.Value.CardId, repeat.Value.BoardId, repeat.Value.Changed, repeat.Value.HeldElsewhere));
        Expect.Equal((byHand.CardId, true), (handsOff.Value.CardId, handsOff.Value.HeldElsewhere));
        Expect.Equal((other, true, false), (free.Value.BoardId, free.Value.Changed, free.Value.HeldElsewhere));
    }

    [Fact]
    public async Task Upsert_card_still_updates_its_own_card_when_that_holds_the_evidence()
    {
        var (port, _) = await Create();
        var board = (await port.CreateBoard(new BoardToCreate("Own"), Token)).Value.BoardId;
        var card = new BoardCardToUpsert(board, "First title", LocalKey: "theme-2", Evidence: "/state/research/own.md");

        var first = await port.UpsertCard(card, Token);
        _ = await port.LinkCard(new BoardCardToLink(first.Value.CardId, BoardCardLinkKind.Evidence, "/state/research/own.md"), Token);
        var renamed = await port.UpsertCard(card with { Title = "Second title" }, Token);
        var noKey = await port.UpsertCard(card with { LocalKey = null }, Token);
        var badEvidence = await port.UpsertCard(card with { Evidence = "two\nlines" }, Token);

        Expect.Equal((first.Value.CardId, true, false), (renamed.Value.CardId, renamed.Value.Changed, renamed.Value.HeldElsewhere));
        Expect.Equal(SindriErrors.InvalidInput.Code, noKey.Error.Code);
        Expect.Equal(SindriErrors.InvalidInput.Code, badEvidence.Error.Code);
    }

    [Fact]
    public async Task Move_card_changes_the_column_once_and_refuses_an_unknown_card_or_column()
    {
        var (port, _) = await Create();
        var board = (await port.CreateBoard(new BoardToCreate("Move Board"), Token)).Value.BoardId;
        var card = (await port.UpsertCard(new BoardCardToUpsert(board, "Next up", Column: "To Do", LocalKey: "move-1"), Token)).Value.CardId;

        var moved = await port.MoveCard(new BoardCardToMove(card, "in progress"), Token);
        var again = await port.MoveCard(new BoardCardToMove(card, "In Progress"), Token);
        var noColumn = await port.MoveCard(new BoardCardToMove(card, "Nowhere"), Token);
        var noCard = await port.MoveCard(new BoardCardToMove(BoardCardId.From("crd_0000000000000000"), "In Progress"), Token);

        Expect.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : "expected success");
        Expect.Equal((card, "In Progress", 2L, true), (moved.Value.CardId, moved.Value.Column, moved.Value.Version, moved.Value.Changed));
        Expect.Equal(("In Progress", 2L, false), (again.Value.Column, again.Value.Version, again.Value.Changed));
        Expect.Equal(SindriErrors.InvalidInput.Code, noColumn.Error.Code);
        Expect.Equal(SindriErrors.CardNotFound.Code, noCard.Error.Code);
    }

    [Fact]
    public async Task Move_card_refuses_a_hands_off_card_with_snd_board_003()
    {
        var (port, markHandsOff) = await Create();
        var board = (await port.CreateBoard(new BoardToCreate("Move Gate Board"), Token)).Value.BoardId;
        var card = (await port.UpsertCard(new BoardCardToUpsert(board, "Mine", LocalKey: "move-2"), Token)).Value.CardId;
        await markHandsOff(card);

        var blocked = await port.MoveCard(new BoardCardToMove(card, "In Progress"), Token);

        Expect.True(blocked.IsError, "expected SND-BOARD-003");
        Expect.Equal(SindriErrors.CardHandsOff.Code, blocked.Error.Code);
    }
}
