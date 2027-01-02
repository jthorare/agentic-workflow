using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Folds the ledger, oldest first and from its start, into one board's numbers for the period from <c language="text">since</c> to <c language="text">now</c>. Events before the period only teach it what
/// is what (which card is where, which step already ran); only what happened inside the period is counted. A person is one at the computer or on a paired device, never the Mate.
/// </summary>
public sealed partial class BoardNumbersFold
{
    // the actor of a rescue the event doesn't name a caller for, but says a person did
    private const string Person = CallerContext.HumanPrefix;

    private readonly BoardId _board;
    private readonly IReadOnlyList<string> _columns;
    private readonly string? _done;
    private readonly DateTimeOffset _since;
    private readonly DateTimeOffset _now;
    private readonly EventFactory _events;
    private readonly Dictionary<BoardCardId, BoardNumbersCard> _cards = [];
    private readonly HashSet<string> _merged = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<BoardNumbersFold, LedgerEvent, Error?>> _folds;

    /// <summary>A fold for one board.</summary>
    /// <param name="board">The board: its id and its columns, left to right.</param>
    /// <param name="doneColumn">The column that holds finished cards, or null when the board has none.</param>
    /// <param name="since">The period's start.</param>
    /// <param name="now">The period's end.</param>
    /// <param name="events">Reads payloads.</param>
    public BoardNumbersFold(BoardRow board, string? doneColumn, DateTimeOffset since, DateTimeOffset now, EventFactory events)
    {
        ArgumentNullException.ThrowIfNull(board);
        _board = board.Id;
        _columns = board.Columns;
        _done = doneColumn;
        _since = since;
        _now = now;
        _events = events;
        _folds = Folds();
    }

    /// <summary>The event types the fold reads, as a ledger type filter.</summary>
    public const string Types = "board.card.*,board.pr.*,workflow.run.*,workflow.node.*,workflow.question,workflow.answered,command.handled";

    /// <summary>Takes the next event.</summary>
    /// <param name="recorded">The event.</param>
    /// <returns>Why its payload can't be read, or null.</returns>
    public Error? Apply(LedgerEvent recorded)
    {
        ArgumentNullException.ThrowIfNull(recorded);
        return _folds.TryGetValue(recorded.Envelope.Type, out var fold) ? fold(this, recorded) : null;
    }

    private static Dictionary<string, Func<BoardNumbersFold, LedgerEvent, Error?>> Folds()
    {
        var folds = new Dictionary<string, Func<BoardNumbersFold, LedgerEvent, Error?>>(StringComparer.Ordinal);
        CardFolds(folds);
        RunFolds(folds);
        StepFolds(folds);
        return folds;
    }

    private Error? Read<TPayload>(LedgerEvent recorded, Action<TPayload> use)
    {
        var read = _events.Payload<TPayload>(recorded);
        if (read.IsError)
        {
            return read.Error;
        }

        use(read.Value);
        return null;
    }

    private bool Inside(DateTimeOffset at) => at >= _since && at <= _now;

    // why: the Mate acts as 'human:mate', but it is an agent
    private static bool ByPerson(string actor) => BoardAutoChain.IsPerson(actor) && !string.Equals(actor, CallerContext.MateActor, StringComparison.Ordinal);

    // something happened to a card: inside the period it makes the card one of the period's cards
    private void Touch(BoardNumbersCard card, DateTimeOffset at) => card.Active |= Inside(at);

    private void Rescue(BoardNumbersCard card, BoardRescue rescue, string actor, DateTimeOffset at)
    {
        if (ByPerson(actor) && Inside(at))
        {
            _ = card.Rescues.Add(rescue);
            card.Active = true;
        }
    }
}
