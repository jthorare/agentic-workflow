using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Host.Evolution;

internal static class EvolutionRegistration
{
    internal static IServiceCollection AddEvolution(this IServiceCollection services, Func<string, string?> environment,
        Func<string, IEnumerable<string>?, System.Diagnostics.ProcessStartInfo> startChild)
    {
        if (environment("AW_EVOLUTION_DISABLE") != "1" && File.Exists(EvolutionService.Worker))
        {
            _ = services.AddSingleton(EvolutionService.Schedule)
                .AddScoped<IScheduledService>(sp => new EvolutionService(sp.GetRequiredService<IProposalStore>(), environment, startChild));
        }

        return services;
    }
}
