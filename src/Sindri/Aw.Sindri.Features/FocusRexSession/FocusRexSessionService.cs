using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.FocusRexSession;

/// <summary>
/// Focuses one Rex block (boards spec D6), or opens/focuses a Rex session attached to a live tmux-backed Sindri session:
/// a person or an agent session (SND-AUTH-002 otherwise), strict id validation (SND-API-INVALID), then the Rex CLI behind <see cref="IRexSessions"/>;
/// SND-BOARD-005 when Rex can't, and the card falls back to its `>_ Peek` terminal. Every attempt that reaches the service appends 'rex.focus.attempted'.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="rex">The Rex CLI.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends the audit row.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="locator">Resolves a live session reference to its tmux or Rex pane when opening by session.</param>
[AwCommand(typeof(FocusRexSessionValidator))]
internal sealed class FocusRexSessionService(
    ICallerContextAccessor callers,
    IRexSessions rex,
    HeldLease held,
    ILedgerStore ledger,
    EventFactory events,
    ITerminalPaneLocator? locator = null)
    : IService<FocusRexSessionRequest, FocusRexSessionResponse>
{
    public async ValueTask<Result<FocusRexSessionResponse>> Handle(FocusRexSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Block is { Length: > 0 } block)
        {
            return await HandleBlock(block, cancellationToken).ConfigureAwait(false);
        }

        if (request.Session is { Length: > 0 } session)
        {
            return await HandleSession(session, cancellationToken).ConfigureAwait(false);
        }

        return SindriErrors.InvalidInput.With("the Rex block id is not valid (fix: copy it from the card's Rex link)");
    }

    private async ValueTask<Result<FocusRexSessionResponse>> HandleBlock(string block, CancellationToken cancellationToken)
    {
        if (!RexBlockId.IsValid(block))
        {
            return SindriErrors.InvalidInput.With("the Rex block id is not valid (fix: copy it from the card's Rex link)");
        }

        var outcome = OwnerCaller.RefusalUnlessPaired(callers, "Opening Rex") is { } refused
            ? refused
            : await rex.Focus(block, cancellationToken).ConfigureAwait(false);
        var audited = await Audit(block, outcome.IsError ? outcome.Error.Code : "ok", cancellationToken).ConfigureAwait(false);
        if (audited.IsError)
        {
            return audited.Error;
        }

        return outcome.IsError ? outcome.Error : new FocusRexSessionResponse(block, outcome.Value);
    }

    private async ValueTask<Result<FocusRexSessionResponse>> HandleSession(string sessionText, CancellationToken cancellationToken)
    {
        if (!FocusRexSessionValidator.TryParseSession(sessionText, out var sessionRef))
        {
            return SindriErrors.InvalidInput.With("the session reference is not valid (fix: pass a live session id or provider/id)");
        }

        var outcome = OwnerCaller.RefusalUnlessPaired(callers, "Opening Rex") is { } refused
            ? Results.Failure<RexOpenedBlock>(refused)
            : locator is { } paneLocator
                ? await OpenLocated(paneLocator, sessionRef, cancellationToken).ConfigureAwait(false)
                : SindriErrors.RexUnavailable.With("terminal session locator is not configured");

        var target = outcome.IsSuccess ? outcome.Value.Block : sessionText;
        var audited = await Audit(target, outcome.IsError ? outcome.Error.Code : "ok", cancellationToken).ConfigureAwait(false);
        if (audited.IsError)
        {
            return audited.Error;
        }

        return outcome.IsError ? outcome.Error : new FocusRexSessionResponse(outcome.Value.Block, outcome.Value.Session);
    }

    private async ValueTask<Result<RexOpenedBlock>> OpenLocated(ITerminalPaneLocator paneLocator, SessionRef sessionRef, CancellationToken cancellationToken)
    {
        var found = await paneLocator.Find(sessionRef, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return SindriErrors.RexUnavailable.With(found.Error.Message);
        }

        var target = found.Value;
        if (target.IsRex)
        {
            var focused = await rex.Focus(target.Pane, cancellationToken).ConfigureAwait(false);
            return focused.IsError ? focused.Error : new RexOpenedBlock(target.Pane, focused.Value);
        }

        var label = RexBlockId.IsValid(target.Session) ? target.Session : sessionRef.Id.Value;
        return await rex.OpenTmux(label, target.Socket, target.SocketIsPath, target.Session, cancellationToken).ConfigureAwait(false);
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
