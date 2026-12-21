namespace Aw.Sindri.Core.Sessions;

/// <summary>The Rex block and session returned when opening or focusing a tmux session in Rex.</summary>
/// <param name="Block">The Rex block id.</param>
/// <param name="Session">The Rex session id.</param>
public sealed record RexOpenedBlock(string Block, string Session);
