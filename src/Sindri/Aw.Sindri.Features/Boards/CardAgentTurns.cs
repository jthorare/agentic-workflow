using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>The one rule for "the agent's turn is over": the card's state, the limit on agents at a time and the reply queue read it.</summary>
internal static class CardAgentTurns
{
    /// <summary>Whether the agent reports the end of its turns.</summary>
    /// <param name="files">The launches' marker files.</param>
    /// <param name="launch">The agent's launch.</param>
    /// <returns>True after a turn that ended or failed, false in one; null for an agent that reports none.</returns>
    internal static bool? Over(ILaunchSignals files, LaunchId launch) =>
        files.ReportsTurnEnds(launch) ? End(files, launch) is not null : null;

    internal static DateTimeOffset? End(ILaunchSignals files, LaunchId launch) =>
        files.TurnEndedAt(launch) ?? files.TurnFailedAt(launch);
}
