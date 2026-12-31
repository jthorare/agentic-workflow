using Aw.Hooks.Core;
using Aw.Hooks.Features;
using Aw.Hooks.Infrastructure;
using Aw.Kernel.Telemetry;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Hooks.Host;

/// <summary>The one composition root for 'aw-hook', shared by 'Program.cs' and DI validation tests.</summary>
internal static class Composition
{
    internal static IServiceCollection Compose(
        IServiceCollection services,
        Func<string, string?> environment,
        TimeProvider clock)
        => services
            .AddSingleton(clock)
            .AddDeferredKernelTelemetry(TelemetryOptions.FromEnvironment("aw-hook", environment, clock))
            .AddHooksCore()
            .AddHooksFeatures()
            .AddHooksInfrastructure(environment);
}
