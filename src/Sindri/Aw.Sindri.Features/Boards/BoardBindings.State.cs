using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Switching a rule on and off, and whose rule it is (<see cref="BoardBindings"/>, continued).</summary>
internal sealed partial class BoardBindings
{
    /// <summary>Whether a rule of <paramref name="board"/> that <paramref name="which"/> picks pins a workflow, so that only a person may change it.</summary>
    internal async ValueTask<Result<bool>> Pins(string board, Func<BoardBindingRow, bool> which, CancellationToken cancellationToken)
    {
        if (!BoardId.TryFrom(board, out var id))
        {
            return false;   // why: the write itself says what is wrong with the id
        }

        var listed = await List(id, cancellationToken).ConfigureAwait(false);
        return listed.IsError ? listed.Error : listed.Value.Any(b => b.Workflow is not null && which(b));
    }

    /// <summary>Pauses, resumes or disables an existing binding; disabling preserves all cards, decisions and history.</summary>
    internal async ValueTask<Result<BoardBindingResponse>> SetState(SetBoardBindingStateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Held.Current is not { } grant)
        {
            return NotRunning();
        }

        var ready = await ViewsReady.Wait(progress, Ledger, "board binding wasn't changed", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var existing = await Views.Get<BoardBindingRow>(ViewNames.BoardBindings, request.BindingId, cancellationToken).ConfigureAwait(false);
        if (existing.IsError)
        {
            return existing.Error;
        }

        if (existing.Value is not { } current || !string.Equals(current.Board.Value, request.Board, StringComparison.Ordinal))
        {
            return SindriErrors.BoardBindingNotFound.With($"No binding '{request.BindingId}' on board '{request.Board}'");
        }

        if (await ClosedBySwitchingOn(request, current, cancellationToken).ConfigureAwait(false) is { } circle)
        {
            return circle;
        }

        var rule = (current.Column, current.Event, current.Workflow is not null, current.Skills is not null);
        if (!request.Disabled && await SecondWorkflow(current.Id, current.Board, rule, cancellationToken).ConfigureAwait(false) is { } second)
        {
            return second;
        }

        return await WriteState(request, current, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardBindingResponse>> WriteState(
        SetBoardBindingStateRequest request, BoardBindingRow current, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var nextRev = current.Revision + 1;
        var payload = new BoardBindingStateSet(current.Id, current.Board, request.Paused, request.Disabled, nextRev);
        var entry = Events.Entry(EventTypes.BoardBindingStateSet, payload, RevisionKey(current.Id, nextRev));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        var changed = current with { Paused = request.Paused, Disabled = request.Disabled, Revision = nextRev, UpdatedAt = entry.Envelope.OccurredAt };
        return appended.Value.AlreadyRecorded ? Conflict(current.Id, nextRev) : new BoardBindingResponse(changed, appended.Value.Sequence);
    }
}
