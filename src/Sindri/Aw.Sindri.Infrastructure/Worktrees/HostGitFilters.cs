namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>What <see cref="HostGitCommit"/> reads from git about filter drivers: the paths whose attribute names one, and the arguments that empty every driver the config names.</summary>
internal static class HostGitFilters
{
    /// <summary>
    /// The paths of 'git check-attr -z filter' output (path, attribute and value, each ended by NUL) whose filter attribute names a driver. 'unspecified', 'unset' and 'set' (a bare 'filter')
    /// name none, and git runs no filter for them. '' ('filter=') counts: git runs a driver of the empty name ('[filter ""]') for it.
    /// </summary>
    internal static IEnumerable<(string Path, string Filter)> FilteredPaths(string attributes)
    {
        var fields = attributes.Split('\0');
        for (var i = 0; i + 2 < fields.Length; i += 3)
        {
            if (fields[i + 2] is not ("unspecified" or "unset" or "set"))
            {
                yield return (fields[i], fields[i + 2]);
            }
        }
    }

    /// <summary>
    /// '-c filter.&lt;name&gt;.clean=' and the rest for every filter driver the repo's config names, so none of its commands runs (an empty command is no filter). The empty name counts:
    /// '[filter ""]' lists as 'filter..clean' and is emptied as '-c filter..clean='.
    /// </summary>
    internal static IEnumerable<string> FilterGuard(string names)
    {
        var drivers = names.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static n => n.StartsWith("filter.", StringComparison.Ordinal) && n.LastIndexOf('.') is var dot and >= 7 ? n[7..dot] : null)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);
        foreach (var driver in drivers)
        {
            foreach (var key in new[] { "clean=", "smudge=", "process=", "required=false" })
            {
                yield return "-c";
                yield return $"filter.{driver}.{key}";
            }
        }
    }
}
