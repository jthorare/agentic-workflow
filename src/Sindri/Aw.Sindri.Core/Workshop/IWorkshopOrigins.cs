namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: whether a worktree's commits are the repo's own. In doubt they are not.</summary>
public interface IWorkshopOrigins
{
    /// <summary>Reads the worktree's current commit and where its commits come from. It asks git on this computer and never the network.</summary>
    /// <param name="target">The checkout and its repo root.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The commit and the doubt.</returns>
    public ValueTask<WorkshopOrigin> Of(WorkshopTarget target, CancellationToken cancellationToken);
}
