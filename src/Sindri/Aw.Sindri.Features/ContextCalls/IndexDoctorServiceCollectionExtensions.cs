using Aw.Context.Core.Facade;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Secrets;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features.ContextCalls;

/// <summary>Registers doctor's 'context:index-*' rows (owned index, Part of #1394) and the 'library' row (PR review page spec 2026-11-04 §5.2).</summary>
internal static class IndexDoctorServiceCollectionExtensions
{
    /// <summary>Adds the rows and a records-embedder probe that never answers, which a host with an Ollama probe replaces.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddIndexDoctor(this IServiceCollection services) => services
        .AddSingleton<IRecordEmbedderProbe, NoRecordEmbedderProbe>()
        .AddScoped<IDoctorChecks>(static sp => new IndexDoctorChecks(
            sp.GetRequiredService<IApprovedProfile>(), sp.GetRequiredService<ContextScopes>(), sp.GetRequiredService<IContextEngine>(),
            sp.GetRequiredService<ISecretPointers>(), sp.GetRequiredService<IConnectionCredentials>(), sp.GetRequiredService<IRecordEmbedderProbe>(),
                TimeSpan.FromSeconds(3)))
        .AddScoped<IDoctorChecks>(static sp =>
            new GitHubPlacesDoctorChecks(sp.GetRequiredService<IApprovedProfile>(), sp.GetRequiredService<IContextEngine>(), sp.GetService<IRepoOrigins>()))
        // the 'library' row
        .AddScoped<IDoctorChecks>(static sp =>
            new LibraryDoctorChecks(sp.GetRequiredService<IApprovedProfile>(), sp.GetRequiredService<ContextScopes>(),
                sp.GetRequiredService<IContextEngine>()));
}
