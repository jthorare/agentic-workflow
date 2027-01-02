namespace Aw.Evidence.Core.Ios;

/// <summary>The files of one frame.</summary>
/// <param name="Frame">The simulator's picture.</param>
/// <param name="Tree">The app's element tree at that moment.</param>
/// <param name="Baseline">The approved frame it was compared with; null when there is none.</param>
/// <param name="Diff">The pixel diff; null when nothing was compared.</param>
public sealed record IosFrameFiles(string Frame, string Tree, string? Baseline, string? Diff)
{
    /// <summary>The folder of a frame.</summary>
    /// <param name="runDirectory">The run directory (absolute).</param>
    /// <param name="shot">The frame.</param>
    /// <returns>The folder.</returns>
    public static string FolderOf(string runDirectory, IosShot shot) => $"{runDirectory.TrimEnd('/')}/{shot.Name}";

    /// <summary>The frame at one pixel per point, the size approved frames are kept at: a run compares this one, and a person approves it.</summary>
    /// <param name="runDirectory">The run directory (absolute).</param>
    /// <param name="shot">The frame.</param>
    /// <returns>The file.</returns>
    public static string SmallOf(string runDirectory, IosShot shot) => $"{runDirectory.TrimEnd('/')}/at-1x/{shot.Name}.png";

    /// <summary>The files a capture writes, before anything is compared.</summary>
    /// <param name="runDirectory">The run directory (absolute).</param>
    /// <param name="shot">The frame.</param>
    /// <returns>The files.</returns>
    public static IosFrameFiles For(string runDirectory, IosShot shot)
    {
        var folder = FolderOf(runDirectory, shot);
        return new IosFrameFiles($"{folder}/{shot.Name}.png", $"{folder}/tree.json", Baseline: null, Diff: null);
    }
}
