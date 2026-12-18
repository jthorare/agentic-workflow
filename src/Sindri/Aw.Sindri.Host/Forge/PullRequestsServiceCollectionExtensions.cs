using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Host.Forge;

/// <summary>Registers Sindri's pull-request port.</summary>
internal static class PullRequestsServiceCollectionExtensions
{
    /// <summary>Adds <see cref="IPullRequests"/>: the forge the approved profile names, the connected GitHub fallback when none is named, or the no-forge answer.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddPullRequests(this IServiceCollection services, Func<string, string?> environment) => services
        .AddSingleton<IPullRequests>(sp =>
        {
            var clock = sp.GetRequiredService<TimeProvider>();
            var forgeEnvironment = ForgeEnvironment.WithConnection(environment, sp.GetRequiredService<IConnectionCredentials>(), clock);
            return new ConfiguredPullRequests(sp.GetRequiredService<EffectiveForge>(), forgeEnvironment, clock);
        })   // a device-flow connect writes no credential: the connected github row backs AW_FORGE_TOKEN and defaults the forge adapter to github
        .AddScoped<IDoctorChecks>(sp =>
        {
            var clock = sp.GetRequiredService<TimeProvider>();
            var forgeEnvironment = ForgeEnvironment.WithConnection(environment, sp.GetRequiredService<IConnectionCredentials>(), clock);
            return new ForgeDoctorChecks(sp.GetRequiredService<EffectiveForge>(), sp.GetRequiredService<IPullRequests>(), forgeEnvironment, TimeSpan.FromSeconds(5));
        });
}
