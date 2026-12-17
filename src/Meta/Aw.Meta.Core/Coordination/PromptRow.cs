namespace Aw.Meta.Core.Coordination;

/// <summary>Finds a Claude session's input box in a pane capture.</summary>
internal static class PromptRow
{
    private const string Placeholder = "Try \"";

    /// <summary>The index of the input box's prompt row. The box is framed: a rule above its prompt row and a rule below. A list under the box (background agents) has a selector row starting with the mark too, with no rule above it. With no framed row, the last row starting with the mark.</summary>
    /// <param name="lines">The pane's lines.</param>
    /// <returns>The index, or -1 when no line starts with the prompt mark.</returns>
    internal static int Find(string[] lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        for (var i = lines.Length - 1; i > 0; i--)
        {
            if (lines[i].StartsWith('❯') && lines[i - 1].StartsWith('─'))
            {
                return i;
            }
        }

        return Array.FindLastIndex(lines, static l => l.StartsWith('❯'));
    }

    /// <summary>Whether the input box is empty. Claude shows a placeholder ("Try ...") in an empty box.</summary>
    /// <param name="text">What the box shows after the prompt mark.</param>
    /// <returns>True when nothing is typed in it.</returns>
    internal static bool IsEmpty(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var typed = text.Trim();
        return typed.Length == 0 || typed.StartsWith(Placeholder, StringComparison.Ordinal);
    }
}
