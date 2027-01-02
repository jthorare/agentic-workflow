using Aw.Hooks.Core.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Hooks.Infrastructure;

/// <summary>Registers infrastructure adapters for 'Aw.Hooks.Infrastructure'.</summary>
public static class HooksInfrastructureServiceCollectionExtensions
{
    /// <summary>Registers 'Aw.Hooks.Infrastructure' adapters backed by <paramref name="environment"/>.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Environment lookup delegate passed from 'Composition'.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddHooksInfrastructure(
        this IServiceCollection services,
        Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(environment);

        _ = services.AddSingleton(new HooksSettings(environment));
        _ = services.AddSingleton<IHookState, HookState>();
        _ = services.AddSingleton<IHookEnvironment, HookEnvironment>();
        _ = services.AddSingleton<IHookJsonEngine, HookJsonEngine>();
        _ = services.AddSingleton<IFailOpenLogWriter, FailOpenLogWriter>();
        _ = services.AddSingleton<IHookCostRecorder, HookCostRecorder>();
        _ = services.AddSingleton<IHookBudgetGate, HookBudgetGate>();
        _ = services.AddSingleton<IHookFilesystem, HookFilesystem>();
        _ = services.AddSingleton<IProviderConfigFiles, ProviderConfigFiles>();
        _ = services.AddSingleton<IProcessRunner, ProcessRunner>();
        _ = services.AddSingleton<ITextScrubber, RedactingTextScrubber>();
        return services;
    }
}
