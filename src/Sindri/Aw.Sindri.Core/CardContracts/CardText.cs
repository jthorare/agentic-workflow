namespace Aw.Sindri.Core.CardContracts;

/// <summary>Normalization shared by card identity, column definitions and the board writer.</summary>
public static class CardText
{
    /// <summary>Maximum display workspace length.</summary>
    public const int MaxWorkspace = 100;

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
}
