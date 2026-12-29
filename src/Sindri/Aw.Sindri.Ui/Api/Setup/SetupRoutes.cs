using System.Globalization;

namespace Aw.Sindri.Ui.Api.Setup;

/// <summary>The paths of the setup calls (setup-once spec §7.2). The reads and the writes the app sends itself; the writes are desk actions, never a protected one.</summary>
internal static class SetupRoutes
{
    /// <summary>GET /sindri/setup.</summary>
    internal const string Read = "/sindri/setup";

    /// <summary>POST /sindri/setup/repos (AddRepo).</summary>
    internal const string Repos = "/sindri/setup/repos";

    /// <summary>POST /sindri/setup/mcp (RegisterMcp).</summary>
    internal const string Mcp = "/sindri/setup/mcp";

    internal static string Scan(string? root = null, int? depth = null)
    {
        var r = string.IsNullOrEmpty(root) ? null : "root=" + Uri.EscapeDataString(root);
        var d = depth is { } n ? string.Create(CultureInfo.InvariantCulture, $"depth={n}") : null;
        return (r, d) switch { (null, null) => Repos, (not null, null) => $"{Repos}?{r}", (null, not null) => $"{Repos}?{d}", _ => $"{Repos}?{r}&{d}" };
    }
}
