namespace Aw.Sindri.Core.Connections;

/// <summary>The hosts a connected GitHub account was made for. Its token (a gh login's or a device-flow one) goes to no other host.</summary>
public static class GitHubHosts
{
    /// <summary>Whether a configured GitHub host is github.com itself.</summary>
    /// <param name="host">The host a profile names, or null when it names none.</param>
    /// <returns>True for no host, github.com and api.github.com, in any case.</returns>
    public static bool IsGitHubCom(string? host) =>
        host is null || string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase) || string.Equals(host, "api.github.com", StringComparison.OrdinalIgnoreCase);
}
