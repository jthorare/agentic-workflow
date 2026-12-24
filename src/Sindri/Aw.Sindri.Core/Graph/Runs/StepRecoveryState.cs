namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>Where a step's recovery is (teams seam 4). The node's status stays 'running' in the first three; the last two are Needs you rows, and only the last is red.</summary>
public enum StepRecoveryState
{
    /// <summary>"Reconnecting to the agent".</summary>
    Reconnecting,

    /// <summary>"Continuing where it stopped", or with a new conversation "Continuing with a new agent. The old conversation could not be opened."</summary>
    Continuing,

    /// <summary>"Waiting for your answer. The agent starts again when you answer."</summary>
    WaitingOwner,

    /// <summary>"Sindri stopped in the middle of this step. Did it happen?"</summary>
    NeedsCheck,

    /// <summary>"Tried twice. Needs you."</summary>
    Failed,
}
