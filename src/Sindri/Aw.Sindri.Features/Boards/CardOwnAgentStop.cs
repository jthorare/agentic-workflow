using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Ends one launch of the card's own agent for a step that waits: at the end of its turn, or after <see cref="Longest"/>. Its conversation is kept.
/// Nothing is stored: a restart asks again.
/// </summary>
internal sealed class CardOwnAgentStop(CardAgentProof proof, ICardWakes wakes, ILaunchFiles files, ILauncher launcher, CardStepWaits waits)
{
    /// <summary>How long a turn may still take before the agent is stopped.</summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    /// <summary>The sentence the step waits with, or null when this launch is in the way no more.</summary>
    internal async ValueTask<Result<string?>> Waits((BoardCardId Card, LaunchId Step) by, LaunchId launch, LaunchRow? row, CancellationToken cancellationToken)
    {
        if (row is null || LaunchRules.InFlight(row, proof.Now))
        {
            return Sentence(CardWaits.Starting);
        }

        if (row.State == LaunchState.Failed || !row.StartedProcess || proof.Over(row))
        {
            return Sentence(sentence: null);
        }

        var busy = row.Live ? await Busy(by, launch, cancellationToken).ConfigureAwait(false) : Sentence(sentence: null);
        if (busy.IsError || busy.Value is not null)
        {
            return busy;
        }

        // why: a stop that succeeds is the proof that the agent is gone; it also ends one that was ended as idle and may still run
        var stopped = await launcher.Stop(launch, cancellationToken).ConfigureAwait(false);
        return Sentence(stopped.IsError ? CardWaits.Stopping : null);
    }

    /// <summary>Forgets how long the step waited.</summary>
    internal void Over(LaunchId step) => waits.Over(step);

    private static Result<string?> Sentence(string? sentence) => Results.Success(sentence);

    // why: a running agent keeps its turn for a while, and a terminal a person holds is never closed under them
    private async ValueTask<Result<string?>> Busy((BoardCardId Card, LaunchId Step) by, LaunchId launch, CancellationToken cancellationToken)
    {
        if (files.TakenOver(launch))
        {
            return Sentence(CardWaits.Held);
        }

        var open = await wakes.Open(by.Card, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var ended = files.ReportsTurnEnds(launch) && (files.TurnEndedAt(launch) ?? files.TurnFailedAt(launch)) is not null
            && !open.Value.Any(static w => w.State == CardWakeState.Dispatched);
        return Sentence(ended || proof.Now - waits.Since(by.Step, proof.Now) >= Longest ? null : CardWaits.Turn);
    }
}
