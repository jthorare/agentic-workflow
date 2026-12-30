using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// What an Antigravity agent is given (issue 6774): agy takes no header from a variable and no MCP flag, but reads a plugin from an added folder. The owner's
/// global 'sindri' entry shadows one of the same name, so the launch's server is 'sindri-launch', and a start with its own '--settings' also denies the plain one's tools.
/// </summary>
internal static class AntigravityLaunchMcp
{
    private const string ServerName = "sindri-launch";
    private const string AddDir = "--add-dir";
    private const string Settings = "--settings";

    /// <summary>Tells an Antigravity launch to use its per-launch <c lang="text">sindri-launch</c> MCP server instead of any global <c lang="text">sindri</c> entry.</summary>
    internal const string ToolNote = "Use the sindri-launch MCP server for Sindri tools (including board_card_finish) instead of any global sindri server.";

    internal static string FolderFor(string directory, LaunchId launch) => Path.Combine(directory, "agy-" + launch.Value);

    // why: --no-server, so the session's own process reads the added folder and not a shared server that started without it
    internal static IReadOnlyList<string> Arguments(string folder) => [AddDir, folder, "--no-server"];

    internal static bool HasAddDir(IReadOnlyList<string> arguments) => arguments is [AddDir, ..];

    internal static IReadOnlyList<string> Prepend(IReadOnlyList<string> argv, IReadOnlyList<string> flags) => [argv[0], .. flags, .. argv.Skip(1)];

    internal static string Write(string directory, LaunchId launch, string url, IReadOnlyDictionary<string, string> headers)
    {
        var plugin = EnsurePlugin(directory, launch);
        var server = new JsonObject
        {
            ["url"] = url,
            ["headers"] = new JsonObject(headers.Select(static h => KeyValuePair.Create(h.Key, (JsonNode?)h.Value))),
        };
        Put(Path.Combine(plugin, "mcp_config.json"), new JsonObject { ["mcpServers"] = new JsonObject { [ServerName] = server } });
        return FolderFor(directory, launch);
    }

    /// <summary>Writes the launch's Antigravity hooks.json into the per-launch plugin folder, creating plugin.json when absent.</summary>
    internal static string WriteHooks(string directory, LaunchId launch, byte[] hooks)
    {
        var plugin = EnsurePlugin(directory, launch);
        OwnerOnly.WriteAtomically(Path.Combine(plugin, "hooks.json"), hooks);
        return FolderFor(directory, launch);
    }

    private static string EnsurePlugin(string directory, LaunchId launch)
    {
        OwnerOnly.EnsureDirectory(directory);
        var plugin = FolderFor(directory, launch);
        foreach (var part in (string[])[string.Empty, ".agents", "plugins", ServerName])
        {
            plugin = Path.Combine(plugin, part);
            OwnerOnly.EnsureDirectory(plugin);
        }

        var manifest = Path.Combine(plugin, "plugin.json");
        if (!File.Exists(manifest))
        {
            Put(manifest, new JsonObject { ["name"] = ServerName });
        }

        return plugin;
    }

    /// <summary>
    /// The arguments go right after the program, since agy reads no flag behind the prompt. The denial only joins a '--settings' the start already has: the flag replaces
    /// the person's saved values (seen with Antigravity 1.6.4 for trustedWorkspaces), so a start without one gets none. Settings we can't read (agy also takes a file path)
    /// stay as they are. In both cases the plain server isn't denied, and one line says so.
    /// </summary>
    internal static IReadOnlyList<string> Join(IReadOnlyList<string> argv, IReadOnlyList<string> mcp, Action<string> warn)
    {
        if (mcp is not [AddDir, ..])
        {
            return [.. argv, .. mcp];
        }

        List<string> rest = [.. argv.Skip(1)];
        var at = rest.IndexOf(Settings);
        if (at < 0)
        {
            warn("sindri: the plain 'sindri' tools aren't denied for this agent: its start has no --settings to add to");
        }
        else if (Denying(rest.ElementAtOrDefault(at + 1)) is not { } settings)
        {
            warn("sindri: the plain 'sindri' tools aren't denied for this agent: its --settings isn't an inline JSON object");
        }
        else
        {
            rest[at + 1] = settings;
        }

        return [argv[0], .. mcp, .. rest];
    }

    // The settings with the denial added to what they already allow and deny; null when the text isn't a JSON object (agy also takes a file path there).
    private static string? Denying(string? text)
    {
        try
        {
            if (text is null || JsonNode.Parse(text) is not JsonObject settings)
            {
                return null;
            }

            if (settings["permissions"] is not JsonObject permissions)
            {
                settings["permissions"] = permissions = [];
            }

            if (permissions["deny"] is not JsonArray deny)
            {
                permissions["deny"] = deny = [];
            }

            deny.Add((JsonNode)"mcp(sindri/*)");
            return settings.ToJsonString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Removes the launch's folder; a missing one, or one that can't be removed now, is left to the sweep.</summary>
    internal static bool Delete(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return false;
            }

            Directory.Delete(folder, recursive: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static int Sweep(string directory, DateTimeOffset now, TimeSpan olderThan, Func<LaunchId, bool> live) =>
        Directory.EnumerateDirectories(directory, "agy-LCH-*")
            .Count(folder => LaunchId.TryParse(Path.GetFileName(folder)["agy-".Length..], provider: null, out var launch)
                && now - new DateTimeOffset(Directory.GetLastWriteTimeUtc(folder)) > olderThan && !live(launch) && Delete(folder));

    private static void Put(string path, JsonObject document) => OwnerOnly.WriteAtomically(path, System.Text.Encoding.UTF8.GetBytes(document.ToJsonString() + "\n"));
}
