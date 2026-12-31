using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Rex Wall restore slice (issue 5537): for a person or an agent session. A paired device may sync the wall but not restore it. Reads the board's recorded moves from the ledger, asks <see cref="IRexWallRestore"/> to put each block back
/// in its original session, and records the ones that came back (code <c lang="text">restored</c>) so a second restore skips them. A block that can't move stays on the ledger and is reported.
/// </summary>
[AwCommand]
internal sealed class RestoreRexWallService(ICallerContextAccessor callers, RexWallMoveLog log, IRexWallRestore restore, BoardWallAudit audit)
    : IService<RestoreRexWallRequest, RestoreRexWallResponse>
{
    /// <inheritdoc/>
    public async ValueTask<Result<RestoreRexWallResponse>> Handle(RestoreRexWallRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!RexBlockId.IsValid(request.Board) || !BoardId.TryFrom(request.Board, out _))
        {
            return SindriErrors.InvalidInput.With($"'{request.Board}' is not a valid board id");
        }

        if (OwnerCaller.Refusal(callers, "Restoring the Rex wall") is { } refused)
        {
            var denied = await audit.Record(new WallAuditEntry(request.Board, refused.Code, 0, 0), cancellationToken).ConfigureAwait(false);
            return denied.IsError ? denied.Error : refused;
        }

        var outstanding = await log.Outstanding(request.Board, cancellationToken).ConfigureAwait(false);
        if (outstanding.IsError)
        {
            return outstanding.Error;
        }

        if (outstanding.Value.Count == 0)
        {
            return new RestoreRexWallResponse(request.Board, [], []);
        }

        var outcome = await restore.Restore(outstanding.Value, cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return outcome.Error;
        }

        var recorded = await audit.Record(new WallAuditEntry(request.Board, RexWallOutstanding.RestoredCode, 0, 0, outcome.Value.Restored), cancellationToken).ConfigureAwait(false);
        return recorded.IsError
            ? recorded.Error
            : new RestoreRexWallResponse(
                request.Board,
                [.. outcome.Value.Restored.Select(static m => m.Block)],
                [.. outcome.Value.Failed.Select(static f => $"{f.Move.Block}: {f.Reason}")]);
    }
}
