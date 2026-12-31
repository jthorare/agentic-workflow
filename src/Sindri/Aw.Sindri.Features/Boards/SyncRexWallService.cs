using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Direct horizontal Rex Wall sync slice (boards spec PR 12, D9/D12): validates board id against <see cref="RexBlockId"/> (rejecting `-S`/`-C`/`..`),
/// takes a person or an agent session (<c lang="text">SND-AUTH-002</c> otherwise), collects live tmux-backed and external non-tmux Rex panes for the board, invokes
/// <see cref="IRexWallSync"/>, and records an audit event `(actor, target, code)` in the ledger.
/// </summary>
[AwCommand]
internal sealed class SyncRexWallService(ICallerContextAccessor callers, BoardWallCollector collector, IRexWallSync wallSync, BoardWallAudit audit, RexWallMoveLog moves)
    : IService<SyncRexWallRequest, SyncRexWallResponse>
{
    /// <inheritdoc/>
    public async ValueTask<Result<SyncRexWallResponse>> Handle(SyncRexWallRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!RexBlockId.IsValid(request.Board) || !BoardId.TryFrom(request.Board, out var boardId))
        {
            return SindriErrors.InvalidInput.With($"'{request.Board}' is not a valid board id");
        }

        if (OwnerCaller.RefusalUnlessPaired(callers, "Syncing Rex wall") is { } refused)
        {
            var deniedAudit = await audit.Record(new WallAuditEntry(request.Board, refused.Code, 0, 0), cancellationToken).ConfigureAwait(false);
            return deniedAudit.IsError ? deniedAudit.Error : refused;
        }

        if (request.Rebuild && await RefuseRebuild(request.Board, cancellationToken).ConfigureAwait(false) is { } held)
        {
            return held;
        }

        var plan = await collector.Collect(boardId, request.Rebuild, cancellationToken).ConfigureAwait(false);
        return plan.IsError
            ? plan.Error
            : await SyncAndAudit(request.Board, plan.Value with { BeforeMoves = (planned, ct) => audit.Record(new WallAuditEntry(request.Board, RexWallOutstanding.MovingCode, 0, 0, planned), ct) }, cancellationToken).ConfigureAwait(false);
    }

    // why: a rebuild kills the wall session, and with it every Rex window a sync moved in; those must go home first (issue 5537).
    private async ValueTask<Error?> RefuseRebuild(string board, CancellationToken cancellationToken)
    {
        var outstanding = await moves.Outstanding(board, cancellationToken).ConfigureAwait(false);
        if (outstanding.IsError)
        {
            return outstanding.Error;
        }

        if (outstanding.Value.Count == 0)
        {
            return null;
        }

        var refused = SindriErrors.InvalidInput.With(
            $"the wall of {board} holds {outstanding.Value.Count} Rex window(s) moved out of other sessions, and a rebuild would close them (fix: run `sindri board wall {board} --restore` first)");
        var audited = await audit.Record(new WallAuditEntry(board, refused.Code, 0, 0), cancellationToken).ConfigureAwait(false);
        return audited.IsError ? audited.Error : refused;
    }

    private async ValueTask<Result<SyncRexWallResponse>> SyncAndAudit(string board, RexWallSyncPlan plan, CancellationToken cancellationToken)
    {
        var synced = await wallSync.Sync(plan, cancellationToken).ConfigureAwait(false);
        var (code, tiled, external) = synced.IsError
            ? (synced.Error.Code, 0, 0)
            : (synced.Value.WarningCode ?? "ok", synced.Value.TiledTargets.Count, synced.Value.ExternalRexBlocks.Count);
        var recorded = await audit.Record(new WallAuditEntry(board, code, tiled, external, synced.IsError ? null : synced.Value.Moved), cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            return recorded.Error;
        }

        return synced.IsError ? synced.Error : ToResponse(board, synced.Value);
    }

    private static SyncRexWallResponse ToResponse(string board, RexWallSyncOutcome outcome) =>
        new(board, outcome.SessionName, outcome.TiledTargets, outcome.ExternalRexBlocks, outcome.SplitRatios, outcome.WarningCode, outcome.WarningDetail);
}
