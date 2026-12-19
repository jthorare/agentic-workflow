using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.FocusRexSession;

/// <summary>
/// Focuses one Rex block (boards spec D6): the owner's (SND-AUTH-002 for a session), a block id that passes <see cref="RexBlockId"/> (SND-API-INVALID), then the Rex CLI behind <see cref="IRexSessions"/>;
/// SND-BOARD-005 when Rex can't, and the card falls back to its `>_ Peek` terminal. Every attempt that reaches the service appends 'rex.focus.attempted' (the actor in the envelope, the block and the code in the payload).
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="rex">The Rex CLI.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends the audit row.</param>
/// <param name="events">Builds the entry.</param>
internal sealed class FocusRexSessionService(ICallerContextAccessor callers, IRexSessions rex, HeldLease held, ILedgerStore ledger, EventFactory events)
    : IService<FocusRexSessionRequest, FocusRexSessionResponse>
{
    public async ValueTask<Result<FocusRexSessionResponse>> Handle(FocusRexSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!RexBlockId.IsValid(request.Block))
        {
            return SindriErrors.InvalidInput.With("the Rex block id is not valid (fix: copy it from the card's Rex link)");
        }

        var outcome = OwnerCaller.RefusalUnlessPaired(callers, "Opening Rex") is { } refused
            ? refused
            : await rex.Focus(request.Block, cancellationToken).ConfigureAwait(false);
        var audited = await Audit(request.Block, outcome.IsError ? outcome.Error.Code : "ok", cancellationToken).ConfigureAwait(false);
        if (audited.IsError)
        {
            return audited.Error;
        }

        return outcome.IsError ? outcome.Error : new FocusRexSessionResponse(request.Block, outcome.Value);
    }

    private async ValueTask<Result<Unit>> Audit(string block, string code, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var command = callers.Current is { } caller ? $"{caller.CommandId.Value}" : "none";
        var entry = events.Entry(EventTypes.RexFocusAttempted, new RexFocusAttempted(block, code), $"{EventTypes.RexFocusAttempted}:{command}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
