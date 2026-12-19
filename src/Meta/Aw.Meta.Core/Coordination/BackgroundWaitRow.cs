namespace Aw.Meta.Core.Coordination;

/// <summary>
/// Reads from a pane capture whether a lane's Claude has ended its turn and waits for background agents. Claude Code's sessions record says
/// "busy" then, as it does in a turn (#5491), and its screen is what differs: the row right above the input box reads
/// "Waiting for N background agent(s) to finish" (seen on Claude Code 2.1.353). In a turn that row is the turn's own.
/// </summary>
internal static class BackgroundWaitRow
{
    /// <summary>How many background agents the lane waits for at an empty input box.</summary>
    /// <param name="capture">The captured pane text.</param>
    /// <returns>The number, or null when the screen does not show that wait.</returns>
    internal static int? Agents(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        throw new NotSupportedException();
    }
}
