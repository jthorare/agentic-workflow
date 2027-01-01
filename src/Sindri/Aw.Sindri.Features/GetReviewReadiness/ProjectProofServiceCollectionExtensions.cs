using Aw.Sindri.Core.Reviews.Readiness;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features.GetReviewReadiness;

/// <summary>
/// Registers the project proof reader (issue 5222, position 08b; issue 7355). Called by <see cref="ReviewServiceCollectionExtensions.AddReviewQueries"/>
/// before Infrastructure registers its fallback stub, so the host resolves <see cref="ProjectProofReader"/>.
/// </summary>
internal static class ProjectProofServiceCollectionExtensions
{
    /// <summary>Adds <see cref="ProjectProofReader"/> as the <see cref="IProjectProofReader"/>; Infrastructure registers both sources.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddProjectProofReader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddScoped<IProjectProofReader, ProjectProofReader>();
    }
}
