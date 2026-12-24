using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// The decisions about one card (issue 5247), with no I/O: what an upsert records, who holds a link's target, where a reopened card goes and which PR a revert PR reverts.
/// The writer and the projection both ask <see cref="Holder"/>, so a link two writers raced for folds the same way it was refused.
/// </summary>
public static class BoardCardRules
{
    /// <summary>The longest card title.</summary>
    public const int MaxTitle = 300;

    /// <summary>The longest reopen reason and link note.</summary>
    public const int MaxNote = 300;

    /// <summary>The longest display workspace name on a Linear card source.</summary>
    public const int MaxWorkspace = 100;

    private const string InProgress = "In Progress";

    /// <summary>One line of text a card stores: a title, a reason, a note, a column.</summary>
    /// <param name="typed">What was sent.</param>
    /// <param name="max">The most characters.</param>
    /// <returns>The text with the outer spaces dropped; null when it is empty, too long or holds a control character.</returns>
    public static string? Line(string? typed, int max)
    {
        var text = typed?.Trim();
        return text is { Length: > 0 } && text.Length <= max && !text.Any(char.IsControl) ? text : null;
    }

    /// <summary>Validates and normalizes an optional Linear workspace name: null or whitespace-only becomes null; control characters or names over <see cref="MaxWorkspace"/> fail.</summary>
    /// <param name="workspace">The workspace text sent, or null.</param>
    /// <param name="clean">The trimmed workspace name, or null when omitted or whitespace-only.</param>
    /// <returns>True when valid; false when it contains a control character or exceeds <see cref="MaxWorkspace"/>.</returns>
    public static bool TryWorkspace(string? workspace, out string? clean)
    {
        clean = null;
        if (workspace is null)
        {
            return true;
        }

        if (workspace.Any(char.IsControl))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(workspace))
        {
            return true;
        }

        clean = Line(workspace, MaxWorkspace);
        return clean is not null;
    }

    /// <summary>What an upsert changes on a card that exists: only its title and its issue key, and only when one of them differs.</summary>
    /// <param name="card">The card as the views hold it.</param>
    /// <param name="title">The title sent.</param>
    /// <param name="issueKey">The issue key sent; null keeps the card's.</param>
    /// <returns>The 'board.card.updated' payload, at the card's own version (a title or key edit does not bump it); null when nothing differs. The column, the hands-off flag, the primary PR and the links are never touched.</returns>
    public static BoardCardUpdated? Update(BoardCardRow card, string title, string? issueKey)
    {
        ArgumentNullException.ThrowIfNull(card);
        var key = issueKey ?? card.IssueKey;
        return string.Equals(card.Title, title, StringComparison.Ordinal) && string.Equals(card.IssueKey, key, StringComparison.Ordinal)
            ? null
            : new BoardCardUpdated(card.Id, title, key, card.Version);
    }

    /// <summary>The card that holds a target another card asks for.</summary>
    /// <param name="card">The card that asks.</param>
    /// <param name="lines">The history lines that name the target, of any card.</param>
    /// <param name="cards">The cards of those lines, by id; a card that was removed is absent.</param>
    /// <param name="before">Only lines recorded before this sequence count; <see cref="long.MaxValue"/> for all.</param>
    /// <returns>
    /// The first other card that holds the target and is not the same work; null when the target is free. The same work on another board (the same source) may share a link:
    /// it is one piece of work shown twice, not two cards to merge.
    /// </returns>
    public static BoardCardId? Holder(BoardCardRow card, IEnumerable<BoardCardHistoryRow> lines, IReadOnlyDictionary<string, BoardCardRow> cards, long before)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(cards);
        foreach (var line in lines.Where(l => l.IsHold() && l.Card != card.Id && l.Sequence < before).OrderBy(static l => l.Sequence))
        {
            if (cards.TryGetValue(line.Card.Value, out var other) && !(card.Source?.Same(other.Source) ?? false))
            {
                return other.Id;
            }
        }

        return null;
    }

    /// <summary>The board's column a move names.</summary>
    /// <param name="columns">The board's columns, left to right.</param>
    /// <param name="wanted">The column as typed.</param>
    /// <returns>The column as the board spells it (the match ignores case and outer spaces); null when the board has no such column.</returns>
    public static string? Column(IReadOnlyList<string> columns, string? wanted)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var typed = wanted?.Trim();
        return columns.FirstOrDefault(c => string.Equals(c, typed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The column a reopened card goes to.</summary>
    /// <param name="columns">The board's columns, left to right.</param>
    /// <param name="current">The card's column.</param>
    /// <returns>
    /// 'In Progress' when the board has it, else the first column, when the card sits in the board's last column (where finished work ends up); the card's own column otherwise:
    /// work that never reached the last column is still where it was.
    /// </returns>
    public static string ReopenColumn(IReadOnlyList<string> columns, string current)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Count < 2 || !string.Equals(columns[^1], current, StringComparison.Ordinal))
        {
            return current;
        }

        return columns.FirstOrDefault(static c => string.Equals(c, InProgress, StringComparison.OrdinalIgnoreCase)) ?? columns[0];
    }

    /// <summary>The PR a revert PR reverts, read from its head branch.</summary>
    /// <param name="repo">The repo of the revert PR, 'owner/name'.</param>
    /// <param name="headRef">Its head branch. GitHub's Revert button names it 'revert-&lt;number&gt;-&lt;branch&gt;'.</param>
    /// <returns>The reverted PR ('owner/name#42'); null when the branch is not of that form. A revert pushed with no PR, or from a branch named by hand, can't be read here.</returns>
    public static string? RevertedPr(string repo, string? headRef)
    {
        ArgumentNullException.ThrowIfNull(repo);
        const string Prefix = "revert-";
        if (headRef is null || !headRef.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = headRef.AsSpan(Prefix.Length);
        var dash = rest.IndexOf('-');
        return dash > 0 && int.TryParse(rest[..dash], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number > 0
            ? BoardPr.Format(repo, number)
            : null;
    }
}
