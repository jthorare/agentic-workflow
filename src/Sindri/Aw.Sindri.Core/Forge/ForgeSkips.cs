using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Forge;

/// <summary>A checkout from whose branches Sindri does not look for pull requests, because the forge does not list the host of its 'origin' (issues 6849, 6876). The doctor row and the board say it in these words.</summary>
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
        string[] servers = [.. missing.Where(static h => !IsSshHost(h))];
        var connected = EffectiveForge.IsConnectedGitHub(forge);
        var detail = connected
            ? $"The connected GitHub reads github.com only, so Sindri does not look for pull requests from the branches of {repos}"
            : $"workflow.forge.hosts does not list the host of {repos}, so Sindri does not look for pull requests from branches there";
        List<string> fixes = [];
        if (servers.Length > 0)
        {
            fixes.Add(connected ? UseAdapter(servers) : ListHosts(forge, servers));
        }

        if (servers.Length < missing.Length)
        {
            fixes.Add("'ssh.github.com' is an ssh name, not a server: set the repo's origin to the server's own address, such as github.com");
        }

        // why: a company's server may have a name without a dot too, so the ssh case is only an 'if'
        fixes.AddRange(servers.Where(static h => !h.Contains('.', StringComparison.Ordinal))
            .Select(static h => $"if {h} is a name from your ssh config, set the repo's origin to the server's own address instead"));
        return (detail, string.Join("; ", fixes));
    }

    /// <summary>The note on a board's card: what happens first, the setting last. A person reads it.</summary>
    /// <param name="forge">The effective forge configuration.</param>
    /// <param name="name">The skipped repo's profile name.</param>
    /// <param name="host">The host of its 'origin'.</param>
    /// <returns>The note.</returns>
    public static string Line(ForgeSettings forge, string name, string host)
    {
        ArgumentNullException.ThrowIfNull(forge);
        ArgumentNullException.ThrowIfNull(host);
        var start = $"Sindri doesn't look for pull requests from {name}'s branches: ";
        if (IsSshHost(host))
        {
            return $"{start}its origin goes to {host}, an ssh name and not a server. Set the origin to the server's own address, such as github.com.";
        }

        var ssh = host.Contains('.', StringComparison.Ordinal) ? string.Empty : $"If {host} is a name from your ssh config, set the origin to the server's own address. ";
        if (EffectiveForge.IsConnectedGitHub(forge))
        {
            return $"{start}the connected GitHub reads github.com only, not {host}. {ssh}For a GitHub server, set workflow.forge.adapter to github and workflow.forge.hosts (profile.yaml).";
        }

        return string.Equals(forge.Adapter, "github", StringComparison.Ordinal) && (forge.Hosts?.Count ?? 0) > 0
            ? $"{start}its server is {host}, and the github adapter reads one host only. {ssh}That host is set in workflow.forge.hosts (profile.yaml)."
            : $"{start}its server {host} isn't listed. {ssh}Add it to workflow.forge.hosts (profile.yaml).";
    }

    // why: 'ssh.github.com' is GitHub's ssh door and no API server, so listing it would help nobody
    private static bool IsSshHost(string host) => string.Equals(host, "ssh.github.com", StringComparison.OrdinalIgnoreCase);

    private static string UseAdapter(string[] servers) =>
        $"for a GitHub server, set workflow.forge.adapter to github and workflow.forge.hosts to {(servers is [var only] ? only : "its host")} in profile.yaml";

    // why: the github adapter refuses a second host (ForgeAdapters), so there "add it" would stop every pull request read
    private static string ListHosts(ForgeSettings forge, string[] servers) =>
        string.Equals(forge.Adapter, "github", StringComparison.Ordinal) && (forge.Hosts?.Count ?? 0) + servers.Length > 1
            ? "the github adapter takes one host: set workflow.forge.hosts in profile.yaml to the host of the repos Sindri should read"
            : $"add {string.Join(", ", servers)} to workflow.forge.hosts in profile.yaml";
}
