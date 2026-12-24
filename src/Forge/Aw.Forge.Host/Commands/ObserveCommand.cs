using System.Text.Json;
using Aw.Kernel;

namespace Aw.Forge.Host.Commands;

/// <summary>
/// The 'observe' command: the strict, read-only reading of a pull request (issue 5222). Exit 0 whenever something was read,
/// complete or not; "complete" and "gaps" in the JSON say which. Exit 1 for a missing pull request, 3 for a refused host.
/// </summary>
internal static class ObserveCommand
{
    internal const string Name = "observe";

    internal static readonly CommandSpec Spec = new("observe <link>", [], [], [], Positionals: 1);

    internal static async Task<int> Run(CommandLine line, IServiceProvider services, JsonSerializerOptions json)
    {
        var forge = Binding.Forge(services);
        var result = await forge.Parse(line.Positionals[0]).BindAsync(pull => forge.Observe(pull, CancellationToken.None)).ConfigureAwait(false);
        return CommandOutput.Write(result, json);
    }
}
