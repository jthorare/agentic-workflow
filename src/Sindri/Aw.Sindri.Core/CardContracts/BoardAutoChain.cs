using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// The stop of a card that moves on its own (issue 5567). A chain starts at a person's last move and holds every column that anything but a person moved the card
/// into since. A card enters a column at most once in one chain, or as often as the column's rule says (<see cref="BoardBindingRow.MaxAutoEntries"/>), so two bindings
/// (or a binding and a workflow that moves the card itself) that point at each other can't start workflows for ever.
/// </summary>
public static class BoardAutoChain
{
    /// <summary>The most entries a rule may allow its column.</summary>
    public const int MostEntries = 5;

    /// <summary>Whether the card already entered <paramref name="column"/> on its own since a person last moved it: <see cref="Stops(IEnumerable{BoardCardHistoryRow}, string, bool, int)"/> with one entry.</summary>
    /// <param name="history">The card's history lines, in any order.</param>
    /// <param name="column">The column it is about to enter, or just entered.</param>
    /// <param name="entered">True when the newest move in <paramref name="history"/> is the entry being looked at, so it doesn't count against itself.</param>
    /// <returns>True when the chain stops here.</returns>
    public static bool Stops(IEnumerable<BoardCardHistoryRow> history, string column, bool entered) => Stops(history, column, entered, maxEntries: 1);

    /// <summary>Whether the card already entered <paramref name="column"/> on its own as often as it may since a person last moved it.</summary>
    /// <param name="history">The card's history lines, in any order.</param>
    /// <param name="column">The column it is about to enter, or just entered.</param>
    /// <param name="entered">True when the newest move in <paramref name="history"/> is the entry being looked at, so it doesn't count against itself.</param>
    /// <param name="maxEntries">How many times the card may enter the column on its own; 1 or more.</param>
    /// <returns>True when the chain stops here.</returns>
    public static bool Stops(IEnumerable<BoardCardHistoryRow> history, string column, bool entered, int maxEntries)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEntries, 1);
        var moves = history.Where(static l => l is { Column: not null, Change: BoardCardChange.Added or BoardCardChange.Moved or BoardCardChange.Reopened }).OrderByDescending(static l => l.Sequence);
        var chain = moves.TakeWhile(static l => l.Change != BoardCardChange.Added && !IsPerson(l.Actor)).ToList();
        return chain.Skip(entered ? 1 : 0).Where(l => string.Equals(l.Column, column, StringComparison.OrdinalIgnoreCase)).Skip(maxEntries - 1).Any();
    }

    /// <summary>How many times a card may enter <paramref name="column"/> on its own in one chain: the highest number among the column's 'enter' rules that are on, else once.</summary>
    /// <param name="bindings">The board's bindings.</param>
    /// <param name="column">The column.</param>
    /// <returns>The number, 1 or more.</returns>
    public static int MaxEntries(IEnumerable<BoardBindingRow> bindings, string column)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        return bindings
            .Where(b => b is { Paused: false, Disabled: false }
                && string.Equals(b.Event, Events.BoardTrigger.EventEnter, StringComparison.Ordinal)
                && string.Equals(b.Column, column, StringComparison.OrdinalIgnoreCase))
            .Select(static b => b.MaxAutoEntries ?? 1)
            .Append(1)
            .Max();
    }

    /// <summary>Whether a person is behind <paramref name="actor"/>.</summary>
    /// <param name="actor">The recorded actor ('human:ui', 'remote:dev_...', 'session:mcp', 'service:host').</param>
    /// <returns>True for a human, at the computer or on a paired device.</returns>
    public static bool IsPerson(string actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.StartsWith(CallerContext.HumanPrefix, StringComparison.Ordinal)
            || actor.StartsWith(CallerContext.RemoteDevicePrefix, StringComparison.Ordinal);   // the owner on a paired phone
    }
}
