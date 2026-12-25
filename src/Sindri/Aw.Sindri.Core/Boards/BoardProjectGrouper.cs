using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Core.Boards;

/// <summary>Pure grouping of cards already on a board under their stable Linear project key (issue 5253).</summary>
public static class BoardProjectGrouper
{
    /// <summary>Stored Linear project data older than this window is flagged stale.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    /// <summary>Groups the cards already on <paramref name="board"/> by stable project key with an ungrouped section and reconciled counts.</summary>
    /// <param name="board">The composed board.</param>
    /// <param name="cardProjects">Resolved stable Linear project key ('linear:project/&lt;id&gt;') per stored card id.</param>
    /// <param name="projectFacts">Stored Linear project facts keyed by stable project key.</param>
    /// <param name="linearFreshness">Stored Linear sync freshness, or null when unavailable.</param>
    /// <param name="now">Current UTC time for staleness checks.</param>
    /// <returns>The board with <see cref="ComposedBoard.ProjectGroups"/> populated.</returns>
    public static ComposedBoard Apply(
        ComposedBoard board,
        IReadOnlyDictionary<BoardCardId, string> cardProjects,
        IReadOnlyDictionary<string, LinearProjectFact> projectFacts,
        ProjectSourceFreshness? linearFreshness,
        DateTimeOffset now) =>
        throw new NotSupportedException("red: #5253");
}
