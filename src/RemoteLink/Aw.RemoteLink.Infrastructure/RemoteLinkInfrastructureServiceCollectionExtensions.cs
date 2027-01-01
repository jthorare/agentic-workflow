using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.Http;
using Aw.RemoteLink.Infrastructure.OpenSsh;
using Aw.RemoteLink.Infrastructure.Ssh;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.RemoteLink.Infrastructure;

/// <summary>Registers Aw.RemoteLink.Infrastructure's adapters. A second technology for a port gets its own AddRemoteLink&lt;Tech&gt;Infrastructure method.</summary>
public static class RemoteLinkInfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Adds the in-process ssh client. The app registers the <see cref="LinkEnvironment"/> whose clock it uses, and the calls through the forward with
    /// <see cref="AddRemoteLinkForwardedHttp"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkInfrastructure(this IServiceCollection services) =>
        services.AddSingleton<ISshTransport>(static sp => new SshNetTransport(sp.GetRequiredService<LinkEnvironment>().Clock));

    /// <summary>
    /// Adds the ssh program of this computer and keys that are ssh's own, for a computer that links to another one. They use the registered
    /// <see cref="TimeProvider"/>. The app adds the calls through the forward with <see cref="AddRemoteLinkForwardedHttp"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configFile">An ssh config file to read instead of the person's own, or null for theirs. Every test names one.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkOpenSshInfrastructure(this IServiceCollection services, string? configFile) =>
        services
            .AddSingleton<ISshTransport>(sp => new OpenSshTransport(configFile, sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<ILinkKeys, ProgramKeys>();

    /// <summary>
    /// Adds the three calls through the forward. The routes behind it are the other end's, so the app passes them in and this library names none. It uses the
    /// registered <see cref="TimeProvider"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="service">The name the other end gives itself in its ready answer.</param>
    /// <param name="readyPath">The path that says what answers.</param>
    /// <param name="pairPath">The path a pair code goes to.</param>
    /// <param name="pingPath">The path that checks a credential.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkForwardedHttp(
        this IServiceCollection services,
        string service,
        string readyPath,
        string pairPath,
        string pingPath) =>
        services.AddSingleton<ILinkHttp>(sp => new ForwardedHttp(service, readyPath, pairPath, pingPath, sp.GetRequiredService<TimeProvider>()));
}
