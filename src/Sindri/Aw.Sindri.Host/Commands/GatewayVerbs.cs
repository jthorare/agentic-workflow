using System.Text;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Mcp;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri gateway stdio [--repo NAME] [--surface compact|full]' (Executor MCP layer, PR 3): a stdio MCP server for a provider to register in place of Sindri's HTTP endpoint. It reads JSON-RPC lines on stdin and
/// writes them on stdout, forwarding to /sindri/mcp through <see cref="McpGatewayBridge"/>. It never starts Sindri and never reads its state: it waits for it. Without --repo it finds the repo of the working
/// directory in the profile. Exit 0 when stdin ends, 2 on a bad flag.
/// </summary>
/// <param name="services">The container: the probe, the profile and the repo locator.</param>
/// <param name="stderr">Where diagnostics go; stdout is for frames only.</param>
internal sealed class GatewayVerbs(IServiceProvider services, TextWriter stderr)
{
    internal const string Usage = "gateway stdio [--repo NAME] [--surface compact|full]";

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
            headers[McpToolTable.CatalogHeader] = surface;
        }

        var probe = services.GetRequiredService<IControlPlaneProbe>();
        using var handler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(2) };
        using var bridge = new McpGatewayBridge(async cancellation => await probe.Check(cancellation).ConfigureAwait(false) is { IsSuccess: true } up ? up.Value.Endpoint.Url : null, handler, McpGatewayOptions.Default, headers, stderr);
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        await using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { NewLine = "\n", AutoFlush = false };
        return await bridge.Run(input, output, ct).ConfigureAwait(false);
    }

    private static bool IsSurface(string value) =>
        string.Equals(value, McpProfileSettings.Full, StringComparison.Ordinal) || string.Equals(value, McpProfileSettings.Compact, StringComparison.Ordinal);

    internal static bool Parse(string[] args, out string? repo, out string? surface)
    {
        repo = null;
        surface = null;
        if (args.Length % 2 != 0)
        {
            return false;
        }

        for (var i = 0; i < args.Length; i += 2)
        {
            var value = args[i + 1];
            switch (args[i])
            {
                case "--surface" when surface is null && IsSurface(value):
                    surface = value;
                    break;
                case "--repo" when repo is null && RepoName.TryFrom(value, out _):
                    repo = value;
                    break;
                default:
                    return false;
            }
        }

        return true;
    }
}
