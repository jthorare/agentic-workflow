using Aw.Sindri.Core;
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
