using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>The flags of 'sindri wf trigger-events': <c lang="text">--kind K [--connection C] [--filter F] [--limit N] [--json]</c>, turned into the route's query. The route checks the values, so a bad one gets the same SND-CLI-003 over HTTP, MCP and here.</summary>
internal static class WfTriggerEventsArgs
{
    internal const string Usage = "usage: sindri wf trigger-events --kind <kind> [--connection <name>] [--filter <expression>] [--limit <n>] [--json]";

    private static readonly string[] _flags = ["--kind", "--connection", "--filter", "--limit"];

    /// <summary>Reads the flags.</summary>
    /// <param name="args">The verb's arguments after 'wf trigger-events'.</param>
    /// <returns>The query string with its leading '?', or the usage error.</returns>
    internal static Result<string> Query(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var values = new string?[_flags.Length];
        for (var i = 0; i < args.Length; i++)
        {
            var flag = args[i];
            if (string.Equals(flag, "--json", StringComparison.Ordinal))
            {
                continue;
            }

            var at = Array.FindIndex(_flags, f => string.Equals(f, flag, StringComparison.Ordinal));
            if (at < 0)
            {
                return SindriErrors.InvalidInput.With($"'{flag}' isn't an option of wf trigger-events ({Usage})");
            }

            if (i + 1 >= args.Length)
            {
                return SindriErrors.InvalidInput.With($"'{flag}' needs a value ({Usage})");
            }

            values[at] = args[++i];
        }

        return values[0] is null
            ? SindriErrors.InvalidInput.With($"wf trigger-events needs --kind ({Usage})")
            : UrlQuery.Of([("kind", values[0]), ("connection", values[1]), ("filter", values[2]), ("limit", values[3])]);
    }
}
