using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>What a caller may ask of a wake (issue 6030; docs/teams/linux/seams.md section 1). The caller decides, never the 'source' field.</summary>
internal sealed class WakeRights(ICallerContextAccessor callers, ICardLiveAgent agents)
{
    /// <summary>The caller, or SND-WAKE-012 when somebody who is no person speaks as one or asks for what only a person may.</summary>
    internal Result<WakeSpeaker> Speaker(WakeCardAgentRequest request)
    {
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("a wake needs a caller");
        }

        // why: a column's line is built by Sindri and typed with nothing in front (issue 6782), so no request from outside names it
        if (string.Equals(request.Source, "column", StringComparison.Ordinal))
        {
            return SindriErrors.WakeOwnerOnly.With("Only Sindri itself sends a column's skill; nothing was sent (fix: send 'source' mate)");
        }

        // why: an event's key is taken by the first wake that names it, so only Sindri's own services speak for an event or a workflow
        if (caller.Class != CallerClass.Service && (WakeAsk.IsServiceWord(request.Source) || request.EventKey is not null))
        {
            return SindriErrors.WakeOwnerOnly.With("Only a workflow of Sindri sends 'source' pr-event or workflow, or an 'eventKey'; nothing was sent (fix: send 'source' mate and no eventKey)");
        }

        var person = OwnerCaller.IsPerson(caller);
        return !person && (WakeSpeaker.IsPersonWord(request.Source) || PersonOnly(request))
            ? SindriErrors.WakeOwnerOnly.With("Only the owner or the paired phone may send 'source' owner or phone, 'when' now or interrupt, or another provider, model or effort; nothing was sent (fix: send 'source' mate and leave the others out)")
            : new WakeSpeaker(caller, person);
    }

    /// <summary>SND-WAKE-007 for an agent session that names a card that is not its own: one that links its session, or whose run started it.</summary>
    internal async ValueTask<Result<Unit>> Own(CallerContext caller, BoardCardDetail detail, CancellationToken cancellationToken)
    {
        if (caller.Class != CallerClass.Session)
        {
            return Unit.Value;
        }

        var mine = caller.Launch is { } launch ? await agents.Has(detail, launch, cancellationToken).ConfigureAwait(false) : Results.Success(value: false);
        if (mine.IsError)
        {
            return mine.Error;
        }

        return mine.Value
            ? Unit.Value
            : SindriErrors.WakeNotYourCard.With($"Card {detail.Card.Id.Value} is not this session's card: it links no session of yours and none of its runs started you; nothing was sent");
    }

    private static bool PersonOnly(WakeCardAgentRequest request) =>
        WakeAsk.InTheTurn(request.When) || request.Provider is not null || request.Model is not null || request.Effort is not null;
}
