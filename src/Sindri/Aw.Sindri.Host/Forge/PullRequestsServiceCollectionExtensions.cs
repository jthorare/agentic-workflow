using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Host.Forge;

/// <summary>Registers Sindri's pull-request port.</summary>
internal static class PullRequestsServiceCollectionExtensions
{
    /// <summary>Adds <see cref="IPullRequests"/>: the forge the approved profile names, or the no-forge answer when it names none.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddPullRequests(this IServiceCollection services, Func<string, string?> environment) => services
        .AddSingleton<IPullRequests>(sp =>
        {
            var connections = sp.GetRequiredService<Core.Connections.IConnectionCredentials>();
            return new ConfiguredPullRequests(sp.GetRequiredService<IApprovedProfile>(), ForgeEnvironment.WithConnection(environment, connections), sp.GetRequiredService<TimeProvider>(), connections);
        })   // a device-flow connect writes no credential: the connected github row backs AW_FORGE_TOKEN and defaults the forge adapter to github
        .AddScoped<IDoctorChecks>(sp => new ForgeDoctorChecks(sp.GetRequiredService<IApprovedProfile>(), sp.GetRequiredService<IPullRequests>(), environment, TimeSpan.FromSeconds(5)));
}
