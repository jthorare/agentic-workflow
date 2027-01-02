using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Ends one launch of the card's own agent for a step that waits, only when the agent is at rest: never in a turn, never while it asks or is asked
/// something. Whatever can't be told counts as not at rest. Its conversation is kept, and the card's history says why it stopped.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardOwnAgentStop(CardAgentProof proof, CardAgentRest rest, ILaunchStop launcher, ICardWakeHistory history)
{
    /// <summary>The sentence the step waits with, or null when this launch is in the way no more.</summary>
    internal async ValueTask<Result<string?>> Waits((BoardCardId Card, WorkflowRunId Run) by, LaunchId launch, LaunchRow? row, CancellationToken cancellationToken)
    {
        var (stands, sentence) = Standing(row);
        if (stands)
        {
            return Sentence(sentence);
        }

        var busy = await rest.Busy(by.Card, row!, cancellationToken).ConfigureAwait(false);   // why: a missing row stands as starting
        if (busy.IsError || busy.Value is not null)
        {
            return busy;
        }

        // why: a stop that succeeds is the proof that the agent is gone; it also ends one that was ended as idle and may still run
        var stopped = await launcher.Stop(launch, cancellationToken).ConfigureAwait(false);
        if (stopped.IsSuccess && row!.Live)   // why: the same
        {
            _ = await history.RecordStop(by.Card, launch.Value, by.Run.Value, cancellationToken).ConfigureAwait(false);
        }

        return Sentence(stopped.IsError ? CardWaits.Stopping : null);
    }

    // what the row alone says: the agent is starting, or there is none to stop
    private (bool Stands, string? Sentence) Standing(LaunchRow? row)
    {
        if (row is null || LaunchRules.InFlight(row, proof.Now))
        {
            return (true, CardWaits.Starting);
        }

        return (row.State == LaunchState.Failed || !row.StartedProcess || proof.Over(row), null);
    }

    private static Result<string?> Sentence(string? sentence) => Results.Success(sentence);
}
