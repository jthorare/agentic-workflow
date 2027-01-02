using System.Text.Json;
using Aw.Sindri.Client.Adapters;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Host.Registration;

/// <summary>Registers Aw.Sindri.Client's adapters: the profile, the control plane's endpoint file, probe and launcher, the human token and the repo locator. The command line builds the same adapters by hand.</summary>
internal static class ClientServiceCollectionExtensions
{
    /// <summary>Adds the adapters.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddClientAdapters(this IServiceCollection services, Func<string, string?> environment) => services
        .AddSingleton(ClientPaths.From(environment))
        .AddSingleton<IProfileSource>(sp => new YamlProfileSource(sp.GetRequiredService<ClientPaths>(), sp.GetRequiredService<JsonSerializerOptions>(),
            () => new BoxLimits(HeavySlots.Count(environment, sp.GetRequiredService<ClientPaths>().StateRoot))))
        .AddSingleton(static sp => new LiveApprovedProfile(sp.GetRequiredService<IProfileSource>(), sp.GetRequiredService<ClientPaths>().Profile))
        .AddSingleton<IApprovedProfile>(static sp => sp.GetRequiredService<LiveApprovedProfile>())
        .AddSingleton<IProfileCache>(static sp => sp.GetRequiredService<LiveApprovedProfile>())
        // the ping and the request after it share this one handler; the container owns and disposes it (#3727)
        .AddSingleton<IEndpointFile, FileEndpoint>()
        .AddSingleton<HttpMessageHandler>(static _ => ControlPlaneHandler.Create())
        .AddSingleton<IControlPlaneProbe>(static sp => new HttpControlPlaneProbe(sp.GetRequiredService<IEndpointFile>(),
            sp.GetRequiredService<JsonSerializerOptions>(), handler: sp.GetRequiredService<HttpMessageHandler>()))
        .AddSingleton<IControlPlaneLauncher>(static sp => new ServeLauncher(sp.GetRequiredService<ClientPaths>(), Environment.ProcessPath))
        .AddSingleton<IHumanTokenStore, FileHumanToken>()
        .AddSingleton<IRepoLocator, GitRepoLocator>()
        .AddSingleton<IYamlToJson, YamlToJsonConverter>();
}
