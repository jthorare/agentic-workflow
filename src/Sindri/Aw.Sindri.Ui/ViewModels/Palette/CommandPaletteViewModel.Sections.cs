using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>
/// The command palette (<see cref="CommandPaletteViewModel"/>, continued; issue 6088): the rows of cards and agents, the groups of the sources that
/// could not be read, and the card offered under found rows.
/// </summary>
internal sealed partial class CommandPaletteViewModel
{
    // the board's cards, gathered once for each filtering; null until it asks
    private IReadOnlyList<BoardCardViewModel>? _held;

    /// <summary>How many card rows were made, for the test of the work a search does.</summary>
    internal int CardRowsBuilt { get; private set; }

    /// <summary>How many times filtering gathered the board's cards.</summary>
    internal int CardReads { get; private set; }

    private IReadOnlyList<BoardCardViewModel> Held
    {
        get
        {
            if (_held is null)
            {
                CardReads++;
                _held = Cards?.Invoke() ?? [];
            }

            return _held;
        }
    }

    private PaletteEntry CardRow(BoardCardViewModel card, string? board)
    {
        CardRowsBuilt++;
        return PaletteEntry.ForCard(card, board);
    }

    // a session has no board of its own: a card that holds it gives it one, and the step of its run
    private PaletteEntry AgentRow(SessionRowView row)
    {
        var entry = PaletteEntry.ForAgent(row);
        if (Held.FirstOrDefault(card => card.HasSession(row.Ref)) is { } card)
        {
            entry.OnCard(CardBoard?.Invoke(), card, row.State);
        }

        return entry;
    }

    private static string AgentsHeading(string query) => query.Length == 0 ? Labels.PaletteAgentsAtWork : Labels.PaletteAgents;

    // each source that failed stands where its rows would, after the work that was found
    private IReadOnlyList<PaletteSection> WithUnread(IReadOnlyList<PaletteSection> sections, string query)
    {
        var failed = Kept(query)?.Failed ?? [];
        List<PaletteSection> unread = [];
        if (_agentsFailed)
        {
            unread.Add(new(AgentsHeading(query), []) { Note = Labels.PaletteAgentsUnread });
        }

        if (failed.Contains("pull requests", StringComparer.Ordinal))
        {
            unread.Add(new(Labels.PalettePulls, []) { Note = Labels.PalettePullsUnread });
        }

        if (failed.Contains("issues", StringComparer.Ordinal))
        {
            unread.Add(new(Labels.PaletteIssues, []) { Note = Labels.PaletteIssuesUnread });
        }

        if (unread.Count == 0)
        {
            return sections;
        }

        List<PaletteSection> all = [.. sections];
        var after = all.FindLastIndex(static s => s.Entries.Any(static e => e.HasDot));
        all.InsertRange(after < 0 ? all.Count : after + 1, unread);
        return all;
    }

    // the last row under found work, so it moves no other and Enter never lands on it by itself
    private IReadOnlyList<PaletteSection> WithAnotherCard(IReadOnlyList<PaletteSection> sections, string query)
    {
        if (!sections.Any(static s => s.Entries.Any(static e => e.HasDot)) || !IsTitle(query) || Waiting(query) || CardBoard?.Invoke() is not { } board)
        {
            return sections;
        }

        var offer = PaletteEntry.ForAnotherCard(board, Query.Trim());
        List<PaletteSection> all = [.. sections];
        var actions = all.FindIndex(static s => string.Equals(s.Heading, Labels.PaletteActions, StringComparison.Ordinal));
        if (actions < 0)
        {
            all.Add(new(Labels.PaletteActions, [offer]));
        }
        else
        {
            all[actions] = all[actions] with { Entries = [.. all[actions].Entries, offer] };
        }

        return all;
    }

    // the groups that could not be read have no row to select, so their words follow the selection's
    private string Unheard() => string.Concat(Sections.Where(static s => s.HasNote).Select(static s => ". " + s.Note));

    // words, not a number, a key or a link
    private static bool IsTitle(string query)
    {
        var tail = query[(query.LastIndexOf('-') + 1)..].TrimStart('#');
        return query.Length >= FewestLetters && !IsLink(query) && !(tail.Length > 0 && tail.All(char.IsAsciiDigit));
    }
}
