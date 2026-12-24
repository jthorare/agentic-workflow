using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Core.Reviews.Readiness;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features.GetReviewReadiness;

/// <summary>
/// Registers the project proof reader (issue 5222, position 08b). The host calls it once the brief and proof sources have
/// adapters; until then the readiness decision keeps its unavailable stub and holds with SND-READY-002.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "The host calls it when the brief and proof source adapters land (issue 5222, position 08b follow-up); until then only the tests do.")]
internal static class ProjectProofServiceCollectionExtensions
{
    /// <summary>Adds <see cref="ProjectProofReader"/> as the <see cref="IProjectProofReader"/>; the caller registers both sources.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddProjectProofReader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddScoped<IProjectProofReader, ProjectProofReader>();
    }
}
