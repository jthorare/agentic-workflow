namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What the publication activities answer.</summary>
/// <param name="Head">The PR head on origin; null when it couldn't be read.</param>
/// <param name="Holds">True when the head holds the fix.</param>
/// <param name="Closed">True when the forge says the PR is merged or closed.</param>
internal sealed record PrPublicationState(string? Head, bool Holds, bool Closed = false)
{
    // why: a method and not a property, so the activity's payload keeps its recorded shape
    /// <summary>True when there is nothing left to wait for: the fix is in or the PR is closed.</summary>
    /// <returns>Whether the wait is over.</returns>
    public bool Settled() => Holds || Closed;
}
