using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Who has a card's seat for a workflow step, as far as a message for the card needs it (issue 6086).</summary>
internal sealed class CardSeatHolder(CardStepSeats seats, IViewReader views, IWorkflowRunStore runs, CardAgentProof proof)
{
    internal void Take(BoardCardId card, LaunchId launch, WorkflowRunId run) => seats.Take(card, launch, run);

    /// <summary>Whether the agent of another open run has the card: the parts of one run work side by side, two runs on one card do not.</summary>
    internal async ValueTask<Result<bool>> Other((BoardCardId Card, WorkflowRunId Run) by, CancellationToken cancellationToken)
    {
        var open = await runs.InFlight(cancellationToken).ConfigureAwait(false);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (open.IsError || listed.IsError)
        {
            return open.IsError ? open.Error : listed.Error;
        }

        var others = open.Value.Where(r => r.Id != by.Run && CardBoundRun.CardOf(r.Trigger) == by.Card).Select(static r => r.Id).ToHashSet();
        var live = listed.Value.Any(l => l.Live && others.Any(r => string.Equals(r.Value, l.Step.Run, StringComparison.Ordinal)));
        // why: an agent that was just let in is in no view yet, so the seat remembers it
        return live || (seats.Of(by.Card) is { } seat && others.Contains(seat.Run) && OnItsWay(listed.Value, seat.Launch));
    }

    /// <summary>The launch a step's seat is for while it is not up yet; null when no step's agent is on its way.</summary>
    internal async ValueTask<Result<LaunchId?>> Coming(BoardCardId card, CancellationToken cancellationToken)
    {
        if (seats.Of(card) is not { } seat)
        {
            return Results.Success<LaunchId?>(value: null);
        }

        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var open = await runs.InFlight(cancellationToken).ConfigureAwait(false);
        if (listed.IsError || open.IsError)
        {
            return listed.IsError ? listed.Error : open.Error;
        }

        return open.Value.Any(r => r.Id == seat.Run) && OnItsWay(listed.Value, seat.Launch)
            ? Results.Success<LaunchId?>(seat.Launch)
            : Results.Success<LaunchId?>(value: null);
    }

    private bool OnItsWay(IReadOnlyList<LaunchRow> launches, LaunchId launch) =>
        launches.FirstOrDefault(l => l.Id == launch) is not { } row || LaunchRules.InFlight(row, proof.Now);
}
