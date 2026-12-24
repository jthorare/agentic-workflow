namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>What one fence step did.</summary>
public enum RecheckOutcome
{
    /// <summary>A new generation was scheduled; its fence is on the step.</summary>
    Started = 1,

    /// <summary>The delivery joined the read that is scheduled and not started.</summary>
    Joined = 2,

    /// <summary>The read is collecting: one more read follows it.</summary>
    Queued = 3,

    /// <summary>The delivery was seen already, or the plan version was started already: nothing changes.</summary>
    Duplicate = 4,

    /// <summary>The read started collecting.</summary>
    Collecting = 5,

    /// <summary>The read's result may be recorded.</summary>
    Accepted = 6,

    /// <summary>The target moved between the first and last page: the result is dropped and a fresh read is scheduled.</summary>
    Discarded = 7,

    /// <summary>The token is not the current generation's: nothing may be recorded.</summary>
    Stale = 8,
}
