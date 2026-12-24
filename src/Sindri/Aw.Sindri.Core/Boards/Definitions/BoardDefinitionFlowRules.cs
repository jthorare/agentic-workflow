using System.Globalization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>What a live board refuses when the stages and bindings are saved on it one by one: a circle of columns, and two with one binding id.</summary>
internal static class BoardDefinitionFlowRules
{
    public static string? Wrong(BoardDefinition board)
    {
        Move[] moves =
        [
            .. (board.Stages ?? []).Select(static (s, i) => new Move(Name("stage", i), s.Column, BoardBindingRules.EventEnter, s.Workflow, Action: null, s.Then, s.Paused)),
            .. (board.Bindings ?? []).Select(static (b, i) => new Move(Name("binding", i), b.Column, b.On, b.Workflow, b.Action, b.Then, b.Paused)),
        ];
        return OwnColumn(moves) ?? Twice(BoardId.From(board.Key), moves) ?? Circle(moves);
    }

    // why: BoardBindingRules refuses it at every save, paused or not
    private static string? OwnColumn(Move[] moves) =>
        Array.Find(moves, static m => string.Equals(m.Event, BoardBindingRules.EventEnter, StringComparison.Ordinal) && string.Equals(m.Column, m.Then, StringComparison.OrdinalIgnoreCase)) is { } move
            ? move.Place + ": 'then' is its own 'column', so entering it would start it again"
            : null;

    private static string? Twice(BoardId board, Move[] moves)
    {
        var seen = new Dictionary<BoardBindingId, string>();
        foreach (var move in moves)
        {
            var id = BoardBindingRules.IdFor(board, move.Column, move.Event, move.Workflow, move.Action);
            if (!seen.TryAdd(id, move.Place))
            {
                return $"{seen[id]} and {move.Place} have the same column, event, workflow and action; a board keeps only one of them";
            }
        }

        return null;
    }

    // why: as on a live board, a paused one does not count and a filter does not break a circle
    private static string? Circle(Move[] moves) =>
        BoardBindingCircles.Among(moves.Where(static m => m is { Paused: false, Then: not null }).Select(static m => (m.Place, m.Column, m.Event, m.Then ?? string.Empty))) is { } circle
            ? string.Join(" and ", circle) + " send a card round: with Auto-move it would go round for ever"
            : null;

    private static string Name(string kind, int index) => string.Create(CultureInfo.InvariantCulture, $"{kind} {index + 1}");

    private sealed record Move(string Place, string Column, string Event, string Workflow, string? Action, string? Then, bool Paused);
}
