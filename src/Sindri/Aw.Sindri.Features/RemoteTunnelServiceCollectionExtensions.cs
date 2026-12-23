using Aw.Kernel.Services;
using Aw.Sindri.Features.ConnectRemoteHost;
using Aw.Sindri.Features.DisconnectRemoteHost;
using Aw.Sindri.Features.ListRemoteHosts;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the tunnel client's slices (Ph11): 'sindri remote connect', 'remote list' and 'remote disconnect'.</summary>
internal static class RemoteTunnelServiceCollectionExtensions
{
    /// <summary>Adds the three slices. The Host registers the tunnel itself (Core.Tunnel.IHostTunnel, over Aw.RemoteLink).</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddRemoteTunnel(this IServiceCollection services) => services
        .AddScoped<IService<ConnectRemoteHostRequest, ConnectRemoteHostResponse>, ConnectRemoteHostService>()
        .AddScoped<IService<ListRemoteHostsRequest, ListRemoteHostsResponse>, ListRemoteHostsService>()
        .AddScoped<IService<DisconnectRemoteHostRequest, DisconnectRemoteHostResponse>, DisconnectRemoteHostService>();
}
