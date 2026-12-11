using System.Text.RegularExpressions;

namespace Aw.Meta.Core.Coordination;

/// <summary>
/// Finds the confirm Claude Code shows after /model in a session with history:
/// "This conversation is cached for the current model. Switching to Opus 5.5 means the full history gets re-read." over
/// "1. Yes, switch to Opus 5.5" and "2. No, go back". The choice line must start with its number (after the cursor mark), so prose that quotes it is not the confirm.
/// </summary>
public static partial class ModelSwitchConfirm
{
    /// <summary>Whether the pane text shows the confirm.</summary>
    /// <param name="capture">What the pane shows.</param>
    /// <returns>True while the confirm is open.</returns>
    public static bool IsShown(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        return capture.Contains("Switching to", StringComparison.Ordinal) && Yes.IsMatch(capture);
    }

    /// <summary>Whether the cursor is on "1. Yes, switch to ...", so Enter accepts the switch.</summary>
    /// <param name="capture">What the pane shows.</param>
    /// <returns>True when Enter would accept the switch.</returns>
    public static bool YesSelected(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        return IsShown(capture) && YesWithCursor.IsMatch(capture);
    }

    [GeneratedRegex(@"^[^\S\r\n]*[❯>]?[^\S\r\n]*1\.[^\S\r\n]*Yes, switch to", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Yes { get; }

    [GeneratedRegex(@"^[^\S\r\n]*[❯>][^\S\r\n]*1\.[^\S\r\n]*Yes, switch to", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex YesWithCursor { get; }
}
