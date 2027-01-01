namespace Aw.Sindri.Core.Launch;

/// <summary>How long jobs waited for a build slot, as the 'heavy' script records it (#6323).</summary>
public interface ISlotWaits
{
    /// <summary>The time between <paramref name="since"/> and <paramref name="now"/> in which a job run from inside <paramref name="worktree"/> waited.</summary>
    /// <param name="worktree">The step's worktree.</param>
    /// <param name="since">When the step's session started.</param>
    /// <param name="now">The end of the span asked about.</param>
    /// <returns>Zero when nothing is recorded, as with an older 'heavy'.</returns>
    public TimeSpan Waited(string worktree, DateTimeOffset since, DateTimeOffset now);

    /// <summary>Since when a job run from inside <paramref name="worktree"/> waits for a build slot now (#6437).</summary>
    /// <param name="worktree">The step's worktree.</param>
    /// <returns>When the oldest of them began to wait; null when none waits, as with an older 'heavy'.</returns>
    public DateTimeOffset? WaitingSince(string worktree) => null;

    /// <summary>How many jobs wait now for a slot the whole computer shares. A job that waits for an earlier one of its own session doesn't count.</summary>
    /// <returns>The number.</returns>
    public int WaitingJobs() => 0;
}
