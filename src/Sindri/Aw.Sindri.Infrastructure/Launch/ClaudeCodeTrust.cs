using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Marks a Step's worktree trusted in Claude Code's own config (<c lang="text">projects[&lt;path&gt;].hasTrustDialogAccepted</c>), so the CLI doesn't
/// stop at "is this a project you trust?" with nobody to answer. The edit touches that one key through <see cref="JsonTrustFile"/>; a file that
/// doesn't parse, or has a different shape at those keys, is refused untouched.
/// </summary>
/// <param name="configPath">The config file (<c lang="text">~/.claude.json</c>, or <c lang="text">$CLAUDE_CONFIG_DIR/.claude.json</c>).</param>
internal sealed class ClaudeCodeTrust(string configPath) : IAgentTrust
{
    private const string Projects = "projects";
    private const string Accepted = "hasTrustDialogAccepted";

    /// <summary>Runs after the file is read and before the re-read; a test uses it to play the running Claude that rewrites the file in between.</summary>
    internal Action? AfterRead { get; init; }

    /// <summary>How long a held lock is waited for.</summary>
    internal TimeSpan LockWait { get; init; } = TimeSpan.FromSeconds(5);

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Trust(string directory, CancellationToken cancellationToken) =>
        Store().Edit(directory, createIfMissing: true, Mark, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Untrust(string directory, CancellationToken cancellationToken) =>
        Store().Edit(directory, createIfMissing: false, Remove, cancellationToken);

    /// <summary>The config file Claude Code reads for a user: <c lang="text">$CLAUDE_CONFIG_DIR/.claude.json</c> when the variable is set, else <c lang="text">~/.claude.json</c>.</summary>
    /// <param name="environment">Reads a variable.</param>
    /// <returns>The path.</returns>
    internal static string PathFor(Func<string, string?> environment) =>
        environment("CLAUDE_CONFIG_DIR") is { Length: > 0 } dir
            ? Path.Combine(dir, ".claude.json")
            : Path.Combine(
                environment("HOME") is { Length: > 0 } home
                    ? home
                    : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".claude.json");

    private JsonTrustFile Store() => new(configPath) { AfterRead = AfterRead, LockWait = LockWait };

    private static Result<bool> Mark(JsonObject root, string key)
    {
        var projects = Child(root, Projects, create: true);
        if (projects.IsError)
        {
            return projects.Error;
        }

        var entry = Child(projects.Value ?? [], key, create: true);   // create: true never answers null; the fallback only satisfies nullability
        if (entry.IsError)
        {
            return entry.Error;
        }

        var trusted = entry.Value ?? [];
        if (trusted[Accepted] is JsonValue current && current.TryGetValue<bool>(out var accepted) && accepted)
        {
            return false;
        }

        trusted[Accepted] = true;
        return true;
    }

    private static Result<bool> Remove(JsonObject root, string key)
    {
        var projects = Child(root, Projects, create: false);
        if (projects.IsError)
        {
            return projects.Error;
        }

        return projects.Value?.Remove(key) ?? false;
    }

    private static Result<JsonObject?> Child(JsonObject parent, string name, bool create)
    {
        switch (parent[name])
        {
            case JsonObject existing:
                return existing;
            case null when !parent.ContainsKey(name):
                if (!create)
                {
                    return (JsonObject?)null;
                }

                var made = new JsonObject();
                parent[name] = made;
                return made;
            default:
                return JsonTrustFile.Refused($"'{name}' in the file isn't an object");
        }
    }
}
