using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ListRemoteHosts;

/// <summary>'sindri remote list': reads the hosts folder and the ssh config. It starts nothing and connects to nothing.</summary>
internal sealed class ListRemoteHostsService(IRemoteHostStore store, ISshConfigSource config, ITunnelProcesses processes) : IService<ListRemoteHostsRequest, ListRemoteHostsResponse>
{
    /// <inheritdoc />
    public ValueTask<Result<ListRemoteHostsResponse>> Handle(ListRemoteHostsRequest request, CancellationToken cancellationToken)
    {
        var listed = store.List();
        if (listed.IsError)
        {
            return ValueTask.FromResult<Result<ListRemoteHostsResponse>>(listed.Error);
        }

        var hosts = listed.Value.Select(View).ToList();
        var added = hosts.Select(static h => h.Host).ToHashSet(StringComparer.Ordinal);
        return ValueTask.FromResult<Result<ListRemoteHostsResponse>>(new ListRemoteHostsResponse(hosts, [.. config.Aliases().Where(a => !added.Contains(a))]));
    }

    private RemoteHostView View(RemoteHostEntry entry)
    {
        var phase = entry.Shown(entry.Keeper is { } keeper && processes.Alive(keeper));
        var paired = SshHost.Parse(entry.Host) is { IsSuccess: true } host && store.Token(host.Value) is { IsSuccess: true, Value: not null };
        var told = phase is TunnelPhase.Reconnecting or TunnelPhase.NeedsYou;
        return new RemoteHostView(entry.Host, phase, entry.Target, phase == TunnelPhase.Connected ? entry.LocalPort : null, paired, told ? entry.Code : null, told ? entry.Reason : null);
    }
}
