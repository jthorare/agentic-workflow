using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Processes;
using Microsoft.Extensions.DependencyInjection;
using Aw.Sindri.Infrastructure.Tunnel;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>Registers the tunnel client's adapters (Ph11): 'ssh -G', the hosts folder, the ssh config and the recorded processes.</summary>
internal static class TunnelInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the adapters. All are singletons with no state.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable (AW_SINDRI_SSH_CONFIG).</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddTunnelInfrastructure(this IServiceCollection services, Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddSingleton(sp => TunnelSettings.Read(sp.GetRequiredService<SindriSettings>(), environment))
            .AddSingleton<ISshResolver>(static sp => new SshResolver(new ProcessToolRunner(), sp.GetRequiredService<TunnelSettings>()))
            .AddSingleton<IRemoteHostStore, FileRemoteHostStore>()
            .AddSingleton<ISshConfigSource, FileSshConfig>()
            .AddSingleton<ITunnelProcesses, RecordedProcesses>();
    }
}
