using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Where an 'ask_owner' node's question goes: a Needs-you row that waits for an answer.</summary>
public interface IQuestionPort
{
    /// <summary>Writes the question.</summary>
    /// <param name="ask">The question, with its choices, default and deadline.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or why the question could not be written.</returns>
    public ValueTask<Result<Unit>> Post(QuestionAsk ask, CancellationToken cancellationToken);

    /// <summary>Closes the open question of an agent session that was answered in its terminal, so it leaves Needs you and the run page.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The node that asked.</param>
    /// <param name="item">The loop item, or null.</param>
    /// <param name="launch">The session that asked; another session's question stays.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, also when nothing was open.</returns>
    public ValueTask<Result<Unit>> Close(WorkflowRunId run, NodeId node, int? item, LaunchId launch, CancellationToken cancellationToken) => new(Unit.Value);
}
