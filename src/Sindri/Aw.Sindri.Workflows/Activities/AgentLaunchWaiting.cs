using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// Asks the launcher for a session and waits out a full session cap (SND-LAUNCH-020, a queue condition and not a fault; sandbox spec §6): it asks again every
/// <see cref="AgentRuntimeOptions.SlotRetry"/> until <see cref="AgentRuntimeOptions.SlotSlice"/> ends, recording only that it waits (no outcome).
/// </summary>
/// <param name="launcher">The launcher.</param>
/// <param name="options">How long to wait for a free session slot.</param>
/// <param name="recorder">Records the first wait, so the status can say the Step waits for a slot.</param>
/// <param name="seat">Keeps a card to one agent (issue 6086): a new session of a graph step on a card waits for the card's own; null never waits.</param>
internal sealed class AgentLaunchWaiting(ILauncher launcher, AgentRuntimeOptions options, AgentLaunchRecorder recorder, ICardStepSeat? seat = null)
{
    /// <summary>Launches, asking again while the cap is full.</summary>
    /// <param name="request">The launch.</param>
    /// <param name="cancellationToken">Cancels the launch and the wait.</param>
    /// <returns>The launcher's answer; a resource wait when the slice ended and it still waits.</returns>
    public async Task<LaunchResult?> Launch(LaunchRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await Asked(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            seat?.Release(request.Launch);   // why: a wait that is cancelled holds nothing, and its card says it no longer
            throw;
        }
    }

    private async Task<LaunchResult?> Asked(LaunchRequest request, CancellationToken cancellationToken)
    {
        var waited = TimeSpan.Zero;
        while (true)
        {
            var result = await Seated(request, cancellationToken).ConfigureAwait(false);
            if (result is not FailedLaunch failed || SandboxCodes.KindOf(failed.Error.Code) != LaunchCodeKind.ResourceWait)
            {
                return result;
            }

            await recorder.Waiting(request, failed, cancellationToken).ConfigureAwait(false);   // idempotent: the first wait is the one recorded
            // why: a resume holds the card's lock here, so it does not wait for the seat under it; the workflow waits and asks again
            var onCard = failed.Error.Message.StartsWith(CardWaits.Sentence, StringComparison.Ordinal);
            var pause = onCard ? options.SeatRetry : options.SlotRetry;   // why: the card says the reason, so it is asked for again within seconds
            if (waited + pause > options.SlotSlice || (request.Mode == LaunchMode.Resume && onCard))
            {
                return result;
            }

            await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
            waited += pause;
        }
    }

    // why: a timer's resume is asked for under the card's lock already, so its claim does not take it
    private async Task<LaunchResult?> Seated(LaunchRequest request, CancellationToken cancellationToken)
    {
        if (seat is not null && request.Node is { } node)
        {
            var claimed = request.Mode == LaunchMode.Resume
                ? await seat.ClaimHeld(node.Run, request.Launch, cancellationToken).ConfigureAwait(false)
                : await seat.Claim(node.Run, request.Launch, cancellationToken).ConfigureAwait(false);
            if (claimed.IsError)
            {
                throw new InvalidOperationException($"{claimed.Error.Code}: {claimed.Error.Message}");   // the activity retries
            }

            if (claimed.Value is { } waits)
            {
                return new FailedLaunch(SindriErrors.LaunchSessionWait.With(waits), LaunchStage.Host);
            }
        }

        LaunchResult? result = null;
        try
        {
            return result = await launcher.Launch(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (result is null or FailedLaunch)
            {
                seat?.Release(request.Launch);   // why: an agent that never starts must not keep the card (issue 6086)
            }
        }
    }
}
