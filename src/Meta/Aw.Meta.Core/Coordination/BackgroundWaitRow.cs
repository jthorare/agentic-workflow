using System.Globalization;

namespace Aw.Meta.Core.Coordination;

/// <summary>
/// Reads from a pane capture whether a lane's Claude has ended its turn and waits for background agents. Claude Code's sessions record says
/// "busy" then, as it does in a turn (#5491), and its screen is what differs: the row right above the input box reads
/// "Waiting for N background agent(s) to finish" (seen on Claude Code 2.1.353). In a turn that row is the turn's own.
/// The row is 42 to 44 columns and a pane may be 40 (<see cref="PaneSubmitter.MinPaneWidth"/>), so it is also read when it is split over two rows at
/// a space or cut short, as long as "Waiting for N background agent" is all there. The pane's width is not read, so
/// those two forms count at any width. They were not seen on a live pane.
/// </summary>
internal static class BackgroundWaitRow
{
    private const string Before = "Waiting for ";
    private const string AfterOne = " background agent to finish";
    private const string AfterMany = " background agents to finish";
    private const string Least = " background agent";

    /// <summary>How many background agents the lane waits for at an empty input box.</summary>
    /// <param name="capture">The captured pane text.</param>
    /// <param name="typed">A line the caller typed itself: a box that holds exactly it counts as empty, because its Enter may be lost. Null: only an empty box counts.</param>
    /// <returns>The number, or null when the screen does not show that wait.</returns>
    internal static int? Agents(string capture, string? typed = null)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var lines = capture.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        var prompt = PromptRow.Find(lines);
        if (prompt < 1 || !lines[prompt - 1].StartsWith('─') || !BoxIsEmpty(lines, prompt, typed))
        {
            return null;
        }

        // The row right above the box's frame: an older wait line higher up says nothing about now.
        var above = prompt < 2 ? -1 : Array.FindLastIndex(lines, prompt - 2, prompt - 1, static l => !string.IsNullOrWhiteSpace(l));
        return above < 0 ? null : Count(lines[above], cut: true) ?? Split(lines, above);
    }

    // A narrow pane: the row's start one row up, cut nowhere before "agent", and its end on this row. The two joined must be the whole line.
    private static int? Split(string[] lines, int above) =>
        above > 0 && Count(lines[above - 1], cut: true) is not null ? Count(lines[above - 1].TrimEnd() + " " + lines[above].Trim(), cut: false) : null;

    // The box runs from its prompt row to the next rule; a row under the first one is typed text too.
    private static bool BoxIsEmpty(string[] lines, int prompt, string? typed)
    {
        var box = lines[prompt][1..];
        if (!PromptRow.IsEmpty(box) && (typed is null || !string.Equals(box.Trim(), typed, StringComparison.Ordinal)))
        {
            return false;
        }

        for (var i = prompt + 1; i < lines.Length && !lines[i].StartsWith('─'); i++)
        {
            if (!string.IsNullOrWhiteSpace(lines[i]))
            {
                return false;
            }
        }

        return true;
    }

    // "<mark> Waiting for <n> background agent(s) to finish": the mark is one glyph at the row's start, as Claude Code draws its status row (the glyph changes).
    // The marks of the lane's own output and of an echoed user message are not one: their text could quote the line.
    // `cut`: a row that ends early counts too (a pane narrower than the line), with or without an ellipsis, when it holds the line up to "agent".
    private static int? Count(string row, bool cut)
    {
        if (!HasMark(row) || !row.AsSpan(2).StartsWith(Before, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = row.AsSpan(2 + Before.Length).TrimEnd().TrimEnd('…');
        var digits = rest.IndexOfAnyExceptInRange('0', '9');
        return digits > 0 && Ends(rest[digits..], cut) && int.TryParse(rest[..digits], NumberStyles.None, CultureInfo.InvariantCulture, out var agents) && agents > 0 ? agents : null;
    }

    private static bool Ends(ReadOnlySpan<char> tail, bool cut) => IsStartOf(tail, AfterOne, cut) || IsStartOf(tail, AfterMany, cut);

    // The whole ending, or with `cut` its start from "agent" on.
    private static bool IsStartOf(ReadOnlySpan<char> tail, string whole, bool cut) =>
        whole.AsSpan().StartsWith(tail, StringComparison.Ordinal) && (tail.Length == whole.Length || (cut && tail.Length >= Least.Length));

    private static bool HasMark(string row) => row.Length > 2 && row[1] == ' ' && !char.IsWhiteSpace(row[0]) && row[0] is not ('●' or '⏺' or '❯');
}
