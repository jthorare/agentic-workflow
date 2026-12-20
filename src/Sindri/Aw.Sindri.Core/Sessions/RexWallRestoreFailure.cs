namespace Aw.Sindri.Core.Sessions;

/// <summary>A window a Rex Wall restore could not put back (issue 5537).</summary>
/// <param name="Move">The recorded move that was to be undone.</param>
/// <param name="Reason">Why it stayed where it is, in words the person can act on.</param>
public sealed record RexWallRestoreFailure(RexWallMove Move, string Reason);
