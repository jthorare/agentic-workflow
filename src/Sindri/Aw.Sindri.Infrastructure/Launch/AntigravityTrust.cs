using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Marks a worktree trusted in Antigravity CLI's own settings (<c lang="text">trustedWorkspaces</c> in <c lang="text">~/.gemini/antigravity-cli/settings.json</c>),
/// so an open <c lang="text">agy</c> launch doesn't stop at "Do you trust the contents of this project?" waiting for a person to press Enter.
/// Every other setting key is preserved safely and atomically through <see cref="JsonTrustFile"/>; a file that doesn't parse, or has a
/// non-array <c lang="text">trustedWorkspaces</c>, is refused untouched.
/// </summary>
/// <param name="configPath">The settings file (<c lang="text">~/.gemini/antigravity-cli/settings.json</c>).</param>
internal sealed class AntigravityTrust(string configPath) : IAgentTrust
{
    private const string TrustedWorkspaces = "trustedWorkspaces";

    /// <summary>Runs after the file is read and before the re-read; a test uses it to play a running Antigravity CLI that rewrites the file in between.</summary>
    internal Action? AfterRead { get; init; }

    /// <summary>How long a held lock is waited for.</summary>
    internal TimeSpan LockWait { get; init; } = TimeSpan.FromSeconds(5);

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Trust(string directory, CancellationToken cancellationToken) =>
        Store().Edit(directory, createIfMissing: true, Mark, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Untrust(string directory, CancellationToken cancellationToken) =>
        Store().Edit(directory, createIfMissing: false, Remove, cancellationToken);

    /// <summary>The settings file Antigravity CLI reads for a user: <c lang="text">$HOME/.gemini/antigravity-cli/settings.json</c>.</summary>
    /// <param name="environment">Reads a variable.</param>
    /// <returns>The path.</returns>
    internal static string PathFor(Func<string, string?> environment) =>
        Path.Combine(
            environment("HOME") is { Length: > 0 } home
                ? home
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini",
            "antigravity-cli",
            "settings.json");

    private JsonTrustFile Store() => new(configPath) { AfterRead = AfterRead, LockWait = LockWait };

    private static Result<bool> Mark(JsonObject root, string key)
    {
        var workspaces = Workspaces(root, create: true);
        if (workspaces.IsError)
        {
            return workspaces.Error;
        }

        var list = workspaces.Value ?? [];   // create: true never answers null; the fallback only satisfies nullability
        if (list.Any(n => Matches(n, key)))
        {
            return false;
        }

        list.Add((JsonNode)key);
        return true;
    }

    private static Result<bool> Remove(JsonObject root, string key)
    {
        var workspaces = Workspaces(root, create: false);
        if (workspaces.IsError)
        {
            return workspaces.Error;
        }

        if (workspaces.Value is not { } list)
        {
            return false;
        }

        var removed = false;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (Matches(list[i], key))
            {
                list.RemoveAt(i);
                removed = true;
            }
        }

        return removed;
    }

    private static bool Matches(JsonNode? node, string key) =>
        node is JsonValue value
        && value.TryGetValue<string>(out var entry)
        && string.Equals(entry.TrimEnd('/'), key, StringComparison.Ordinal);

    private static Result<JsonArray?> Workspaces(JsonObject root, bool create)
    {
        switch (root[TrustedWorkspaces])
        {
            case JsonArray existing:
                return existing;
            case null when !root.ContainsKey(TrustedWorkspaces):
                if (!create)
                {
                    return (JsonArray?)null;
                }

                var made = new JsonArray();
                root[TrustedWorkspaces] = made;
                return made;
            default:
                return JsonTrustFile.Refused($"'{TrustedWorkspaces}' in the file isn't an array");
        }
    }
}
