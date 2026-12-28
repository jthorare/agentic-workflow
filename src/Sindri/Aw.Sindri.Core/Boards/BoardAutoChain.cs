using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// The stop of a card that moves on its own (issue 5567). A chain starts at a person's last move and holds every column that anything but a person moved the card
/// into since. A card never enters the same column twice in one chain, so two bindings (or a binding and a workflow that moves the card itself) that point at each
/// other can't start workflows for ever. There is no counter: a chain is at most as long as the board has columns.
/// </summary>
public static class BoardAutoChain
{
    /// <summary>Whether the card already entered <paramref name="column"/> on its own since a person last moved it.</summary>
    /// <param name="history">The card's history lines, in any order.</param>
    /// <param name="column">The column it is about to enter, or just entered.</param>
    /// <param name="entered">True when the newest move in <paramref name="history"/> is the entry being looked at, so it doesn't count against itself.</param>
    /// <returns>True when the chain stops here.</returns>
    public static bool Stops(IEnumerable<BoardCardHistoryRow> history, string column, bool entered)
    {
        ArgumentNullException.ThrowIfNull(history);
        var moves = history.Where(static l => l is { Column: not null, Change: BoardCardChange.Added or BoardCardChange.Moved or BoardCardChange.Reopened }).OrderByDescending(static l => l.Sequence);
        var chain = moves.TakeWhile(static l => l.Change != BoardCardChange.Added && !IsPerson(l.Actor)).ToList();
        return chain.Skip(entered ? 1 : 0).Any(l => string.Equals(l.Column, column, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether the card already entered <paramref name="column"/> on its own as often as it may since a person last moved it.</summary>
    /// <param name="history">The card's history lines, in any order.</param>
    /// <param name="column">The column it is about to enter, or just entered.</param>
    /// <param name="entered">True when the newest move in <paramref name="history"/> is the entry being looked at, so it doesn't count against itself.</param>
    /// <param name="maxEntries">How many times the card may enter the column on its own; 1 or more.</param>
    /// <returns>True when the chain stops here.</returns>
    public static bool Stops(IEnumerable<BoardCardHistoryRow> history, string column, bool entered, int maxEntries)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEntries, 1);
        return Stops(history, column, entered);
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
