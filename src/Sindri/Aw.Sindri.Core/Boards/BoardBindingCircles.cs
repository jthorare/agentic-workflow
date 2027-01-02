using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Finds the circles that a board's column bindings form (issue 5567, SND-BOARD-008). With Auto-move on, a card that goes from one column to another starts the workflows
/// that watch it enter the second or leave the first, and each can send it on to its outcome column. A circle is a chain of such moves that comes back to the same move. One whose every column has a
/// limit above one (<see cref="BoardBindingRow.MaxAutoEntries"/>) is a loop somebody asked for, with a count, and is no circle here.
/// </summary>
public static class BoardBindingCircles
{
    /// <summary>The circle a binding would close. Paused and disabled bindings don't count; switching one back on checks again.</summary>
    /// <param name="bindings">The board's bindings.</param>
    /// <param name="self">The binding being saved or switched on; its stored row is left out.</param>
    /// <param name="draft">Its column, event, outcome column and limit.</param>
    /// <returns>The columns in order, the first one again at the end; null when there is no circle.</returns>
    public static IReadOnlyList<string>? Find(IEnumerable<BoardBindingRow> bindings, BoardBindingId self, BoardBindingDraft draft)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(draft);
        if (draft is not { Column: { } column, Event: { } eventKind, OutcomeDestination: { Length: > 0 } destination } || string.Equals(eventKind, BoardBindingRules.EventAction, StringComparison.Ordinal))
        {
            return null;   // it moves no card, or a person starts it and never a move
        }

        var others = bindings.Where(b => b.Id != self).ToList();
        var counted = Counted(others);
        if (draft.MaxAutoEntries > 1)
        {
            _ = counted.Add(column);
        }

        var step = new Step(self.Value, string.Empty, column, IsExit(eventKind), destination);
        return Round(step, [step, .. Steps(others)], counted)?.Columns;
    }

    /// <summary>A circle among moves that are not saved yet (a shared board's file): the same walk as <see cref="Find"/>.</summary>
    /// <param name="moves">Each move's name, column, event and outcome column.</param>
    /// <returns>The names of the moves that form a circle; null when there is none.</returns>
    internal static IReadOnlyList<string>? Among(IEnumerable<(string Name, string Column, string EventKind, string Destination)> moves)
    {
        List<Step> steps = [.. moves
            .Where(static m => !string.Equals(m.EventKind, BoardBindingRules.EventAction, StringComparison.Ordinal))
            .Select(static m => new Step(m.Name, string.Empty, m.Column, IsExit(m.EventKind), m.Destination))];
        return steps.Select(s => Round(s, steps, [])).FirstOrDefault(static c => c is not null) is { } circle
            ? [.. circle.Steps.Select(static s => s.Id).Distinct(StringComparer.Ordinal)]
            : null;
    }

    /// <summary>One sentence for each circle that the board's active bindings already form. A save refuses a new one, so these were saved before the check existed.</summary>
    /// <param name="bindings">The board's bindings.</param>
    /// <returns>The sentences; empty when there is no circle.</returns>
    public static IReadOnlyList<string> Sentences(IEnumerable<BoardBindingRow> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        var rows = bindings.OrderBy(static b => b.Id.Value, StringComparer.Ordinal).ToList();
        var steps = Steps(rows);
        var counted = Counted(rows);
        return [.. steps
            .Select(s => Round(s, steps, counted))
            .OfType<Circle>()
            .DistinctBy(static c => string.Join('\n', c.Steps.Select(static s => s.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)), StringComparer.Ordinal)
            .Select(static c => $"{string.Join(" -> ", c.Columns)}: {string.Join(" and ", c.Steps.Distinct().Select(static s => s.Text))} send a card round. It stops when it comes back to a column. Pause one of them to end the circle.")];
    }

    private static List<Step> Steps(IEnumerable<BoardBindingRow> bindings) =>
        [.. bindings
            .Where(static b => b is { Paused: false, Disabled: false } && (b.Workflow is not null || b.Skills is { Count: > 0 }) && !string.Equals(b.Event, BoardBindingRules.EventAction, StringComparison.Ordinal))
            .SelectMany(static b => ColumnOutcomes.Destinations(b.OutcomeDestination, b.OutcomeRoutes, b.Workflow is not null)
                .Select(to => new Step(b.Id.Value, b.Workflow?.Value ?? string.Join(", ", (b.Skills ?? []).Select(static s => s.Skill)), b.Column, IsExit(b.Event), to)))];

    // the columns that let a card in on its own more than once
    private static HashSet<string> Counted(List<BoardBindingRow> bindings) =>
        bindings.Select(static b => b.Column).Where(c => BoardAutoChain.MaxEntries(bindings, c) > 1).ToHashSet(StringComparer.OrdinalIgnoreCase);

    // the shortest circle through 'self'; an exit binding can send the card on from any column that another binding sends it to
    private static Circle? Round(Step self, List<Step> steps, HashSet<string> counted) =>
        (self.Leaves ? steps.Select(static s => s.To).Distinct(StringComparer.OrdinalIgnoreCase).Where(c => !Same(c, self.Column) && !Same(c, self.To)) : [self.Column])
            .Select(at => Round(self, steps, counted, at))
            .FirstOrDefault(static c => c is not null);

    // breadth first over the moves (from, to), from the move 'self' makes out of 'at' until a move makes 'self' fire there again
    private static Circle? Round(Step self, List<Step> steps, HashSet<string> counted, string at)
    {
        // why: a way round that a counted loop also takes is walked twice, so a longer circle behind it with a column that lets the card in once is still found
        var open = new Queue<Circle>([new Circle([at, self.To], [self], !counted.Contains(self.To))]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { $"{at}\n{self.To}\n{!counted.Contains(self.To)}" };
        while (open.TryDequeue(out var path))
        {
            var (from, to) = (path.Columns[^2], path.Columns[^1]);
            // why: a counted loop is no circle, but another rule may take the same move on to a column that lets the card in once, so the walk goes on
            if (path.HasOnce && Same(to, at) && self.Fires(from, to))
            {
                return path;
            }

            foreach (var next in steps.Where(s => s.Fires(from, to)))
            {
                var once = path.HasOnce || !counted.Contains(next.To);
                if (seen.Add($"{to}\n{next.To}\n{once}"))
                {
                    open.Enqueue(new Circle([.. path.Columns, next.To], [.. path.Steps, next], once));
                }
            }
        }

        return null;
    }

    private static bool IsExit(string eventKind) => string.Equals(eventKind, BoardBindingRules.EventExit, StringComparison.Ordinal);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    // HasOnce: one of the columns it enters lets the card in only once
    private sealed record Circle(IReadOnlyList<string> Columns, IReadOnlyList<Step> Steps, bool HasOnce);

    private sealed record Step(string Id, string Workflow, string Column, bool Leaves, string To)
    {
        internal string Text => $"{Workflow} (on {(Leaves ? "exit" : "enter")} of {Column})";

        // whether a card's move starts this binding's workflow, and the workflow then has another column to send the card to
        internal bool Fires(string from, string to) => Same(Column, Leaves ? from : to) && !Same(To, to);
    }
}
