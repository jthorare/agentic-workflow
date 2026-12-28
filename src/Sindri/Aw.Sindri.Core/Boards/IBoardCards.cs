using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// The one writer of board cards (port; issue 5247), for the API and for code in this process (a workflow trigger, a poller): every write about the same work lands on the same
/// card. Each write waits for the views to reach the ledger's head, reads the card and decides on what it read; a write that loses a race reads again. Every write that
/// bumps the card's version (a move, the hands-off flag, a reopen, a primary PR) is keyed by the version it moves to, whatever its kind, so of two such writes at one version
/// one is recorded. Nothing here removes a card, a link or a history line.
/// </summary>
public interface IBoardCards
{
    /// <summary>Adds the card of <paramref name="upsert"/>'s source to its board, or updates the title and issue key of the card it already has.</summary>
    /// <param name="upsert">The board, the source and what the card shows.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>
    /// The card as the views will hold it. Two deliveries, also at the same time, give one card. An update never moves the column, the hands-off flag, the primary PR or a link.
    /// SND-BOARD-404 for an unknown board, SND-CLI-003 for a bad title or a column the board doesn't have, SND-CARD-409 when it lost three races in a row.
    /// </returns>
    public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken);

    /// <summary>Links a card to a PR, run, session, branch or piece of evidence; a PR may become the card's primary PR, and the one it replaces stays in the history.</summary>
    /// <param name="link">The card and what to link.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>
    /// The card. Linking what the card already holds writes nothing. SND-CARD-001 when another card holds it (the conflict is recorded on this card, and neither card changes),
    /// SND-CARD-404 for an unknown card, SND-CARD-409 for a stale version.
    /// </returns>
    public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken);

    /// <summary>Reopens a card: the same card, with the reason on it.</summary>
    /// <param name="reopen">The card and why.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The card. A revert PR reopens a card once: a second delivery of the same revert writes nothing. SND-CARD-404, SND-CARD-409 as for a link.</returns>
    public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken);

    /// <summary>Reopens every card that holds a PR another PR reverted.</summary>
    /// <param name="revertedPr">The PR whose change was reverted ('owner/name#42').</param>
    /// <param name="revertPr">The PR that reverted it.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The reopened cards, each linked to the revert PR; empty when no card holds the reverted PR. A hands-off card is left alone: this reopen is automation, and the next call reopens it once hands-off is off.</returns>
    public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken);

    /// <summary>Turns a card's hands-off flag on or off: the same card at the next version. Call it with the card's lock held (<see cref="ICardAutomationGate.Owner"/>).</summary>
    /// <param name="flag">The card and the flag.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The card. A flag the card already has writes nothing. SND-CARD-404 for an unknown card, SND-CARD-409 for a stale version.</returns>
    public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken);

    /// <summary>Records that a card's pull request merged through Sindri. It changes nothing on the card; the history gets one line.</summary>
    /// <param name="merged">The card, the pull request, the head and who allowed it.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, also when this head was already recorded.</returns>
    public ValueTask<Result<Unit>> RecordMerge(BoardCardMerged merged, CancellationToken cancellationToken);

    /// <summary>Records that a merge was asked for and the forge gave no answer. The history gets one line.</summary>
    /// <param name="asked">The card, the pull request, the head and who asked.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, also when this head was already recorded.</returns>
    public ValueTask<Result<Unit>> RecordUnansweredMerge(BoardCardMergeUnanswered asked, CancellationToken cancellationToken);

    /// <summary>Moves a card to another column of its board: the same card at the next version. Call it with the card's lock held (<see cref="ICardAutomationGate"/>).</summary>
    /// <param name="move">The card, the column and who moves it.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>
    /// The card. The column it is already in writes nothing. SND-BOARD-003 for an automated move of a hands-off card (decided on the same read the write is keyed to, so a
    /// hands-off that lands first wins), SND-CLI-003 for a column the board doesn't have, SND-CARD-404, SND-CARD-409 as for a link.
    /// </returns>
    public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken);

    /// <summary>Takes a card off its board by hand or puts it back: the same card at the next version. Call it with the card's lock held (<see cref="ICardAutomationGate.Owner"/>).</summary>
    /// <param name="archiving">The card and which way.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>
    /// The card. A card already where asked writes nothing; putting back works for a card cleanup archived too. SND-CLI-003 to remove a card that is already off the board for another reason, SND-CARD-404, SND-CARD-409 for a stale version.
    /// </returns>
    public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken);

    /// <summary>Reads a card with its links and its history.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The card as the views hold it now (no wait for the ledger's head); null when no card has that id.</returns>
    public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken);
}
