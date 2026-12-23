using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Centralized Mate stands: its session lives (natively in Rex or in tmux) or it doesn't, and the forwarder's port. A read: it starts nothing.</summary>
internal sealed class GetMateService(ISessionHost host, ISessionPanes panes, IMateForwarder forwarder, ICallerContextAccessor callers, IMateRexHost? rexHost = null) : IService<GetMateRequest, MateStatus>
{
    public async ValueTask<Result<MateStatus>> Handle(GetMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("the Mate's status needs a caller");
        }

        var status = await MateStanding.Read(host, panes, forwarder, rexHost, cancellationToken).ConfigureAwait(false);
        return status.SeenBy(caller);
    }
}
