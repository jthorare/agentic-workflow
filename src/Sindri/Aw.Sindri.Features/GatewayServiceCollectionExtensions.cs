using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.MintGatewayToken;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the gateway endpoint's slices.</summary>
internal static class GatewayServiceCollectionExtensions
{
    /// <summary>Adds MintGatewayToken behind the command chain.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddGatewaySlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IValidator<MintGatewayTokenRequest>, MintGatewayTokenValidator>()
            .AddCommand<MintGatewayTokenRequest, MintGatewayTokenResponse, MintGatewayTokenService>();
    }
}
