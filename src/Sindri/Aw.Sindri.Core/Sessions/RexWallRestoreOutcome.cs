namespace Aw.Sindri.Core.Sessions;

/// <summary>What one Rex Wall restore did (issue 5537).</summary>
/// <param name="Restored">The moves that are undone: the block is back in its original session, or was already there.</param>
/// <param name="Failed">The moves that could not be undone, each with its reason.</param>
public sealed record RexWallRestoreOutcome(IReadOnlyList<RexWallMove> Restored, IReadOnlyList<RexWallRestoreFailure> Failed);
