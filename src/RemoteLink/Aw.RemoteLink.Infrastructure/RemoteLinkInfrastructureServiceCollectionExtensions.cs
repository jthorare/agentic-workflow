using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.OpenSsh;
using Aw.RemoteLink.Infrastructure.Ssh;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.RemoteLink.Infrastructure;

/// <summary>Registers Aw.RemoteLink.Infrastructure's adapters. A second technology for a port gets its own AddRemoteLink&lt;Tech&gt;Infrastructure method.</summary>
public static class RemoteLinkInfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Adds the in-process ssh client. The app registers the <see cref="LinkEnvironment"/> whose clock it uses, and its own <see cref="ILinkHttp"/>: the routes
    /// behind the forward are the other end's, so this library holds only the port.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkInfrastructure(this IServiceCollection services) =>
        services.AddSingleton<ISshTransport>(static sp => new SshNetTransport(sp.GetRequiredService<LinkEnvironment>().Clock));

    /// <summary>
    /// Adds the ssh program of this computer and keys that are ssh's own, for a computer that links to another one. They use the registered
    /// <see cref="TimeProvider"/>. The app registers its own <see cref="ILinkHttp"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configFile">An ssh config file to read instead of the person's own, or null for theirs. Every test names one.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkOpenSshInfrastructure(this IServiceCollection services, string? configFile) =>
        services
            .AddSingleton<ISshTransport>(sp => new OpenSshTransport(configFile, sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<ILinkKeys, ProgramKeys>();
}
