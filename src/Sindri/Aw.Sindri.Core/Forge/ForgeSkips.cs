using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Forge;

/// <summary>A checkout whose pull requests Sindri does not read, because the forge does not list the host of its 'origin' (issues 6849, 6876). The doctor row and the board say it in these words.</summary>
public static class ForgeSkips
{
    /// <summary>Where the checkout was cloned from, when the forge does not list that host; null when it does or there is no 'origin'.</summary>
    /// <param name="forge">The effective forge configuration.</param>
    /// <param name="path">A checkout.</param>
    /// <param name="origins">Where each checkout was cloned from.</param>
    /// <returns>The skipped origin, or null.</returns>
    public static PullRepo? Of(ForgeSettings forge, string path, IRepoOrigins origins)
    {
        ArgumentNullException.ThrowIfNull(forge);
        ArgumentNullException.ThrowIfNull(origins);
        return origins.Of(path) is { } origin && !(forge.Hosts ?? []).Contains(origin.Host, StringComparer.OrdinalIgnoreCase) ? origin : null;
    }

    /// <summary>Which repos and hosts are skipped, and what to change.</summary>
    /// <param name="forge">The effective forge configuration.</param>
    /// <param name="skipped">The skipped repos by their profile name, at least one.</param>
    /// <returns>What happens and the fix.</returns>
    public static (string Detail, string Fix) Words(ForgeSettings forge, IReadOnlyList<(string Name, string Host)> skipped)
    {
        ArgumentNullException.ThrowIfNull(forge);
        ArgumentNullException.ThrowIfNull(skipped);
        var repos = string.Join(", ", skipped.Select(static r => $"{r.Name} ({r.Host})"));
        string[] missing = [.. skipped.Select(static r => r.Host).Distinct(StringComparer.OrdinalIgnoreCase)];
        if (EffectiveForge.IsConnectedGitHub(forge))
        {
            return (
                $"The connected GitHub reads github.com only, so Sindri does not look for pull requests from the branches of {repos}",
                SshName(missing) ?? $"for a GitHub server, set workflow.forge.adapter to github and workflow.forge.hosts to {(missing is [var only] ? only : "its host")} in profile.yaml");
        }

        // why: the github adapter refuses a second host (ForgeAdapters), so there "add it" would stop every pull request read
        var fix = string.Equals(forge.Adapter, "github", StringComparison.Ordinal) && (forge.Hosts?.Count ?? 0) + missing.Length > 1
            ? "the github adapter takes one host: set workflow.forge.hosts in profile.yaml to the host of the repos Sindri should read"
            : $"add {string.Join(", ", missing)} to workflow.forge.hosts in profile.yaml";
        return ($"workflow.forge.hosts does not list the host of {repos}, so Sindri does not look for pull requests from branches there", SshName(missing) ?? fix);
    }

    // why: 'ssh.github.com' and a name from the ssh config are no API server, so listing them would help nobody
    private static string? SshName(string[] hosts) =>
        Array.Find(hosts, static h => string.Equals(h, "ssh.github.com", StringComparison.OrdinalIgnoreCase) || !h.Contains('.', StringComparison.Ordinal)) is { } name
            ? $"'{name}' is an ssh name, not a server: set the repo's origin to the server's own address, such as github.com"
            : null;
}
