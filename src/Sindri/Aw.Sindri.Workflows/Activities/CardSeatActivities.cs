using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Temporalio.Activities;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Waits for a card's seat inside one activity, so a long wait adds nothing to the run's history (issue 6086).</summary>
/// <param name="seat">Keeps a card to one agent.</param>
/// <param name="options">How often the seat is asked for.</param>
/// <param name="files">Says that a person took the step over.</param>
internal sealed class CardSeatActivities(ICardStepSeat seat, AgentRuntimeOptions options, ILaunchFiles files)
{
    [Activity("AwaitCardSeat")]
    public async Task AwaitAsync(AgentNodeRef node, string launch)
    {
        ArgumentNullException.ThrowIfNull(node);
        var context = ActivityExecutionContext.Current;
        var id = LaunchId.From(launch);
        try
        {
            await Wait(node, id, context).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            seat.Release(id);   // why: a cancelled wait holds nothing, and its card says it no longer
            throw;
        }
    }

    private async Task Wait(AgentNodeRef node, LaunchId id, ActivityExecutionContext context)
    {
        var cancel = context.CancellationToken;
        while (true)
        {
            // why: the cancel of a taken-over wait arrives with a heartbeat, so this wait looks itself and gives the seat back
            var held = files.TakenOver(id);
            if (!held)
            {
                var claimed = await seat.Claim(node.Run, id, cancel).ConfigureAwait(false);   // the claim takes the card's lock itself
                if (claimed.IsError)
                {
                    throw new InvalidOperationException($"{claimed.Error.Code}: {claimed.Error.Message}");   // the activity retries
                }

                held = files.TakenOver(id);
                if (claimed.Value is null && !held)
                {
                    return;
                }
            }

            if (held)
            {
                seat.Release(id);
            }

            context.Heartbeat();   // why: a serve that died is noticed by the missing heartbeat, and the next one waits on
            await Task.Delay(options.SeatRetry, cancel).ConfigureAwait(false);
        }
    }
}
