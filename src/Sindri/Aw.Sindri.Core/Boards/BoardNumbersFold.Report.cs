namespace Aw.Sindri.Core.Boards;

/// <summary>The numbers, once every event is in.</summary>
public sealed partial class BoardNumbersFold
{
    /// <summary>The numbers of the period. Call it once, after the last event.</summary>
    /// <param name="named">Whether to name the rescued cards and the repeated steps; the public form doesn't.</param>
    /// <returns>The numbers.</returns>
    public BoardNumbers Numbers(bool named)
    {
        PairCancels();
        foreach (var step in _asked.Keys.Concat(_slot.Keys))
        {
            Waited(step);
        }

        var cards = _cards.Values.Where(static c => c.Active).ToList();
        var finished = cards.Count(c => c.EnteredDone && c.Prs.Overlaps(_merged));
        var open = _asked.Values.Select(from => _now - from);
        var waiting = _slot.Values.Select(from => _now - from);
        return new BoardNumbers(cards.Count, finished, Rescues(cards, named), _continuedRecorded ? _continuedBySindri : null,
            BoardWait.Of([.. _forPerson, .. open]), BoardWait.Of([.. _forMachine, .. waiting]), Repeats(named))
        {
            Proofs = Proofs(cards, named),
        };
    }

    private static BoardRescues Rescues(List<BoardNumbersCard> cards, bool named)
    {
        var rescued = cards.Where(static c => c.Rescues.Count > 0).ToList();
        int With(BoardRescue rescue) => rescued.Count(c => c.Rescues.Contains(rescue));
        IReadOnlyList<BoardRescuedCard> names = named
            ? [.. rescued.Select(static c => new BoardRescuedCard(c.Title, [.. c.Rescues.Order().Select(Word)])).OrderBy(static c => c.Title, StringComparer.Ordinal)]
            : [];
        return new BoardRescues(rescued.Count, With(BoardRescue.StartedAgain), With(BoardRescue.Cancelled), With(BoardRescue.MovedBack), With(BoardRescue.HandsOff), With(BoardRescue.TakenOver), names);
    }

    private static string Word(BoardRescue rescue) => rescue switch
    {
        BoardRescue.StartedAgain => "run started again",
        BoardRescue.Cancelled => "run cancelled",
        BoardRescue.MovedBack => "moved back",
        BoardRescue.HandsOff => "hands-off",
        BoardRescue.TakenOver => "step taken over",
        _ => throw new ArgumentOutOfRangeException(nameof(rescue), rescue, "unknown rescue"),
    };

    private BoardRepeats Repeats(bool named)
    {
        IReadOnlyList<BoardRepeatedStep> steps = named
            ? [.. _repeated.Select(static r => new BoardRepeatedStep(r.Key.Workflow, r.Key.Step, r.Value)).OrderByDescending(static r => r.Times).ThenBy(static r => r.Workflow, StringComparer.Ordinal).ThenBy(static r => r.Step, StringComparer.Ordinal)]
            : [];
        return new BoardRepeats(_repeatedRuns, _afterRestart, steps);
    }
}
