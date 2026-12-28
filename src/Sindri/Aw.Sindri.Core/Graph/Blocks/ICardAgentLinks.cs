using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Puts the agent of a workflow step on the card the run is for (issue 6294): its session, and the branch it works on.</summary>
public interface ICardAgentLinks
{
    /// <summary>
    /// Links the session and the branch. A run with no card and a test run write nothing. A link the card refuses or a failed write is logged; nothing here fails the step.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="start">The step's agent.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    public ValueTask Link(WorkflowRun run, CardAgentStart start, CancellationToken cancellationToken);
}
