using Microsoft.Extensions.DependencyInjection;

namespace Aw.RemoteLink.Infrastructure;

/// <summary>Registers Aw.RemoteLink.Infrastructure's adapters and settings. A second technology for a port gets its own AddRemoteLink&lt;Tech&gt;Infrastructure method.</summary>
public static class RemoteLinkInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the RemoteLink adapters and their settings.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable (Environment.GetEnvironmentVariable in Program.cs, a lambda in tests).</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkInfrastructure(this IServiceCollection services, Func<string, string?> environment)
        => services.AddSingleton(SettingsFromEnvironment.Read(environment));
}
