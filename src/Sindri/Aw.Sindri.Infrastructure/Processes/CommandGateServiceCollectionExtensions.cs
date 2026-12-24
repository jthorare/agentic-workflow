using Aw.Sindri.Core.Graph.Blocks;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Processes;

internal static class CommandGateServiceCollectionExtensions
{
    /// <summary>The live port of the 'command_gate' block: one process per node, through the shared tool runner.</summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    internal static IServiceCollection AddCommandGate(this IServiceCollection services) =>
        services.AddSingleton<ICommandGatePort>(static _ => new ProcessCommandGateRunner(new ProcessToolRunner()));
}
