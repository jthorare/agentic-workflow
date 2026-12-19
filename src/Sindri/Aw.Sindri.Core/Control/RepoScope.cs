using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Control;

/// <summary>The pure half of repo resolution (API spec §3.1): which repo entry contains a main checkout.</summary>
public static class RepoScope
{
    /// <summary>
    /// The entry whose path contains <paramref name="checkout"/> (equal to it, or a parent of it by whole path segments,
    /// so '/work/demo' doesn't contain '/work/demolition'); the longest path wins.
    /// </summary>
    /// <param name="checkout">The main checkout's real path (absolute, '/'-separated).</param>
    /// <param name="repos">The repo entries, their paths already real.</param>
    /// <returns>The entry's name, or null when none contains it (an entry whose name isn't a valid repo name is skipped).</returns>
    public static RepoName? Longest(string checkout, IReadOnlyList<RepoEntry> repos)
    {
        var target = Trimmed(checkout);
        RepoName? best = null;
        var longest = -1;
        foreach (var repo in repos)
        {
            var path = Trimmed(repo.Path);
            if (path.Length > longest && Contains(path, target) && RepoName.TryFrom(repo.Name, out var name))
            {
                best = name;
                longest = path.Length;
            }
        }

        return best;
    }

    /// <summary>
    /// The profiled repo whose origin remote is <paramref name="remoteUrl"/>, for a checkout no profiled path contains (a clove copy-on-write clone, a detached T3 tree). The remotes are compared
    /// as host, owner and repo, so 'git@github.com:Acme/api.git' and 'https://github.com/acme/api' are one. Two profiled repos with the same remote are ambiguous: no match, never a guess.
    /// </summary>
    /// <param name="remoteUrl">The checkout's origin URL.</param>
    /// <param name="profiled">Each profiled repo and its origin URL; a repo with no origin is left out.</param>
    /// <returns>The repo's name, or null when none or more than one matches or the URL has no host, owner and repo.</returns>
    public static RepoName? ByNormalizedRemote(string remoteUrl, IReadOnlyList<(RepoName Name, string RemoteUrl)> profiled)
    {
        ArgumentNullException.ThrowIfNull(remoteUrl);
        ArgumentNullException.ThrowIfNull(profiled);
        if (NormalizeRemote(remoteUrl) is not { } wanted)
        {
            return null;
        }

        RepoName? found = null;
        foreach (var (name, url) in profiled)
        {
            if (!string.Equals(NormalizeRemote(url), wanted, StringComparison.Ordinal))
            {
                continue;
            }

            if (found is not null && found != name)
            {
                return null;   // two profiled repos share this remote
            }

            found = name;
        }

        return found;
    }

    /// <summary>The 'host/owner/repo' of a git remote URL (https, ssh or scp style), lower-cased, without a '.git' suffix; null when it is not that shape.</summary>
    /// <param name="url">The remote URL.</param>
    /// <returns>The normalized remote, or null.</returns>
    public static string? NormalizeRemote(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        var text = url.Trim();
        var scheme = text.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
        {
            text = text[(scheme + 3)..];
        }
        else if (text.StartsWith('/') || text.StartsWith('.'))
        {
            return null;   // a local path, not a remote
        }

        if (text.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = SplitRemote(StripUserInfo(text), scpStyle: scheme < 0);
        if (parts.Length != 3 || !IsHost(parts[0].Split(':')[0]))
        {
            return null;
        }

        parts[0] = parts[0].Split(':')[0];   // a port
        parts[2] = parts[2].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[2][..^4] : parts[2];
        return parts[2].Length == 0 ? null : string.Join('/', parts).ToLowerInvariant();
    }

    // A host has a dot or is localhost; 'home/me/repo' (from a file URL or a relative path) is not a remote.
    private static bool IsHost(string name) => name.Contains('.', StringComparison.Ordinal) || string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase);

    private static string StripUserInfo(string text)
    {
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        var at = text.AsSpan(0, slash < 0 ? text.Length : slash).LastIndexOf('@');
        return at >= 0 ? text[(at + 1)..] : text;
    }

    // scp style 'host:owner/repo' has a colon before any slash; the colon stands for the first slash.
    private static string[] SplitRemote(string text, bool scpStyle)
    {
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        var path = scpStyle && colon > 0 && (slash < 0 || colon < slash) ? string.Concat(text.AsSpan(0, colon), "/", text.AsSpan(colon + 1)) : text;
        return path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Trimmed(string path) => path.Length > 1 ? path.TrimEnd('/') : path;

    private static bool Contains(string parent, string path) =>
        string.Equals(parent, path, StringComparison.Ordinal)
        || path.StartsWith(parent.EndsWith('/') ? parent : parent + "/", StringComparison.Ordinal);
}
