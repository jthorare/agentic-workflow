using Aw.Hooks.Host;
using Aw.Hooks.Host.Commands;
using Aw.Kernel.Telemetry;
using Microsoft.Extensions.DependencyInjection;

var services = Composition.Compose(new ServiceCollection(), Environment.GetEnvironmentVariable, TimeProvider.System);
var provider = services.BuildServiceProvider();   // validation runs in HostTests, not at CLI startup
await using (provider.ConfigureAwait(false))
{
    if (provider.GetRequiredService<TelemetryStart>().Started)
    {
        _ = provider.GetRequiredService<TelemetryRuntime>();   // resolved so the container disposes it on exit, which flushes (#3727)
    }
    return await CommandTable.RunAsync(args, provider, Console.In, Console.Out, Console.Error).ConfigureAwait(false);
}
