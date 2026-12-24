namespace Aw.Sindri.Core.Sessions;

/// <summary>One native Rex window the Wall moved into its session: where the block lived before, so a restore can put it back (issue 5537).</summary>
/// <param name="Block">The block the Wall asked for. Its window holds no other block.</param>
/// <param name="SourceSession">The Rex session the window was in before the move.</param>
/// <param name="SourceWindow">The window id in that session.</param>
/// <param name="WallSession">The Wall's Rex session the window moved to.</param>
public sealed record RexWallMove(string Block, string SourceSession, string SourceWindow, string WallSession);
