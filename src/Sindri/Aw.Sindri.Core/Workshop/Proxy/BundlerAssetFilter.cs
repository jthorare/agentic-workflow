namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>Excludes dev bundler assets and TypeScript source files from the workshop traffic log.</summary>
public static class BundlerAssetFilter
{
    private static readonly string[] _excludedPrefixes = ["/@fs/", "/@id/", "/@vite/", "/node_modules/.vite/"];
    private static readonly string[] _excludedSuffixes = [".map", ".tsx", ".ts"];

    /// <summary>Returns true when <paramref name="path"/> is a bundler asset or source file that should stay out of the traffic log.</summary>
    /// <param name="path">The request path or target, with or without query string or fragment.</param>
    /// <returns>True when excluded from traffic recording.</returns>
    public static bool IsExcluded(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var clean = NormalizePath(path);
        return HasExcludedPrefix(clean) || HasExcludedSuffix(clean);
    }

    private static string NormalizePath(string path)
    {
        var cut = path.IndexOfAny(['?', '#']);
        var trimmed = cut >= 0 ? path[..cut] : path;
        return trimmed.Replace('\\', '/');
    }

    private static bool HasExcludedPrefix(string path) =>
        _excludedPrefixes.Any(prefix => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        || path.Contains("/node_modules/.vite/", StringComparison.OrdinalIgnoreCase);

    private static bool HasExcludedSuffix(string path) =>
        _excludedSuffixes.Any(suffix => path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
}
