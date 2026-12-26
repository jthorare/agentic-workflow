using System.Text.Json;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The skills Claude Code loads for a session, as its files say (issue 6782): a folder 'skills/&lt;name&gt;/SKILL.md' (the folder's name or the file's
/// 'name') or a command file 'commands/&lt;name&gt;.md', in the config folder, in the project's '.claude' and in a plugin that is installed and turned on.
/// Names match by exact case. A skill that says 'user-invocable: false' doesn't count, nor do Claude Code's own bundled and managed skills.
/// </summary>
/// <param name="config">The config folder of a session with no sandbox.</param>
/// <param name="sandboxConfig">The one of a sandboxed session, or null.</param>
internal sealed class ClaudeSkills(string config, string? sandboxConfig) : IAgentSkills
{
    private const string Claude = ".claude";

    internal static ClaudeSkills For(string? sindriHome, Func<string, string?> environment) =>
        new(
            environment("CLAUDE_CONFIG_DIR") is { Length: > 0 } set ? set : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Claude),
            sindriHome is null ? null : AgentHomes.For(sindriHome, AgentId.From("claude-code")));

    public bool Installed(string skill, IReadOnlyList<string> projects, bool sandboxed)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(projects);
        var user = sandboxed && sandboxConfig is not null ? sandboxConfig : config;
        var project = projects.FirstOrDefault(Directory.Exists);
        var parts = skill.Split(':', 2);
        if (parts.Length == 1 && (Has(user, skill) || (project is not null && Has(Path.Combine(project, Claude), skill))))
        {
            return true;
        }

        // why: a plugin's skill runs as 'plugin:name' and as 'name'
        return Plugins(user, project).Any(p => (parts.Length == 1 || string.Equals(p.Name, parts[0], StringComparison.Ordinal)) && Has(p.Folder, parts[^1]));
    }

    private static bool Has(string root, string name)
    {
        try
        {
            return Entries(Path.Combine(root, "commands"), Directory.EnumerateFiles).Any(f => string.Equals(Path.GetFileName(f), name + ".md", StringComparison.Ordinal) && Typable(f))
                || Entries(Path.Combine(root, "skills"), Directory.EnumerateDirectories).Any(d => File.Exists(Path.Combine(d, "SKILL.md"))
                    && (string.Equals(Path.GetFileName(d), name, StringComparison.Ordinal) || string.Equals(Front(Path.Combine(d, "SKILL.md"), "name"), name, StringComparison.Ordinal))
                    && Typable(Path.Combine(d, "SKILL.md")));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static IEnumerable<string> Entries(string folder, Func<string, IEnumerable<string>> list) => Directory.Exists(folder) ? list(folder) : [];

    // why: a skill that says 'user-invocable: false' does not run when its name is typed
    private static bool Typable(string file) => !string.Equals(Front(file, "user-invocable"), "false", StringComparison.OrdinalIgnoreCase);

    // a value of the front matter, or null
    private static string? Front(string file, string key)
    {
        var line = File.ReadLines(file).Skip(1).TakeWhile(static l => !string.Equals(l.TrimEnd(), "---", StringComparison.Ordinal))
            .FirstOrDefault(l => l.StartsWith(key + ":", StringComparison.Ordinal));
        return line?[(key.Length + 1)..].Trim().Trim('"', '\'');
    }

    private static IEnumerable<(string Name, string Folder)> Plugins(string user, string? project)
    {
        var on = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var settings in new[] { Path.Combine(user, "settings.json"), project is null ? null : Path.Combine(project, Claude, "settings.json"), project is null ? null : Path.Combine(project, Claude, "settings.local.json") })
        {
            Turned(settings, on);
        }

        return InstalledPlugins(Path.Combine(user, "plugins", "installed_plugins.json"))
            .Where(p => on.GetValueOrDefault(p.Key))
            .Select(static p => (p.Key.Split('@', 2)[0], p.Folder));
    }

    private static void Turned(string? settings, Dictionary<string, bool> on)
    {
        using var document = Read(settings);
        if (document?.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("enabledPlugins", out var plugins) && plugins.ValueKind == JsonValueKind.Object)
        {
            foreach (var plugin in plugins.EnumerateObject())
            {
                on[plugin.Name] = plugin.Value.ValueKind == JsonValueKind.True;
            }
        }
    }

    private static List<(string Key, string Folder)> InstalledPlugins(string file)
    {
        var found = new List<(string Key, string Folder)>();
        using var document = Read(file);
        if (document?.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("plugins", out var plugins) || plugins.ValueKind != JsonValueKind.Object)
        {
            return found;
        }

        foreach (var plugin in plugins.EnumerateObject().Where(static p => p.Value.ValueKind == JsonValueKind.Array))
        {
            found.AddRange(plugin.Value.EnumerateArray().Select(InstallPath).OfType<string>().Select(folder => (plugin.Name, folder)));
        }

        return found;
    }

    private static string? InstallPath(JsonElement install) =>
        install.ValueKind == JsonValueKind.Object && install.TryGetProperty("installPath", out var path) && path.ValueKind == JsonValueKind.String ? path.GetString() : null;

    private static JsonDocument? Read(string? file)
    {
        try
        {
            return file is not null && File.Exists(file) ? JsonDocument.Parse(File.ReadAllBytes(file)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;   // a file Claude Code can't read turns nothing on
        }
    }
}
