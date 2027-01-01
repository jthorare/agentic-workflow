namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Safe pause state entered when a semantic target is missing in any participating world.</summary>
/// <param name="IsPaused">True when replay is safely paused pending branch switch or user resume.</param>
/// <param name="WorldId">Identifier of the world that lacked the target, or null when active.</param>
/// <param name="Branch">Branch name of the world that lacked the target, or null when active.</param>
/// <param name="MissingAnchor">Ranked semantic anchor label that failed to resolve, or null when active.</param>
/// <param name="Reason">Human-readable explanation shown in the pause banner.</param>
public sealed record MultiversePauseState(
    bool IsPaused,
    MultiverseWorldId? WorldId = null,
    string? Branch = null,
    string? MissingAnchor = null,
    string Reason = "")
{
    /// <summary>Running (not paused) state.</summary>
    public static MultiversePauseState None { get; } = new(IsPaused: false);

    /// <summary>Creates a safe missing-target pause state naming the world, branch, and missing semantic anchor.</summary>
    /// <param name="worldId">World identifier.</param>
    /// <param name="branch">Branch name.</param>
    /// <param name="anchor">Ranked semantic anchor label.</param>
    /// <returns>Paused state.</returns>
    public static MultiversePauseState MissingTarget(MultiverseWorldId worldId, string branch, string anchor) =>
        new(
            IsPaused: true,
            worldId,
            branch,
            anchor,
            $"Paused: '{anchor}' was not found in branch '{branch}' ({worldId.Value}). Blind coordinate replay was skipped.");
}
