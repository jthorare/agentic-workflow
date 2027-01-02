namespace Aw.Kernel.Platform;

/// <summary>Finds a program installed in the same folder as this one. PATH is never searched.</summary>
public static class SiblingProgram
{
    /// <summary>The program <paramref name="name"/> beside <paramref name="self"/>, whose links are followed first.</summary>
    /// <param name="self">This program's own path.</param>
    /// <param name="name">The other program's file name.</param>
    /// <param name="project">The project that builds it: a debug build leaves each project in a folder of its own (artifacts/bin/&lt;project&gt;/debug).</param>
    /// <returns>Its path, or null when this path is unknown or the program isn't there.</returns>
    public static string? Find(string? self, string name, string project)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(project);
        if (self is null || Path.GetDirectoryName(RealPath.Of(self) ?? self) is not { } folder)
        {
            return null;
        }

        var beside = Path.Combine(folder, name);
        return File.Exists(beside) ? beside : Development(folder, name, project);
    }

    private static string? Development(string folder, string name, string project)
    {
#if DEBUG
        var built = Path.GetFullPath(Path.Combine(folder, "..", "..", project, Path.GetFileName(folder), name));
        return File.Exists(built) ? built : null;
#else
        _ = (folder, name, project);
        return null;
#endif
    }
}
