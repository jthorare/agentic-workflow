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
    /// <param name="screen">The screen.</param>
    /// <param name="pose">The pose.</param>
    /// <returns>The folder.</returns>
    public static string FolderOf(string runDirectory, string screen, IosPose pose) => $"{runDirectory.TrimEnd('/')}/{NameOf(screen, pose)}";

    /// <summary>The name of a frame: its folder, its picture and its approved frame share it.</summary>
    /// <param name="screen">The screen.</param>
    /// <param name="pose">The pose.</param>
    /// <returns>'&lt;screen&gt;-&lt;pose&gt;'.</returns>
    public static string NameOf(string screen, IosPose pose) => $"{screen}-{IosPoses.NameOf(pose)}";

    /// <summary>The files a capture writes, before anything is compared.</summary>
    /// <param name="runDirectory">The run directory (absolute).</param>
    /// <param name="screen">The screen.</param>
    /// <param name="pose">The pose.</param>
    /// <returns>The files.</returns>
    public static IosFrameFiles For(string runDirectory, string screen, IosPose pose)
    {
        var folder = FolderOf(runDirectory, screen, pose);
        return new IosFrameFiles($"{folder}/{NameOf(screen, pose)}.png", $"{folder}/tree.json", Baseline: null, Diff: null);
    }
}
