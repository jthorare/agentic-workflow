using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>A card never has two agents (issue 6086): a workflow step on a card asks before its agent starts.</summary>
public interface ICardStepSeat
{
    /// <summary>Clears the card for the step's agent: the card's own agent is stopped at the end of its turn, and its conversation is kept.</summary>
    /// <param name="run">The step's run.</param>
    /// <param name="step">The launch the step asks for.</param>
    /// <param name="cancellationToken">Cancels the reads and the stop.</param>
    /// <returns>Null when the step may start: also for a run with no card and a test run. Else the sentence the step waits with, to ask again later.</returns>
    public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken);

    /// <summary><see cref="Claim"/> for a step that a timer resumes, whose caller holds the card's lock already.</summary>
    /// <param name="run">The step's run.</param>
    /// <param name="step">The launch the step asks for.</param>
    /// <param name="cancellationToken">Cancels the reads and the stop.</param>
    /// <returns>As <see cref="Claim"/>.</returns>
    public ValueTask<Result<string?>> ClaimHeld(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken);

    /// <summary>Frees the seat that a claim took for a launch that did not start.</summary>
    /// <param name="step">The launch.</param>
    public void Release(LaunchId step);
}
