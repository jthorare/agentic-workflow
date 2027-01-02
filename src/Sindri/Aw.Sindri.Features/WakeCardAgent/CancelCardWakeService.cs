using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Takes back a message that still waits in a card's queue (issue 6030); the owner's and the paired phone's.</summary>
internal sealed class CancelCardWakeService(ICardWakes wakes, ICallerContextAccessor callers, ICardAutomationGate? gate = null, ICardLiveAgent? live = null)
    : IService<CancelCardWakeRequest, CancelCardWakeResponse>
{
    public async ValueTask<Result<CancelCardWakeResponse>> Handle(CancelCardWakeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller || !OwnerCaller.IsPerson(caller))
        {
            return SindriErrors.WakeOwnerOnly.With("Only the owner or the paired phone takes a message back; nothing changed");
        }

        var found = await wakes.Find(request.Request, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        // why: under the card's lock, so no start picks the text up between the check and the take back
        var cancelled = found.Value is { } kept && gate is not null
            ? await gate.Owner(kept.Card, ct => Take(request.Request, ct), cancellationToken).ConfigureAwait(false)
            : await Take(request.Request, cancellationToken).ConfigureAwait(false);
        return cancelled.IsError ? cancelled.Error : new CancelCardWakeResponse(cancelled.Value.Request, cancelled.Value.Card, "cancelled") { Text = cancelled.Value.Payload };
    }

    private async ValueTask<Result<CardWake>> Take(string request, CancellationToken cancellationToken)
    {
        var found = await wakes.Find(request, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (live is not null && found.Value is { } waiting)
        {
            var carried = await live.Carried(waiting, cancellationToken).ConfigureAwait(false);
            if (carried.IsError)
            {
                return carried.Error;
            }

            if (carried.Value)
            {
                return SindriErrors.WakeAlreadySent.With("That message is in the first message of the agent that starts, so it can't be taken back");
            }
        }

        return await wakes.Cancel(request, cancellationToken).ConfigureAwait(false);
    }
}
