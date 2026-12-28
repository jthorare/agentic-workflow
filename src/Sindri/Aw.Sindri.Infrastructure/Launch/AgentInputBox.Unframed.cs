using System.Text.RegularExpressions;

namespace Aw.Sindri.Infrastructure.Launch;

// Codex sometimes draws its input box without a rule (issue 7040).
internal static partial class AgentInputBox
{
    private const int MaxFooterRows = 3;

    /// <summary>Like <see cref="Holds"/>, also for Codex's box without a rule, which must show exactly the line under the same model as before, or Codex's hint how to queue it.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="before">The screen before the text was typed, when it could be read.</param>
    /// <param name="line">The text that was typed.</param>
    /// <param name="codex">Whether the agent is Codex: only its box comes without a rule.</param>
    /// <returns>Null when no box can be read.</returns>
    internal static bool? Shows(string screen, string? before, string line, bool codex) =>
        Holds(screen, line) ?? (!codex || BoxWithoutRule(screen) is null ? null : IsOurs(screen, before, line));

    // why: a list has the same mark as a box without a rule; only exactly our text (or a long paste's stand-in) over the same model, or the queue hint of a working Codex, is ours
    private static bool IsOurs(string screen, string? before, string typed) =>
        before is not null && BoxWithoutRule(screen) is { } now && BoxWithoutRule(before) is { } then
        && (string.Equals(now.Text, Squeeze(typed), StringComparison.Ordinal) || now.Text.Contains("[Pasted", StringComparison.Ordinal))
        && now.Status.Length > 0 && (string.Equals(now.Status, then.Status, StringComparison.Ordinal) || QueueHint.IsMatch(now.Status));

    // the key is Tab by default and can be changed; a narrow pane leaves "message" out
    [GeneratedRegex(@"^ +[^ ]+( \+ [^ ]+)* to queue( message)?($| {2})", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex QueueHint { get; }

    // why: what was already said has the same mark; a box has only its own wrapped rows and a short footer below it, all indented
    private static (string Text, string Status)? BoxWithoutRule(string screen)
    {
        var rows = screen.Split('\n');
        var start = Array.FindLastIndex(rows, IsPrompt);
        if (start < 0)
        {
            return null;
        }

        var below = rows[(start + 1)..];
        var wrapped = below.TakeWhile(static row => !string.IsNullOrWhiteSpace(row)).Count();
        var footer = below.Skip(wrapped).Where(static row => !string.IsNullOrWhiteSpace(row)).Select(static row => row.TrimEnd()).ToArray();
        if (footer.Length > MaxFooterRows || below.Any(static row => !string.IsNullOrWhiteSpace(row) && !row.StartsWith(' ')))
        {
            return null;
        }

        // why: only the model names the agent's own footer; the rest of that row and the rows under it change by themselves
        return (Squeeze(rows[start][1..] + string.Concat(below.Take(wrapped))), footer.FirstOrDefault()?.Split(" \u00b7 ")[0] ?? string.Empty);
    }
}
