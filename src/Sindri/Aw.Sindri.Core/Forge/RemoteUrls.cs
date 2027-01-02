namespace Aw.Sindri.Core.Forge;

/// <summary>Reads git remote urls: https, ssh:// or scp-style ('git@github.com:owner/name.git').</summary>
public static class RemoteUrls
{
    /// <summary>The repository a remote url names; null for a url that isn't host/owner/name.</summary>
    /// <param name="url">The remote url.</param>
    /// <returns>The repository, or null.</returns>
    public static PullRepo? Repo(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        string host;
        string path;
        if (url.Contains("://", StringComparison.Ordinal) && Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            (host, path) = (uri.Host, uri.AbsolutePath.Trim('/'));
        }
        else if (url.IndexOf(':', StringComparison.Ordinal) is var colon and > 0 && !url.Contains("://", StringComparison.Ordinal))
        {
            (host, path) = (url[..colon][(url.IndexOf('@', StringComparison.Ordinal) + 1)..], url[(colon + 1)..].Trim('/'));
        }
        else
        {
            return null;
        }

        var parts = (path.EndsWith(".git", StringComparison.Ordinal) ? path[..^4] : path).Split('/');
        return host.Length > 0 && parts is [{ Length: > 0 } owner, { Length: > 0 } name] ? new PullRepo(host, owner, name) : null;
    }
}
