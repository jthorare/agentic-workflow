namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Port: how many bytes a worktree's folder holds, measured in the background (issue 5042). A read never walks a folder: it answers what the last measure found and asks for a new one when
/// there is none or it is old. The sizes live in memory only, so each one is null again after a restart until its first measure ends.
/// </summary>
public interface IWorktreeSizes
{
    /// <summary>The size the last measure of <paramref name="path"/> found. It returns at once, and queues a measure when the folder was never measured or the measure is old.</summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <returns>The bytes of the files in the folder; null when no measure ended yet, the folder is gone or it could not be read.</returns>
    public long? Read(string path);

    /// <summary>Waits for the next queued folder and measures it. The background loop calls this again and again; one folder is measured at a time.</summary>
    /// <param name="cancellationToken">Cancels the wait and the walk.</param>
    /// <returns>A task that ends when one folder was measured.</returns>
    public ValueTask MeasureNext(CancellationToken cancellationToken);
}
