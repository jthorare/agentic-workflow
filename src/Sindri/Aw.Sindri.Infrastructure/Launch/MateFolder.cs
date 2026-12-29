using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The Mate's folder: <c lang="text">&lt;Sindri home&gt;/mate/</c>, owner only, holding the MCP config that names
/// the forwarder's URL, <c lang="text">AGENTS.md</c> for harnesses that load workspace instructions, and the
/// <c lang="text">.agents/plugins/sindri-mate/</c> workspace plugin when running on Antigravity.
/// </summary>
/// <param name="home">Where Sindri keeps its state.</param>
internal sealed partial class MateFolder(ISindriHome home) : IMateStartReport
{
    internal const string AntigravityPluginName = "sindri-mate";
    private readonly ISindriHome _home = home;

    /// <summary>The folder, which is the Mate's working directory.</summary>
    internal string Path => System.IO.Path.Combine(_home.Path, MateSession.FolderName);

    /// <summary>The loopback URL of the Mate's MCP forwarder.</summary>
    /// <param name="port">The forwarder's port.</param>
    /// <returns>The forwarder URL.</returns>
    internal static string ForwarderUrl(int port) =>
        string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}{MateSession.McpPath}");

    internal Result<(string Folder, string McpConfig)> Prepare(int forwarderPort, AgentId agent, string? agentsDoc = null, string? handoff = null)
    {
        var folder = Path;
        var config = System.IO.Path.Combine(folder, "mcp.json");
        try
        {
            OwnerOnly.EnsureDirectory(folder);
            OwnerOnly.WriteAtomically(config, Encoding.UTF8.GetBytes(Config(forwarderPort, includeType: true)));
            if (agentsDoc is not null)
            {
                OwnerOnly.WriteAtomically(System.IO.Path.Combine(folder, "AGENTS.md"), Encoding.UTF8.GetBytes(agentsDoc));
            }

            var handoffPath = System.IO.Path.Combine(folder, MateSession.HandoffFile);
            if (handoff is not null)
            {
                OwnerOnly.WriteAtomically(handoffPath, Encoding.UTF8.GetBytes(handoff));
            }
            else
            {
                _ = OwnerOnly.TryDelete(handoffPath);
            }

            if (string.Equals(agent.Value, "antigravity", StringComparison.Ordinal))
            {
                StageAntigravityPlugin(folder, forwarderPort);
            }

            return (folder, config);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.MateStartFailed.With("the Mate's folder could not be written: " + e.Message);
        }
    }

    // Antigravity automatically discovers workspace plugins under <cwd>/.agents/plugins/<name>/ while keeping
    // the owner's real HOME (login, MCP OAuth tokens such as Linear, skills, git/gh config).
    private static void StageAntigravityPlugin(string folder, int forwarderPort)
    {
        var agentsDir = System.IO.Path.Combine(folder, ".agents");
        var pluginsDir = System.IO.Path.Combine(agentsDir, "plugins");
        var pluginDir = System.IO.Path.Combine(pluginsDir, AntigravityPluginName);
        OwnerOnly.EnsureDirectory(agentsDir);
        OwnerOnly.EnsureDirectory(pluginsDir);
        OwnerOnly.EnsureDirectory(pluginDir);
        OwnerOnly.WriteAtomically(System.IO.Path.Combine(pluginDir, "plugin.json"), Encoding.UTF8.GetBytes("{\n  \"name\": \"" + AntigravityPluginName + "\"\n}\n"));
        OwnerOnly.WriteAtomically(System.IO.Path.Combine(pluginDir, "mcp_config.json"), Encoding.UTF8.GetBytes(Config(forwarderPort, includeType: false)));
    }

    // the one server the Mate may use: the forwarder's URL, with no header and no secret
    private static string Config(int port, bool includeType)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("mcpServers");
            writer.WriteStartObject("sindri");
            if (includeType)
            {
                writer.WriteString("type", "http");
            }

            writer.WriteString("url", ForwarderUrl(port));
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }
}
