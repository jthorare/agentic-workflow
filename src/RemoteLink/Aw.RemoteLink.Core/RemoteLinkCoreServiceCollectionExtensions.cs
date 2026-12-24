using Microsoft.Extensions.DependencyInjection;

namespace Aw.RemoteLink.Core;

/// <summary>Registers Aw.RemoteLink.Core's types.</summary>
public static class RemoteLinkCoreServiceCollectionExtensions
{
    /// <summary>Adds the RemoteLink domain services (none yet).</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkCore(this IServiceCollection services) => services;
}
