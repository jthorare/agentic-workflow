using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Infrastructure.Connections.Polling;

/// <summary>
/// Helpers for multi-repo GitHub polling: parses and formats the per-repo cursor map (<c language="text">{"repos":{"owner/name":"..."}}</c>)
/// and reads valid <c language="text">owner/name</c> entries from <c language="text">context.sources.github.repos</c>.
/// </summary>
internal static class GitHubMultiRepoCursor
{
    private const string ReposKey = "repos";

    internal readonly record struct RepoSlug(string Owner, string Name)
    {
        public string FullName => Owner + "/" + Name;

        public string[] Parts => [Owner, Name];
    }

    internal static bool TrySplitRepo(string? text, out RepoSlug repo)
    {
        repo = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Split('/');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            return false;
        }

        repo = new RepoSlug(parts[0], parts[1]);
        return true;
    }

    internal static async ValueTask<IReadOnlyList<RepoSlug>> ReadProfileRepos(IApprovedProfile? approved, CancellationToken cancellationToken)
    {
        if (approved is null)
        {
            return [];
        }

        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        return latest.IsError || latest.Value?.Profile.Context is not { } context
            ? []
            : ExtractRepos(context);
    }

    internal static Dictionary<string, string> Parse(string? cursor)
    {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return map;
        }

        try
        {
            using var document = JsonDocument.Parse(cursor);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty(ReposKey, out var repos)
                || repos.ValueKind != JsonValueKind.Object)
            {
                return map;
            }

            foreach (var entry in repos.EnumerateObject())
            {
                if (entry.Value.ValueKind == JsonValueKind.String && entry.Value.GetString() is { Length: > 0 } value)
                {
                    map[entry.Name] = value;
                }
            }
        }
        catch (JsonException)   // boundary: a legacy single-repo cursor or corrupt JSON falls back to a clean baseline per repo
        {
            return map;
        }

        return map;
    }

    internal static string Format(IReadOnlyDictionary<string, string> cursors)
    {
        var repos = new JsonObject();
        foreach (var (repo, value) in cursors.OrderBy(static kv => kv.Key, StringComparer.OrdinalIgnoreCase).ThenBy(static kv => kv.Key, StringComparer.Ordinal))
        {
            repos[repo] = value;
        }

        return new JsonObject { [ReposKey] = repos }.ToJsonString();
    }

    private static List<RepoSlug> ExtractRepos(JsonElement context)
    {
        if (context.ValueKind != JsonValueKind.Object
            || !context.TryGetProperty("sources", out var sources) || sources.ValueKind != JsonValueKind.Object
            || !sources.TryGetProperty("github", out var github) || github.ValueKind != JsonValueKind.Object
            || !github.TryGetProperty("repos", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        Dictionary<string, RepoSlug> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (var item in list.EnumerateArray().Where(static i => i.ValueKind == JsonValueKind.String))
        {
            if (TrySplitRepo(item.GetString(), out var parsed))
            {
                _ = seen.TryAdd(parsed.FullName, parsed);
            }
        }

        return [.. seen.Values.OrderBy(static r => r.FullName, StringComparer.OrdinalIgnoreCase).ThenBy(static r => r.FullName, StringComparer.Ordinal)];
    }
}
