using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Processes;
using Microsoft.Extensions.DependencyInjection;
using Aw.Sindri.Infrastructure.Tunnel;

namespace Aw.Sindri.Infrastructure.Toolkits;   // why: the composition file is at its line limit, and this namespace is already imported there

/// <summary>Registers the tunnel client's adapters (Ph11): ssh, the hosts folder, the link through the tunnel, loopback ports, the ssh config and the recorded processes.</summary>
internal static class TunnelInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the adapters. All are singletons with no state but the link's HTTP client, which the container disposes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable (AW_SINDRI_SSH_CONFIG).</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddTunnelInfrastructure(this IServiceCollection services, Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddSingleton(sp => TunnelSettings.Read(sp.GetRequiredService<SindriSettings>(), environment))
            .AddSingleton<IRemoteHostShell>(static sp => new SshRemoteHostShell(new ProcessToolRunner(), sp.GetRequiredService<IProcessProbe>(), sp.GetRequiredService<TunnelSettings>()))
            .AddSingleton<IRemoteHostStore, FileRemoteHostStore>()
            .AddSingleton<ITunnelLink>(static _ => new HttpTunnelLink())
            .AddSingleton<ILocalPorts, SocketLocalPorts>()
            .AddSingleton<ISshConfigSource, FileSshConfig>()
            .AddSingleton<ITunnelProcesses, RecordedProcesses>();
    }
}
