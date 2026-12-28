namespace Aw.Sindri.Core.FixProofs;

/// <summary>What the runs on both commits say together.</summary>
public enum ProofVerdict
{
    /// <summary>The check failed every time on the old commit and passed every time on the new one.</summary>
    Fixed = 1,

    /// <summary>The check failed every time on both commits.</summary>
    StillThere = 2,

    /// <summary>The check passed every time on the old commit, so it doesn't show the fault and proves nothing.</summary>
    NeverFailed = 3,

    /// <summary>The runs on one commit don't agree.</summary>
    ComesAndGoes = 4,

    /// <summary>A run said nothing, or runs are missing.</summary>
    CantTell = 5,
}
