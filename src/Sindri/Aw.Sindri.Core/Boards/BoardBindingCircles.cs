using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Finds the circles that a board's column bindings form (issue 5567, SND-BOARD-008). With Auto-move on, a card that goes from one column to another starts the workflows
/// that watch it enter the second or leave the first, and each can send it on to its outcome column. A circle is a chain of such moves that comes back to the same move.
/// </summary>
public static class BoardBindingCircles
{
    /// <summary>The circle a binding would close. Paused and disabled bindings don't count; switching one back on checks again.</summary>
    /// <param name="bindings">The board's bindings.</param>
    /// <param name="self">The binding being saved or switched on; its stored row is left out.</param>
    /// <param name="column">Its column.</param>
    /// <param name="eventKind">Its event ('enter', 'exit' or 'action').</param>
    /// <param name="destination">Its outcome column.</param>
    /// <returns>The columns in order, the first one again at the end; null when there is no circle.</returns>
    public static IReadOnlyList<string>? Find(IEnumerable<BoardBindingRow> bindings, BoardBindingId self, string column, string eventKind, string destination)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        if (string.Equals(eventKind, BoardBindingRules.EventAction, StringComparison.Ordinal))
        {
            return null;   // a person starts it, never a move
        }

        var step = new Step(self.Value, string.Empty, column, IsExit(eventKind), destination);
        return Round(step, [step, .. Steps(bindings.Where(b => b.Id != self))])?.Columns;
    }

    /// <summary>A circle among moves that are not saved yet (a shared board's file): the same walk as <see cref="Find"/>.</summary>
    /// <param name="moves">Each move's name, column, event and outcome column.</param>
    /// <returns>The names of the moves that form a circle; null when there is none.</returns>
    internal static IReadOnlyList<string>? Among(IEnumerable<(string Name, string Column, string EventKind, string Destination)> moves)
    {
        List<Step> steps = [.. moves
            .Where(static m => !string.Equals(m.EventKind, BoardBindingRules.EventAction, StringComparison.Ordinal))
            .Select(static m => new Step(m.Name, string.Empty, m.Column, IsExit(m.EventKind), m.Destination))];
        return steps.Select(s => Round(s, steps)).FirstOrDefault(static c => c is not null) is { } circle
            ? [.. circle.Steps.Select(static s => s.Id).Distinct(StringComparer.Ordinal)]
            : null;
    }

    /// <summary>One sentence for each circle that the board's active bindings already form. A save refuses a new one, so these were saved before the check existed.</summary>
    /// <param name="bindings">The board's bindings.</param>
    /// <returns>The sentences; empty when there is no circle.</returns>
    public static IReadOnlyList<string> Sentences(IEnumerable<BoardBindingRow> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        var steps = Steps(bindings.OrderBy(static b => b.Id.Value, StringComparer.Ordinal));
        return [.. steps
            .Select(s => Round(s, steps))
            .OfType<Circle>()
            .DistinctBy(static c => string.Join('\n', c.Steps.Select(static s => s.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)), StringComparer.Ordinal)
            .Select(static c => $"{string.Join(" -> ", c.Columns)}: {string.Join(" and ", c.Steps.Distinct().Select(static s => s.Text))} send a card round. It stops when it comes back to a column. Pause one of them to end the circle.")];
    }

    private static List<Step> Steps(IEnumerable<BoardBindingRow> bindings) =>
        [.. bindings
            .Where(static b => b is { Paused: false, Disabled: false } && (b.Workflow is not null || b.Skills is { Count: > 0 }) && !string.Equals(b.Event, BoardBindingRules.EventAction, StringComparison.Ordinal))
            .SelectMany(static b => ColumnOutcomes.Destinations(b.OutcomeDestination, b.OutcomeRoutes)
                .Select(to => new Step(b.Id.Value, b.Workflow?.Value ?? string.Join(", ", (b.Skills ?? []).Select(static s => s.Skill)), b.Column, IsExit(b.Event), to)))];

    // the shortest circle through 'self'; an exit binding can send the card on from any column that another binding sends it to
    private static Circle? Round(Step self, List<Step> steps) =>
        (self.Leaves ? steps.Select(static s => s.To).Distinct(StringComparer.OrdinalIgnoreCase).Where(c => !Same(c, self.Column) && !Same(c, self.To)) : [self.Column])
            .Select(at => Round(self, steps, at))
            .FirstOrDefault(static c => c is not null);

    // breadth first over the moves (from, to), from the move 'self' makes out of 'at' until a move makes 'self' fire there again
    private static Circle? Round(Step self, List<Step> steps, string at)
    {
        var open = new Queue<Circle>([new Circle([at, self.To], [self])]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { $"{at}\n{self.To}" };
        while (open.TryDequeue(out var path))
        {
            var (from, to) = (path.Columns[^2], path.Columns[^1]);
            if (Same(to, at) && self.Fires(from, to))
            {
                return path;
            }

            foreach (var next in steps.Where(s => s.Fires(from, to) && seen.Add($"{to}\n{s.To}")))
            {
                open.Enqueue(new Circle([.. path.Columns, next.To], [.. path.Steps, next]));
            }
        }

        return null;
    }

    private static bool IsExit(string eventKind) => string.Equals(eventKind, BoardBindingRules.EventExit, StringComparison.Ordinal);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private sealed record Circle(IReadOnlyList<string> Columns, IReadOnlyList<Step> Steps);

    private sealed record Step(string Id, string Workflow, string Column, bool Leaves, string To)
    {
        internal string Text => $"{Workflow} (on {(Leaves ? "exit" : "enter")} of {Column})";

        // whether a card's move starts this binding's workflow, and the workflow then has another column to send the card to
        internal bool Fires(string from, string to) => Same(Column, Leaves ? from : to) && !Same(To, to);
    }
}
