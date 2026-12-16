namespace Aw.Meta.Core.Idle;

/// <summary>What one look found a lane doing.</summary>
internal enum IdleState
{
    /// <summary>The look could not tell: no pane, no hook beat yet. The clock is left as it was.</summary>
    Unknown = 0,

    /// <summary>The lane works: a turn runs, or its input box holds text.</summary>
    Busy = 1,

    /// <summary>The lane sits at an empty prompt with nothing running.</summary>
    Idle = 2,

    /// <summary>A remote lane whose state can't be read: only the time of its last message is known (LANE IDLE?).</summary>
    Unseen = 3,
}
