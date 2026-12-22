namespace Aw.Meta.Features.LaneRecycle;

/// <summary>What the key about to be typed does to the lane's background agents.</summary>
internal enum BackgroundAgents
{
    /// <summary>They go on: /clear starts a new session in the same process, and their results arrive there.</summary>
    Survive,

    /// <summary>They end with the process: /exit.</summary>
    End,
}
