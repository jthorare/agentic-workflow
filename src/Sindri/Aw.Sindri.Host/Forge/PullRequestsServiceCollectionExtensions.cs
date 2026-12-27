using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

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
            var connected = ForgeEnvironment.WithConnection(environment, sp.GetRequiredService<IConnectionCredentials>(), clock);
            return new ConfiguredPullRequests(sp.GetRequiredService<EffectiveForge>(), environment, clock, connected);
        })   // a device-flow connect writes no credential: the connected github row backs AW_FORGE_TOKEN and defaults the forge adapter to github
        .AddScoped<IDoctorChecks>(sp =>
        {
            var clock = sp.GetRequiredService<TimeProvider>();
            var connected = ForgeEnvironment.WithConnection(environment, sp.GetRequiredService<IConnectionCredentials>(), clock);
            return new ForgeDoctorChecks(sp.GetRequiredService<EffectiveForge>(), sp.GetRequiredService<IPullRequests>(), environment, TimeSpan.FromSeconds(5), connected);
        })
        .AddScoped<IDoctorChecks>(static sp => new ForgeHostsDoctorChecks(sp.GetRequiredService<IApprovedProfile>(), sp.GetRequiredService<IRepoOrigins>()));
}
