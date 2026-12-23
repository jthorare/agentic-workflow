using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Centralized Mate stands: its agent runs (natively in Rex or in tmux) or it doesn't, and the forwarder's port. A read: it starts nothing.</summary>
internal sealed class GetMateService(MateSeat seat, IMateForwarder forwarder, ICallerContextAccessor callers) : IService<GetMateRequest, MateStatus>
{
    public async ValueTask<Result<MateStatus>> Handle(GetMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("the Mate's status needs a caller");
        }

        return seat.Status(await seat.Find(cancellationToken).ConfigureAwait(false), forwarder.Port);
    }
}
