using System.Globalization;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The cards that were removed from the board and the newest finished ones, each with a way back.</summary>
internal sealed class PastCardsSheet : BoardSheet
{
    /// <summary>How many finished cards are read.</summary>
    internal const int Newest = 25;

    private readonly string _board;

    internal PastCardsSheet(BoardRowView board, BoardSheetPorts ports)
        : base("Removed and finished", ports)
    {
        _board = board.Id;
        Again = new PhoneCommand(Load);
    }

    public IReadOnlyList<PastCard> Removed { get; private set => Set(ref field, value); } = [];

    public IReadOnlyList<PastCard> Finished { get; private set => Set(ref field, value); } = [];

    public string RemovedHead { get; private set => Set(ref field, value); } = "Removed";

    public string FinishedHead { get; private set => Set(ref field, value); } = "Finished";

    /// <summary>Gets a value indicating whether the lists were read.</summary>
    public bool IsRead { get; private set => Set(ref field, value); }

    public PhoneCommand Again { get; }

    internal override Task Load() => Busy(Read);

    private async Task Read()
    {
        var read = await Api.GetBoard(Address, _board, Newest, CancellationToken.None).ConfigureAwait(true);
        if (read.IsError || read.Value.Board is not { } board)
        {
            Problem = read.IsError ? Explain(read.Error) : "That board is no longer available.";
            return;
        }

        (Removed, Finished) = ([.. (board.Removed ?? []).Select(Past)], [.. (board.Finished ?? []).Select(Past)]);
        RemovedHead = string.Create(CultureInfo.InvariantCulture, $"Removed ({Removed.Count})");
        FinishedHead = board.FinishedCount > Finished.Count
            ? string.Create(CultureInfo.InvariantCulture, $"Finished (newest {Finished.Count} of {board.FinishedCount})")
            : string.Create(CultureInfo.InvariantCulture, $"Finished ({Finished.Count})");
        IsRead = true;
    }

    private PastCard Past(BoardCardRowView card) => new(
        BoardText.Clean(card.Title),
        string.Join(" · ", new[] { BoardText.Clean(card.IssueKey), BoardText.Clean(card.PrimaryPr), BoardText.Clean(card.Column) }
            .Where(static t => t.Length > 0)),
        new PhoneCommand(() => Busy(() => Restore(card))));

    private async Task Restore(BoardCardRowView card)
    {
        if (await Send(() => Api.SetBoardCardArchived(Address, card.Id, archived: false, card.Version > 0 ? card.Version : null, CancellationToken.None))
            .ConfigureAwait(true) is null)
        {
            return;
        }

        await Read().ConfigureAwait(true);
        Note = $"{BoardText.Clean(card.Title)} is back on the board.";
    }
}
