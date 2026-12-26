using Aw.Kernel;
using Aw.Sindri.Core.Graph.Guards;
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
    internal async ValueTask<Result<string?>> Other((BoardCardId Card, WorkflowRunId Run) by, CancellationToken cancellationToken)
    {
        var open = await runs.InFlight(cancellationToken).ConfigureAwait(false);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (open.IsError || listed.IsError)
        {
            return open.IsError ? open.Error : listed.Error;
        }

        var other = OtherOf(listed.Value, Others(open.Value, by), by.Card);
        return Results.Success(other is null ? null : CallDepth.SlugOf(other));
    }

    // the run whose agent is in the way, among these other runs of the card
    private string? OtherOf(IReadOnlyList<LaunchRow> launches, HashSet<WorkflowRunId> others, BoardCardId card)
    {
        // why: a start that is on record counts too, because a restart forgets the seat
        var on = launches.FirstOrDefault(l => (l.Live || LaunchRules.InFlight(l, proof.Now)) && others.Any(r => string.Equals(r.Value, l.Step.Run, StringComparison.Ordinal)));
        // why: an agent that was just let in is in no view yet, so the seat remembers it
        return on?.Step.Run ?? (seats.Of(card) is { } seat && others.Contains(seat.Run) && OnItsWay(launches, seat.Launch) ? seat.Run.Value : null);
    }

    // why: a run that started this one waits for it, so this one does not wait for its agents
    private static HashSet<WorkflowRunId> Others(IReadOnlyList<WorkflowRun> open, (BoardCardId Card, WorkflowRunId Run) by)
    {
        var chain = Chain(open, by.Run);
        return [.. open.Where(r => !chain.Contains(r.Id.Value) && CardBoundRun.CardOf(r.Trigger) == by.Card).Select(static r => r.Id)];
    }

    // the run and the open runs that started it
    private static HashSet<string> Chain(IReadOnlyList<WorkflowRun> open, WorkflowRunId run)
    {
        var chain = new HashSet<string>(StringComparer.Ordinal);
        for (var next = run.Value; next is not null && chain.Add(next);)
        {
            next = CardBoundRun.StartedBy(open.FirstOrDefault(r => string.Equals(r.Id.Value, next, StringComparison.Ordinal))?.Trigger);
        }

        return chain;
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
