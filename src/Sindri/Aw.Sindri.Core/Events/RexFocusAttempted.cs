namespace Aw.Sindri.Core.Events;

/// <summary>The audit row of one Open in Rex attempt (boards spec D6): who asked is the envelope's actor, the rest is here. Not public.</summary>
/// <param name="Target">The Rex block id, after it passed the id check.</param>
/// <param name="Code">'ok', or the error code the attempt ended with (SND-AUTH-002, SND-BOARD-005).</param>
public sealed record RexFocusAttempted(string Target, string Code);
