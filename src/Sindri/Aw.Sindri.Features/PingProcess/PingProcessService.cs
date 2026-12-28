using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.PingProcess;

internal sealed class PingProcessService(HeldLease held, IProcessProbe probe) : IService<PingProcessRequest, Ping>
{
    public ValueTask<Result<Ping>> Handle(PingProcessRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<Ping>>(new Ping(probe.Self().Pid, held.Current?.Epoch ?? Paused()));

    // why: a client compares this with control.json; a paused Sindri still runs, so it must not read as a stale record (issue 7057)
    private long Paused() => held.Pause is { Until: null } pause ? pause.Expired.Epoch : 0;
}
