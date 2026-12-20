using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.Http;
using Aw.RemoteLink.Infrastructure.OpenSsh;
using Aw.RemoteLink.Infrastructure.Ssh;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.RemoteLink.Infrastructure;

/// <summary>Registers Aw.RemoteLink.Infrastructure's adapters. A second technology for a port gets its own AddRemoteLink&lt;Tech&gt;Infrastructure method.</summary>
public static class RemoteLinkInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the in-process ssh client and the HTTP calls through the forward. The app registers the <see cref="LinkEnvironment"/> whose clock they use.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkInfrastructure(this IServiceCollection services) =>
        services
            .AddSingleton<ISshTransport>(static sp => new SshNetTransport(sp.GetRequiredService<LinkEnvironment>().Clock))
            .AddSingleton<ILinkHttp>(static sp => new ForwardedHttp(sp.GetRequiredService<LinkEnvironment>().Clock));

    /// <summary>
    /// Adds the ssh program of this computer, the HTTP calls through the forward, and keys that are ssh's own, for a computer that links to another one. They use
    /// the registered <see cref="TimeProvider"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configFile">An ssh config file to read instead of the person's own, or null for theirs. Every test names one.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkOpenSshInfrastructure(this IServiceCollection services, string? configFile) =>
        services
            .AddSingleton<ISshTransport>(sp => new OpenSshTransport(configFile, sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<ILinkKeys, ProgramKeys>()
            .AddSingleton<ILinkHttp>(static sp => new ForwardedHttp(sp.GetRequiredService<TimeProvider>()));
}
