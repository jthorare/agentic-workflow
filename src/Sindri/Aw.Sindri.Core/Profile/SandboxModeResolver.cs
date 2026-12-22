using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sandbox;

namespace Aw.Sindri.Core.Profile;

/// <summary>Resolves whether a launch runs confined or unconfined: per-repo 'sandbox.repos.&lt;repo&gt;.mode', then global 'sandbox.mode', else <see cref="SandboxDefaults.Mode"/>.</summary>
public static class SandboxModeResolver
{
    /// <summary>Resolves the effective sandbox mode for <paramref name="repo"/>.</summary>
    /// <param name="settings">The profile's sandbox section, or null.</param>
    /// <param name="repo">The repo name.</param>
    /// <returns>The effective mode.</returns>
    public static SandboxMode For(SandboxSettings? settings, RepoName repo) =>
        For(settings, repo.Value);

    /// <summary>Resolves the effective sandbox mode for a repo name string (or null when no repo is known).</summary>
    /// <param name="settings">The profile's sandbox section, or null.</param>
    /// <param name="repo">The repo name, or null.</param>
    /// <returns>The effective mode.</returns>
    public static SandboxMode For(SandboxSettings? settings, string? repo) =>
        repo is { Length: > 0 } && settings?.Repos is { } repos && repos.TryGetValue(repo, out var declared) && declared.Mode is { } repoMode
            ? repoMode
            : settings?.Mode ?? SandboxDefaults.Mode;
}
