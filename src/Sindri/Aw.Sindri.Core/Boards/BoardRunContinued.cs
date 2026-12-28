using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// What the board numbers read of the event 'workflow.run.continued', which the engine writes once a lost run is continued (seam "What linux adds", docs/teams/linux/seams.md).
/// It is not on main yet: until then no such event exists and the numbers say "not measured".
/// </summary>
/// <param name="RunId">The continued run.</param>
/// <param name="By">'person' or 'sindri'.</param>
public sealed record BoardRunContinued(WorkflowRunId RunId, string By)
{
    /// <summary>The event's type.</summary>
    public const string Type = "workflow.run.continued";
}
