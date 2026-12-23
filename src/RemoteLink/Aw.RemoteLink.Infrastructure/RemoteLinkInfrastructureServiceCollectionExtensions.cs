using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.Http;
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
}
