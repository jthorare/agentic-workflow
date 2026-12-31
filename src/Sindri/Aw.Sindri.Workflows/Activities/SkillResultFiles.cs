using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Reads a skill launch's result file for <see cref="SkillResultReader"/>: its bytes and when it was last written.</summary>
internal static class SkillResultFiles
{
    private const int MaxLinks = 40;

    /// <summary>The bounds of a watch's result.</summary>
    /// <param name="watch">The skill launch.</param>
    /// <returns>The bounds; null for a watch with no folders.</returns>
    public static SkillPathBounds? BoundsOf(SkillWatch watch) => watch.ResultFolders is { } folders ? new SkillPathBounds(folders, RealPath) : null;

    /// <summary>The path with every link and '..' resolved.</summary>
    /// <param name="path">An absolute path.</param>
    /// <returns>The real path; null when the links loop or can't be read.</returns>
    public static string? RealPath(string path)
    {
        try
        {
            var links = MaxLinks;
            return Walk("/", path, ref links);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // why: every part's link is followed, and '..' steps up from where the links before it lead, as the file system reads it; Path.GetFullPath would drop it with the link's name
    private static string? Walk(string from, string path, ref int links)
    {
        var current = path.StartsWith('/') ? "/" : from;
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static p => !string.Equals(p, ".", StringComparison.Ordinal)))
        {
            if (Step(current, part, ref links) is not { } next)
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    private static string? Step(string current, string part, ref int links)
    {
        if (string.Equals(part, "..", StringComparison.Ordinal))
        {
            return Path.GetDirectoryName(current) ?? "/";
        }

        var next = Path.Combine(current, part);
        if (new FileInfo(next).LinkTarget is not { } target)
        {
            return next;
        }

        return links-- == 0 ? null : Walk(current, target, ref links);   // why: a loop of links ends here
    }

    /// <summary>Reads the file.</summary>
    /// <param name="path">The result file.</param>
    /// <returns>The file; null when it is absent or can't be read yet.</returns>
    public static SkillResultFile? Read(string path)
    {
        try
        {
            return File.Exists(path) ? new SkillResultFile(File.ReadAllBytes(path), new DateTimeOffset(File.GetLastWriteTimeUtc(path))) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;   // boundary: a file that can't be read yet is read again at the next turn end
        }
    }
}
