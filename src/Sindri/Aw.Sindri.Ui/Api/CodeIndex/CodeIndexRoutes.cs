using System.Globalization;

namespace Aw.Sindri.Ui.Api.CodeIndex;

/// <summary>The paths of the code-index routes. A repo or a path is only ever a query value, escaped.</summary>
internal static class CodeIndexRoutes
{
    /// <summary>GET /sindri/code-index/file-callers?repo=&amp;path=&amp;path=&amp;perFile=.</summary>
    /// <param name="repo">The repo whose index answers.</param>
    /// <param name="paths">The files whose outside callers are read.</param>
    /// <param name="perFile">The most rows to return for each file.</param>
    /// <returns>The path with its query.</returns>
    internal static string FileCallers(string repo, IReadOnlyList<string> paths, int perFile)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var parts = new List<string> { "repo=" + Uri.EscapeDataString(repo) };
        parts.AddRange(paths.Select(p => "path=" + Uri.EscapeDataString(p)));
        parts.Add("perFile=" + perFile.ToString(CultureInfo.InvariantCulture));
        return "/sindri/code-index/file-callers?" + string.Join('&', parts);
    }
}
