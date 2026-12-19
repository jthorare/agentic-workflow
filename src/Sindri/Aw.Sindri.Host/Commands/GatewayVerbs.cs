using System.Text;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Mcp;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri gateway stdio [--repo NAME] [--surface full]' (Executor MCP layer, PR 3): a stdio MCP server for a provider to register in place of Sindri's HTTP endpoint. It reads JSON-RPC lines on stdin and
/// writes them on stdout, forwarding to /sindri/mcp through <see cref="McpGatewayBridge"/>. It never starts Sindri and never reads its state: it waits for it. Without --repo it finds the repo of the working
/// directory in the profile; with '--surface full' it asks for every tool whatever 'mcp.surface' says. Exit 0 when stdin ends, 2 on a bad flag.
/// </summary>
/// <param name="services">The container: the probe, the profile and the repo locator.</param>
/// <param name="stderr">Where diagnostics go; stdout is for frames only.</param>
internal sealed class GatewayVerbs(IServiceProvider services, TextWriter stderr)
{
    private const string CatalogHeader = "X-Sindri-Catalog";   // the header a loopback Executor sends to list every tool (compact-surface PR)

    internal const string Usage = "gateway stdio [--repo NAME] [--surface full]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (!Parse(args, out var repo, out var surface))
        {
            await stderr.WriteLineAsync($"usage: {Usage}").ConfigureAwait(false);
            return 2;
        }

        repo ??= (await CallerHeaders.RepoOf(services.GetRequiredService<IApprovedProfile>(), locator: services.GetRequiredService<IRepoLocator>(), directory: Directory.GetCurrentDirectory(), cancellationToken: ct).ConfigureAwait(false))?.Value;
        Dictionary<string, string> headers = new(StringComparer.Ordinal);
        if (repo is not null)
        {
            headers[SindriHeaders.Repo] = repo;
        }

        if (surface is not null)
        {
            headers[CatalogHeader] = surface;
        }

        var probe = services.GetRequiredService<IControlPlaneProbe>();
        using var handler = new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(2) };
        using var bridge = new McpGatewayBridge(async cancellation => await probe.Check(cancellation).ConfigureAwait(false) is { IsSuccess: true } up ? up.Value.Endpoint.Url : null, handler, McpGatewayOptions.Default, headers, stderr);
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        await using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { NewLine = "\n", AutoFlush = false };
        return await bridge.Run(input, output, ct).ConfigureAwait(false);
    }

    private static bool Parse(string[] args, out string? repo, out string? surface)
    {
        (repo, surface) = (null, null);
        for (var i = 0; i < args.Length; i++)
        {
            var value = i + 1 < args.Length ? args[i + 1] : null;
            switch (args[i])
            {
                case "--repo" when value is not null:
                    repo = value;
                    i++;
                    break;
                case "--surface" when string.Equals(value, "full", StringComparison.Ordinal):
                    surface = value;
                    i++;
                    break;
                default:
                    return false;
            }
        }

        return true;
    }
}
