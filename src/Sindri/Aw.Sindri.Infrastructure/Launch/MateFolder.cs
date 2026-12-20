using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The Mate's folder: <c lang="text">&lt;Sindri home&gt;/mate/</c>, owner only, with one file, the MCP config that names the forwarder's URL.</summary>
/// <param name="home">Where Sindri keeps its state.</param>
internal sealed class MateFolder(ISindriHome home)
{
    internal Result<(string Folder, string McpConfig)> Prepare(int forwarderPort)
    {
        var folder = Path.Combine(home.Path, MateSession.FolderName);
        var config = Path.Combine(folder, "mcp.json");
        try
        {
            OwnerOnly.EnsureDirectory(folder);
            OwnerOnly.WriteAtomically(config, Encoding.UTF8.GetBytes(Config(forwarderPort)));
            return (folder, config);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.MateStartFailed.With("the Mate's folder could not be written: " + e.Message);
        }
    }

    // the one server the Mate may use: the forwarder's URL, with no header and no secret
    private static string Config(int port)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("mcpServers");
            writer.WriteStartObject("sindri");
            writer.WriteString("type", "http");
            writer.WriteString("url", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}{MateSession.McpPath}"));
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }
}
