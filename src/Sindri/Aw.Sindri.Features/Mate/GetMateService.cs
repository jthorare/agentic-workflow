using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Where the Centralized Mate stands: its session lives or it doesn't, and the forwarder's port (Boards PR 8). A read: it starts nothing.</summary>
/// <param name="host">The tmux session host.</param>
/// <param name="panes">The tmux socket.</param>
/// <param name="forwarder">The Mate forwarder.</param>
/// <param name="callers">The caller; a read needs one.</param>
internal sealed class GetMateService(ISessionHost host, ISessionPanes panes, IMateForwarder forwarder, ICallerContextAccessor callers) : IService<GetMateRequest, MateStatus>
{
    public async ValueTask<Result<MateStatus>> Handle(GetMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("the Mate's status needs a caller");
        }

        var session = new HostRef(HostKind.Tmux, MateSession.Name);
        var exists = await host.Exists(session, cancellationToken).ConfigureAwait(false);
        // The session outlives the control plane, the forwarder and the launch secret do not: a session with no forwarder here can't reach its tools, so it reads 'stale'.
        var state = !exists ? "stopped" : forwarder.Port is null ? "stale" : "running";
        return new MateStatus(state, MateSession.Name, forwarder.Port, panes.Socket, exists ? string.Join(' ', host.AttachArgv(session)) : null);
    }
}
