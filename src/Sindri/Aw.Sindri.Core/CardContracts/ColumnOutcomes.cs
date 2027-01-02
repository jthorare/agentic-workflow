using Aw.Kernel;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>The words an agent ends a column's skill with, and the column each one sends the card to.</summary>
public static class ColumnOutcomes
{
    private static readonly (ColumnReport Report, string Word)[] _words =
    [
        (ColumnReport.Done, "done"), (ColumnReport.Findings, "findings"), (ColumnReport.Clean, "clean"), (ColumnReport.Ready, "ready"),
        (ColumnReport.Merged, "merged"), (ColumnReport.Blocked, "blocked"), (ColumnReport.NeedsAnswer, "needs-answer"),
    ];

    /// <summary>Gets every word, in the order a person reads them.</summary>
    public static IReadOnlyList<string> Words { get; } = [.. _words.Select(static w => w.Word)];

    /// <summary>The word of an outcome.</summary>
    /// <param name="report">The outcome.</param>
    /// <returns>Its word.</returns>
    public static string Word(ColumnReport report) => Array.Find(_words, w => w.Report == report).Word ?? "unknown";

    /// <summary>The outcome a word means; case doesn't matter.</summary>
    /// <param name="word">The word.</param>
    /// <returns>The outcome, or null for another word.</returns>
    public static ColumnReport? Read(string? word) =>
        Array.Find(_words, w => string.Equals(w.Word, word?.Trim(), StringComparison.OrdinalIgnoreCase)) is { Word: not null } known ? known.Report : null;

    /// <summary>The column a rule sends the card to when a skill ends with <paramref name="report"/>; 'done' advances to the next skill first when more remain.</summary>
    /// <param name="rule">The column's rule.</param>
    /// <param name="report">What the agent said.</param>
    /// <returns>The column; null when the card stays, which it always does for blocked and needs-answer.</returns>
    public static string? Destination(BoardBindingRow rule, ColumnReport report)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return AsksThePerson(report)
            ? null
            : rule.OutcomeRoutes?.GetValueOrDefault(Word(report)) ?? (report == ColumnReport.Done ? rule.OutcomeDestination : null);
    }

    /// <summary>The words the agent is told to choose from: the ones that lead somewhere, then blocked and needs-answer.</summary>
    /// <param name="rule">The column's rule.</param>
    /// <param name="more">Whether the column has another skill after this one, which 'done' sends.</param>
    /// <returns>The words.</returns>
    public static IReadOnlyList<string> Asked(BoardBindingRow rule, bool more)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var lead = _words.Where(w => (more && w.Report == ColumnReport.Done) || Destination(rule, w.Report) is not null).Select(static w => w.Word).ToList();
        return [.. lead.Count == 0 ? [Word(ColumnReport.Done)] : lead, Word(ColumnReport.Blocked), Word(ColumnReport.NeedsAnswer)];
    }

    /// <summary>Checks a rule's routes against its board and writes them in the board's own spelling.</summary>
    /// <param name="board">The board.</param>
    /// <param name="column">The rule's column.</param>
    /// <param name="routes">The outcome words and their columns.</param>
    /// <returns>The routes, null when none were given, or why they can't be saved.</returns>
    public static Result<IReadOnlyDictionary<string, string>?> Routes(BoardRow board, string column, IReadOnlyDictionary<string, string>? routes)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (routes is null)
        {
            return Results.Success<IReadOnlyDictionary<string, string>?>(value: null);
        }

        var kept = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (word, target) in routes)
        {
            if (Read(word) is not { } report || AsksThePerson(report))
            {
                return SindriErrors.InvalidInput.With($"'{word}' is no outcome that moves a card (use {string.Join(", ", _words.Where(static w => !AsksThePerson(w.Report)).Select(static w => w.Word))}; blocked and needs-answer always leave it); nothing was saved");
            }

            if (CardText.Column(board.Columns, target) is not { } known)
            {
                return SindriErrors.InvalidInput.With($"outcome '{word}' names '{target}', which is not a column on board {board.Id.Value}; nothing was saved");
            }

            if (string.Equals(known, column, StringComparison.OrdinalIgnoreCase))
            {
                return SindriErrors.BoardBindingLoop.With($"outcome '{word}' of '{column}' sends the card to the column it is in");
            }

            if (!kept.TryAdd(Word(report), known))
            {
                return SindriErrors.InvalidInput.With($"outcome '{word}' is there twice; nothing was saved");
            }
        }

        return Results.Success<IReadOnlyDictionary<string, string>?>(kept);
    }

    /// <summary>Every column a rule can send its card to.</summary>
    /// <param name="destination">The default column.</param>
    /// <param name="routes">The columns by outcome.</param>
    /// <param name="runsWorkflow">Whether the rule runs a workflow, whose own 'done' goes to the default column also when a route covers the skills' 'done'.</param>
    /// <returns>The columns, each once.</returns>
    public static IReadOnlyList<string> Destinations(string? destination, IReadOnlyDictionary<string, string>? routes, bool runsWorkflow) =>
        [.. (routes?.Values ?? [])
            .Concat((!runsWorkflow && routes?.ContainsKey(Word(ColumnReport.Done)) == true) || string.IsNullOrEmpty(destination) ? [] : [destination])
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    private static bool AsksThePerson(ColumnReport report) => report is ColumnReport.Blocked or ColumnReport.NeedsAnswer;
}
