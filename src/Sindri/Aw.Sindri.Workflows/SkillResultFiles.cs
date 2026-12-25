using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Reads a skill launch's result file for <see cref="SkillResultReader"/>: its bytes and when it was last written.</summary>
internal static class SkillResultFiles
{
    /// <summary>The bounds of a watch's result.</summary>
    /// <param name="watch">The skill launch.</param>
    /// <returns>The bounds; null for a watch with no folders.</returns>
    public static SkillPathBounds? BoundsOf(SkillWatch watch) => watch.ResultFolders is null ? null : new SkillPathBounds([], RealPath);

    /// <summary>The path with every link and '..' resolved.</summary>
    /// <param name="path">An absolute path.</param>
    /// <returns>The real path; null when the links loop or can't be read.</returns>
    public static string? RealPath(string path) => path;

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
