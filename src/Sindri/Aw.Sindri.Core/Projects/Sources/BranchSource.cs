using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Projects.Sources;

/// <summary>A branch, or a branch-name prefix, that makes a repo's PRs count for a project (#4333): the PR's head branch equals the name, or starts with it for a prefix.</summary>
/// <param name="Repo">owner/name of the repo the branch is in.</param>
/// <param name="Name">The branch name, which may hold '/'; for a prefix, what the name starts with.</param>
/// <param name="IsPrefix">True for a prefix, false for one exact branch.</param>
public sealed record BranchSource(string Repo, string Name, [property: JsonPropertyName("prefix")] bool IsPrefix)
{
    /// <summary>Reads a GitHub link that names a branch: <c>https://github.com/&lt;o&gt;/&lt;r&gt;/tree/&lt;branch&gt;</c> (the name may hold '/'), or GitHub's branch search <c>https://github.com/&lt;o&gt;/&lt;r&gt;/branches/all?query=&lt;prefix&gt;</c> (a prefix).</summary>
    /// <param name="url">The link.</param>
    /// <returns>The branch source, or null when the link is neither shape.</returns>
    public static BranchSource? FromLink(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Fragment.Length > 0)
        {
            return null;
        }

        var parts = uri.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString).ToArray();
        return parts is [{ Length: > 0 } owner, { Length: > 0 } name, ..] ? Of(owner + "/" + name, parts[2..], uri.Query) : null;
    }

    // what follows owner/repo: "tree/<branch...>" with no query, or "branches/all" with exactly "?query=<prefix>"
    private static BranchSource? Of(string repo, string[] rest, string query)
    {
        const string Query = "?query=";
        if (query.Length == 0)
        {
            return rest is ["tree", _, ..] ? new BranchSource(repo, string.Join('/', rest[1..]), IsPrefix: false) : null;
        }

        var prefix = query.StartsWith(Query, StringComparison.Ordinal) && !query.Contains('&', StringComparison.Ordinal) ? Uri.UnescapeDataString(query[Query.Length..]) : string.Empty;
        return rest is ["branches", "all"] && prefix.Length > 0 ? new BranchSource(repo, prefix, IsPrefix: true) : null;
    }
}
