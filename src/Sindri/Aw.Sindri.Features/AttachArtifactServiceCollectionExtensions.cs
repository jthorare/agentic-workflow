using Aw.Kernel.Services;
using Aw.Sindri.Features.AttachArtifact;
using Aw.Sindri.Features.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the attach-artifact slice (control plane hardening PR 6).</summary>
internal static class AttachArtifactServiceCollectionExtensions
{
    /// <summary>Adds the slice.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddAttachArtifact(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IValidator<AttachArtifactRequest>, AcceptAllValidator<AttachArtifactRequest>>()
            .AddCommand<AttachArtifactRequest, AttachArtifactResponse, AttachArtifactService>();
    }
}
