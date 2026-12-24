namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Where a proof entry comes from.</summary>
public enum ProofOrigin
{
    /// <summary>This pull request's own proof, bound to its head and merge base.</summary>
    ThisPull = 1,

    /// <summary>A sibling pull request that merged into the base with its own proof.</summary>
    MergedSibling = 2,

    /// <summary>A sibling pull request the requirement is assigned to that hasn't merged: never proof on its own.</summary>
    AssignedSibling = 3,
}
