using Aw.Sindri.Core.Workshop.Chaos;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Workshop.Chaos;

/// <summary>DI registration and handler factory for the workshop Time Strip chaos infrastructure.</summary>
public static class WorkshopChaosServiceCollectionExtensions
{
    /// <summary>Registers the deterministic <see cref="IChaosScheduleEngine"/> singleton.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddWorkshopChaosInfrastructure(this IServiceCollection services) =>
        services.AddSingleton<IChaosScheduleEngine>(static sp => new ChaosScheduleEngine(sp.GetRequiredService<TimeProvider>()));

    /// <summary>Creates a <see cref="DelegatingHandler"/> applying <paramref name="engine"/> rules to proxied requests.</summary>
    /// <param name="engine">Active chaos schedule engine.</param>
    /// <param name="innerHandler">Inner upstream handler.</param>
    /// <param name="onOutcome">Optional callback invoked for every evaluated outcome.</param>
    /// <param name="routedThroughProxy">True when requests pass through the local workshop proxy.</param>
    /// <returns>Configured chaos proxy handler.</returns>
    public static DelegatingHandler CreateChaosProxyHandler(
        IChaosScheduleEngine engine,
        HttpMessageHandler innerHandler,
        Action<ChaosOutcome>? onOutcome = null,
        bool routedThroughProxy = true) =>
        new ChaosProxyHandler(engine, innerHandler, onOutcome, routedThroughProxy);
}
