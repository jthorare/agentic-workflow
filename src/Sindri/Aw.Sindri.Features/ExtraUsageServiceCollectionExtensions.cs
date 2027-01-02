using Aw.Kernel.Services;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.ExtraUsage;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers what happens when an agent reaches the daily cap (issue 5696).</summary>
internal static class ExtraUsageServiceCollectionExtensions
{
    /// <summary>Adds the refusal's record, the list and the owner's answer.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddExtraUsage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<ExtraUsageLog>().AddScoped<ExtraUsageRows>()
            .AddScoped<IService<RecordCapRefusalRequest, ExtraUsageAsk>, RecordCapRefusalService>()
            .AddScoped<IValidator<ListExtraUsageRequest>, AcceptAllValidator<ListExtraUsageRequest>>()
            .AddQuery<ListExtraUsageRequest, ExtraUsageList, ListExtraUsageService>()
            .AddScoped<IValidator<DecideExtraUsageRequest>, AcceptAllValidator<DecideExtraUsageRequest>>()
            .AddCommand<DecideExtraUsageRequest, ExtraUsageRow, DecideExtraUsageService>();
    }
}
