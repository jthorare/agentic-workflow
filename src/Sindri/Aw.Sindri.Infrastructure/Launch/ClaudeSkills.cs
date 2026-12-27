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

    private const int DescriptionMax = 160;

    private static readonly string[] _blockMarks = ["", ">", "|", ">-", "|-"];

    public bool Installed(string skill, IReadOnlyList<string> projects, bool sandboxed)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(projects);
        var (roots, plugins) = Places(projects, sandboxed);
        var parts = skill.Split(':', 2);
        if (parts.Length == 1 && roots.Any(r => Has(r, skill)))
        {
            return true;
        }

        // why: a plugin's skill runs as 'plugin:name' and as 'name'
        return plugins.Any(p => (parts.Length == 1 || string.Equals(p.Name, parts[0], StringComparison.Ordinal)) && Has(p.Folder, parts[^1]));
    }

    public IReadOnlyList<AgentSkill> List(IReadOnlyList<string> projects, bool sandboxed)
    {
        ArgumentNullException.ThrowIfNull(projects);
        var (roots, plugins) = Places(projects, sandboxed);
        var found = roots.SelectMany(In).Concat(plugins.SelectMany(static p => In(p.Folder).Select(e => (Name: p.Name + ":" + e.Name, e.File))));
        return [.. found.DistinctBy(static e => e.Name, StringComparer.Ordinal)
            .OrderBy(static e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Select(static e => new AgentSkill(e.Name, Description(e.File))).Take(0)];
    }

    // the folders a session loads from: the user's and the project's, then each plugin that is on
    private (IReadOnlyList<string> Roots, IReadOnlyList<(string Name, string Folder)> Plugins) Places(IReadOnlyList<string> projects, bool sandboxed)
    {
        var user = sandboxed && sandboxConfig is not null ? sandboxConfig : config;
        var project = projects.FirstOrDefault(Directory.Exists);
        return (project is null ? [user] : [user, Path.Combine(project, Claude)], [.. Plugins(user, project)]);
    }

    private static bool Has(string root, string name) => In(root).Exists(e => string.Equals(e.Name, name, StringComparison.Ordinal));

    // every name a folder gives, with the file that says what it does; a skill answers to its folder's name and to its file's 'name'
    private static List<(string Name, string File)> In(string root)
    {
        var found = new List<(string Name, string File)>();
        try
        {
            foreach (var file in Entries(Path.Combine(root, "commands"), Directory.EnumerateFiles).Where(static f => f.EndsWith(".md", StringComparison.Ordinal) && Typable(f)))
            {
                found.Add((Path.GetFileNameWithoutExtension(file), file));
            }

            foreach (var folder in Entries(Path.Combine(root, "skills"), Directory.EnumerateDirectories))
            {
                var file = Path.Combine(folder, "SKILL.md");
                if (File.Exists(file) && Typable(file))
                {
                    found.Add((Path.GetFileName(folder), file));
                    if (Front(file, "name") is { Length: > 0 } named)
                    {
                        found.Add((named, file));
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return found;
        }

        return found;
    }

    private static IEnumerable<string> Entries(string folder, Func<string, IEnumerable<string>> list) => Directory.Exists(folder) ? list(folder) : [];

    // why: a long description is often a block ('>' or '|'), whose words start on the next line
    private static string? Description(string file)
    {
        try
        {
            var text = Front(file, "description");
            if (text is not null && _blockMarks.Contains(text, StringComparer.Ordinal))
            {
                text = File.ReadLines(file).SkipWhile(static l => !l.StartsWith("description:", StringComparison.Ordinal)).Skip(1).FirstOrDefault()?.Trim();
            }

            return text is not { Length: > 0 } || string.Equals(text, "---", StringComparison.Ordinal) ? null : text.Length <= DescriptionMax ? text : text[..DescriptionMax].TrimEnd() + "...";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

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
