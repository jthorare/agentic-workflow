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

        var status = await Read(cancellationToken).ConfigureAwait(false);
        return status.SeenBy(caller);
    }

    private async ValueTask<MateStatus> Read(CancellationToken cancellationToken)
    {
        if (rexHost is not null && await rexHost.Find(cancellationToken).ConfigureAwait(false) is { } rexBlock)
        {
            var rexState = forwarder.Port is null ? "stale" : "running";
            return new MateStatus(rexState, MateSession.Name, forwarder.Port, "rex", $"rex focus -s {rexBlock.Session} -b {rexBlock.Block}", rexBlock.Block);
        }

        var session = new HostRef(HostKind.Tmux, MateSession.Name);
        var exists = await host.Exists(session, cancellationToken).ConfigureAwait(false);
        // The session outlives the control plane, the forwarder and the launch secret do not: a session with no forwarder here can't reach its tools, so it reads 'stale'.
        var state = !exists ? "stopped" : forwarder.Port is null ? "stale" : "running";
        return new MateStatus(state, MateSession.Name, forwarder.Port, panes.Socket, exists ? string.Join(' ', host.AttachArgv(session)) : null);
    }
}
