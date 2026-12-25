using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Takes back a message that still waits in a card's queue (issue 6030); the owner's and the paired phone's.</summary>
internal sealed class CancelCardWakeService(ICardWakes wakes, ICallerContextAccessor callers) : IService<CancelCardWakeRequest, CancelCardWakeResponse>
{
    public async ValueTask<Result<CancelCardWakeResponse>> Handle(CancelCardWakeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
<<<<<<< HEAD
        if (callers.Current is not { } caller || !WakeSpeaker.IsPerson(caller))
=======
        if (callers.Current is not { } caller || !OwnerCaller.IsPerson(caller))
>>>>>>> origin/main
        {
            return SindriErrors.WakeOwnerOnly.With("Only the owner or the paired phone takes a message back; nothing changed");
        }

        var cancelled = await wakes.Cancel(request.Request, cancellationToken).ConfigureAwait(false);
        return cancelled.IsError ? cancelled.Error : new CancelCardWakeResponse(cancelled.Value.Request, cancelled.Value.Card, "cancelled") { Text = cancelled.Value.Payload };
    }
}
