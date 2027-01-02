using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>A workflow step on a card waits for the agent that has the card and then takes its place (docs/teams/linux/seams.md section 3), under the card's lock.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardStepSeat(IWorkflowRunStore runs, ICardAutomationGate gate, IBoardCards cards, CardOwnAgents agents, CardOwnAgentStop stop, CardSeatHolder holder)
    : ICardStepSeat
{
    public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => Claim((run, step), held: false, cancellationToken);

    public ValueTask<Result<string?>> ClaimHeld(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => Claim((run, step), held: true, cancellationToken);

    private async ValueTask<Result<string?>> Claim((WorkflowRunId Run, LaunchId Step) asked, bool held, CancellationToken cancellationToken)
    {
        var (run, step) = asked;
        var read = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (!string.Equals(read.Value.Mode, WorkflowRunMode.Live, StringComparison.Ordinal) || CardBoundRun.CardOf(read.Value.Trigger) is not { } card)
        {
            return Results.Success<string?>(value: null);
        }

        var claimed = held
            ? await Held((card, step, run), cancellationToken).ConfigureAwait(false)
            : await gate.Owner(card, ct => Held((card, step, run), ct), cancellationToken).ConfigureAwait(false);
        return claimed.IsError ? claimed : Told((run, step), claimed.Value);
    }

    // why: the card says why its step waits (issue 6886); a hands-off card says that itself
    private Result<string?> Told((WorkflowRunId Run, LaunchId Step) asked, string? waits)
    {
        if (waits is null || string.Equals(waits, CardWaits.HandsOff, StringComparison.Ordinal))
        {
            holder.Passed(asked.Step);
        }
        else
        {
            holder.Waits(asked, waits);
        }

        return Results.Success(waits);
    }

    public void Release(LaunchId step) => holder.Release(step);

    private async ValueTask<Result<string?>> Held((BoardCardId Card, LaunchId Step, WorkflowRunId Run) by, CancellationToken cancellationToken)
    {
        var detail = await cards.Get(by.Card, cancellationToken).ConfigureAwait(false);
        if (detail.IsError || detail.Value is not { } found)
        {
            return detail.IsError ? detail.Error : Results.Success<string?>(value: null);
        }

        if (found.Card.HandsOff)
        {
            return Results.Success<string?>(CardWaits.HandsOff);   // why: hands-off cancels the runs, and a cancel may fail
        }

        var other = await holder.Other((by.Card, by.Run), by.Step, cancellationToken).ConfigureAwait(false);
        if (other.IsError || other.Value.Waits is not null)
        {
            return other.Map(static o => o.Waits);
        }

        // why: the agent that asked for the run has the card and keeps it; its run's steps take turns among themselves
        if (other.Value.Tool)
        {
            holder.Take(by.Card, by.Step, by.Run);
            return Results.Success<string?>(value: null);
        }

        var own = await agents.Of(found, cancellationToken).ConfigureAwait(false);
        return own.IsError ? own.Error : await Own(by, own.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<string?>> Own((BoardCardId Card, LaunchId Step, WorkflowRunId Run) by, IReadOnlyList<(LaunchId Launch, LaunchRow? Row)> own, CancellationToken cancellationToken)
    {
        foreach (var (launch, row) in own)
        {
            var held = await stop.Waits((by.Card, by.Run), launch, row, cancellationToken).ConfigureAwait(false);
            if (held.IsError || held.Value is not null)
            {
                holder.Take(by.Card, launch, by.Run);
                return held;
            }
        }

        holder.Take(by.Card, by.Step, by.Run);
        return Results.Success<string?>(value: null);
    }
}
