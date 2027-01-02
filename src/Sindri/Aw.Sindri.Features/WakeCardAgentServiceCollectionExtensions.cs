using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.WakeCardAgent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Features;

/// <summary>Registers the wake call, its take back, the seat read and the plain <see cref="ICardMateBrief"/> (issue 6030).</summary>
internal static class WakeCardAgentServiceCollectionExtensions
{
    /// <summary>Adds these slices, and the ones that bring back agents that ended together (issue 7063).</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddWakeCardAgentSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<ICardMateBrief, DefaultCardMateBrief>();
        return services.AddScoped<WakeRights>()
            .AddScoped<IValidator<WakeCardAgentRequest>, AcceptAllValidator<WakeCardAgentRequest>>()
            .AddCommand<WakeCardAgentRequest, WakeCardAgentResponse, WakeCardAgentService>()
            .AddScoped<IValidator<CancelCardWakeRequest>, AcceptAllValidator<CancelCardWakeRequest>>()
            .AddCommand<CancelCardWakeRequest, CancelCardWakeResponse, CancelCardWakeService>()
            .AddScoped<IValidator<GetEndedAgentsRequest>, AcceptAllValidator<GetEndedAgentsRequest>>()
            .AddQuery<GetEndedAgentsRequest, GetEndedAgentsResponse, GetEndedAgentsService>()
            .AddScoped<IValidator<BringAgentsBackRequest>, AcceptAllValidator<BringAgentsBackRequest>>()
            .AddCommand<BringAgentsBackRequest, BringAgentsBackResponse, BringAgentsBackService>()
            .AddScoped<IValidator<GetCardAgentRequest>, AcceptAllValidator<GetCardAgentRequest>>()
            .AddQuery<GetCardAgentRequest, CardAgentSeat, GetCardAgentService>();
    }
}
