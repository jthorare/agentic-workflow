namespace Aw.Meta.Features.LaneModel;

/// <summary>
/// Finds Claude Code's answer to /model in a pane capture. Claude Code 2.1.339 prints the model's display name, not the id you typed:
/// "❯ /model claude-opus-5-5" then "  ⎿  Set model to Opus 5.5 and saved as your default for new sessions".
/// </summary>
internal static class ModelConfirmation
{
    private const string Prefix = "Set model to ";

    /// <summary>The confirmation of the switch just typed, or null. A confirmation line of an earlier switch still on screen is not one.</summary>
    /// <param name="before">The pane before the line was typed.</param>
    /// <param name="after">The pane now.</param>
    /// <param name="line">The line that was typed ("/model claude-opus-5-5").</param>
    /// <returns>The confirmation line, trimmed; null when there is no new one.</returns>
    internal static string? Find(string before, string after, string line)
    {
        var lines = after.Split('\n');
        var echo = Array.FindLastIndex(lines, l => string.Equals(Clean(l), line, StringComparison.Ordinal));
        if (echo >= 0 && lines.Skip(echo + 1).FirstOrDefault(IsConfirmation) is { } answered)
        {
            return Clean(answered);
        }

        // The echo can have scrolled away: then a confirmation counts only when there are more of them than before.
        var all = lines.Where(IsConfirmation).ToList();
        var earlier = before.Split('\n').Count(IsConfirmation);
        return all.Count > earlier ? Clean(all[^1]) : null;
    }

    private static bool IsConfirmation(string line) => Clean(line).StartsWith(Prefix, StringComparison.Ordinal);

    // Claude Code pads with no-break spaces: every white-space character, not only ' ', is trimmed and each run reads as one space.
    private static string Clean(string line) => string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimStart('⎿', '❯', ' ');
}
