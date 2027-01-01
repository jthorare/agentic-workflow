namespace Aw.Sindri.Core.Workshop;

/// <summary>A person's yes to exactly these steps in this repo.</summary>
/// <param name="Repo">The repo's name in the profile.</param>
/// <param name="Root">The repo's folder, its main checkout with links resolved: the same name for another folder needs a new yes.</param>
/// <param name="Hash">The hash of the steps (<see cref="WorkshopPlan.Hash"/>).</param>
/// <param name="At">When.</param>
/// <param name="By">The actor who said it.</param>
/// <param name="Worktree">The one worktree the yes counts for, when its commits may come from somebody else; null for every worktree with the repo's own commits.</param>
/// <param name="Commit">The one commit of <paramref name="Worktree"/> the yes counts for, or null.</param>
public sealed record WorkshopApproval(string Repo, string Root, string Hash, DateTimeOffset At, string By, string? Worktree = null, string? Commit = null)
{
    /// <summary>Whether this yes counts for these steps in this checkout as it is now.</summary>
    /// <param name="target">The checkout.</param>
    /// <param name="hash">The hash of the steps that shall run.</param>
    /// <param name="origin">Where the checkout's commits come from.</param>
    /// <returns>True when it does.</returns>
    public bool Covers(WorkshopTarget target, string hash, WorkshopOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(origin);
        var where = Worktree is null && Commit is null
            ? origin.Doubt is null
            : Commit is not null && Same(Worktree, target.Worktree) && Same(Commit, origin.Commit);
        return where && Same(Repo, target.Repo) && Same(Root, target.Root) && Same(Hash, hash);
    }

    private static bool Same(string? one, string? other) => string.Equals(one, other, StringComparison.Ordinal);
}
