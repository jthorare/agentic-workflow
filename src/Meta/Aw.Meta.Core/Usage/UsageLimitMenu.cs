using System.Text.RegularExpressions;

namespace Aw.Meta.Core.Usage;

/// <summary>
/// Finds the menu Claude Code shows in a lane's pane when a per-model usage limit hits:
/// "What do you want to do?" over "1. Stop and wait for limit to reset", "2. Wait here, then continue automatically at ...", "3. Add funds ...".
/// A line is a choice only when it starts with the number (after the cursor mark), so prose that quotes a choice is not the menu.
/// </summary>
public static partial class UsageLimitMenu
{
    /// <summary>Whether the pane text shows the usage-limit menu.</summary>
    /// <param name="capture">What the pane shows.</param>
    /// <returns>True while the menu is open.</returns>
    public static bool IsShown(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        return Choice.IsMatch(capture);
    }

    [GeneratedRegex(@"^[^\S\r\n]*[❯>]?[^\S\r\n]*\d\.[^\S\r\n]*(?:Stop and wait for limit to reset|Wait here, then continue automatically)", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Choice { get; }
}
