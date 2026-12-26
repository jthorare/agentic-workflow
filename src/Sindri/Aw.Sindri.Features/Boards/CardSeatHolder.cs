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
    internal void Release(LaunchId launch) => seats.Release(launch);

    internal void Take(BoardCardId card, LaunchId launch, WorkflowRunId run) => seats.Take(card, launch, run);

    /// <summary>
    /// What the step waits for when another step's agent has the card: one of another run, or one of its own run (one seat for each card). Null when none
    /// has it, and then the second value says that the step's run is a tool of an agent of the card. A run waits for no run above it, but for the live agents
    /// of those runs' steps, except the one that asked for it.
    /// </summary>
    internal async ValueTask<Result<(string? Waits, bool Tool)>> Other((BoardCardId Card, WorkflowRunId Run) by, LaunchId step, CancellationToken cancellationToken)
    {
        var open = await runs.InFlight(cancellationToken).ConfigureAwait(false);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (open.IsError || listed.IsError)
        {
            return open.IsError ? open.Error : listed.Error;
        }

        var launches = listed.Value;
        var tool = IsTool(open.Value, by.Run.Value, launches);
        var others = Others(open.Value, by);
        // why: a run by anyone else also waits while an agent's own run is going on
        var other = OtherOf(launches, others, by.Card) ?? Above(launches, open.Value, by)
            ?? (tool ? null : others.Select(static r => r.Value).FirstOrDefault(r => IsTool(open.Value, r, launches)));
        return Results.Success((other is null ? Mine(launches, by, step) : CardWaits.Other(CallDepth.SlugOf(other)), tool));
    }

    private static bool IsTool(IReadOnlyList<WorkflowRun> open, string run, IReadOnlyList<LaunchRow> launches) =>
        CardToolRuns.Is(run, id => TriggerOf(open, id), launches);

    private static string? TriggerOf(IReadOnlyList<WorkflowRun> open, string run) =>
        open.FirstOrDefault(r => string.Equals(r.Id.Value, run, StringComparison.Ordinal))?.Trigger;

    // the run above this one whose step agent runs and did not ask for it
    private static string? Above(IReadOnlyList<LaunchRow> launches, IReadOnlyList<WorkflowRun> open, (BoardCardId Card, WorkflowRunId Run) by)
    {
        var chain = Chain(open, by.Run);
        var askers = chain.Select(r => CardBoundRun.AskedBy(TriggerOf(open, r))).ToHashSet();
        var above = open.Where(r => r.Id != by.Run && chain.Contains(r.Id.Value) && CardBoundRun.CardOf(r.Trigger) == by.Card).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        return launches.FirstOrDefault(l => l.Live && l.Step.Run is { } run && above.Contains(run) && !askers.Contains(l.Id))?.Step.Run;
    }

    // why: a launch's session is stopped when its node closes, so a step that waits for another step of its run does not wait for ever
    private string? Mine(IReadOnlyList<LaunchRow> launches, (BoardCardId Card, WorkflowRunId Run) by, LaunchId step)
    {
        var on = launches.FirstOrDefault(l => l.Id != step && (l.Live || LaunchRules.InFlight(l, proof.Now)) && string.Equals(l.Step.Run, by.Run.Value, StringComparison.Ordinal));
        if (on is not null)
        {
            return CardWaits.OtherStep(on.Step.Node);
        }

        var letIn = seats.Of(by.Card) is { } seat && seat.Run == by.Run && seat.Launch != step && launches.All(l => l.Id != seat.Launch);
        return letIn ? CardWaits.OtherStep(step: null) : null;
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
            next = CardBoundRun.StartedBy(TriggerOf(open, next));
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

        // why: an agent's own run has the card's agent beside it, and a message is for that one
        return open.Value.Any(r => r.Id == seat.Run) && !IsTool(open.Value, seat.Run.Value, listed.Value) && OnItsWay(listed.Value, seat.Launch)
            ? Results.Success<LaunchId?>(seat.Launch)
            : Results.Success<LaunchId?>(value: null);
    }

    private bool OnItsWay(IReadOnlyList<LaunchRow> launches, LaunchId launch) =>
        launches.FirstOrDefault(l => l.Id == launch) is not { } row || LaunchRules.InFlight(row, proof.Now);
}
