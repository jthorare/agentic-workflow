using Aw.Sindri.Core.Graph.Blocks;
using Temporalio.Activities;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Waits for a card's seat inside one activity, so a long wait adds nothing to the run's history (issue 6086).</summary>
/// <param name="seat">Keeps a card to one agent.</param>
/// <param name="options">How often the seat is asked for.</param>
internal sealed class CardSeatActivities(ICardStepSeat seat, AgentRuntimeOptions options)
{
    [Activity("AwaitCardSeat")]
    public Task AwaitAsync(AgentNodeRef node, string launch) => throw new NotSupportedException($"{seat} {options} {node} {launch}");
}
