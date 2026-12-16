using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Reads a skill launch's result file for <see cref="SkillResultReader"/>: its bytes and when it was last written.</summary>
internal static class SkillResultFiles
{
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
