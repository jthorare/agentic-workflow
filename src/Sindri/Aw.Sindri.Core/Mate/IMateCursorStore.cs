using Aw.Kernel;

namespace Aw.Sindri.Core.Mate;

/// <summary>Keeps the watch's progress across launches and restarts (issue 5730), one per home.</summary>
public interface IMateCursorStore
{
    /// <summary>The saved progress.</summary>
    /// <returns>Null when none was ever saved; an error when it can't be read, which never resets it.</returns>
    public Result<MateProgress?> Load();

    /// <summary>Replaces the saved progress atomically.</summary>
    /// <param name="progress">The progress.</param>
    /// <returns>Success, or why it was not saved.</returns>
    public Result<Unit> Save(MateProgress progress);
}
