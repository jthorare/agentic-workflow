using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Temporalio.Activities;

namespace Aw.Sindri.Infrastructure.Workflows;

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
        var cancel = context.CancellationToken;
        while (true)
        {
            var claimed = await seat.Claim(node.Run, LaunchId.From(launch), cancel).ConfigureAwait(false);   // the claim takes the card's lock itself
            if (claimed.IsError)
            {
                throw new InvalidOperationException($"{claimed.Error.Code}: {claimed.Error.Message}");   // the activity retries
            }

            if (claimed.Value is null)
            {
                return;
            }

            context.Heartbeat();   // why: a serve that died is noticed by the missing heartbeat, and the next one waits on
            await Task.Delay(options.SeatRetry, cancel).ConfigureAwait(false);
        }
    }
}
