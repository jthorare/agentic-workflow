namespace Aw.Meta.Core.Idle;

/// <summary>A lane that tripped LANE IDLE as many times in a row as idle.escalateAfter says: the owner gets a queue item.</summary>
/// <param name="Lane">The lane name.</param>
/// <param name="Count">How many times in a row.</param>
/// <param name="Minutes">How long it has been idle.</param>
internal sealed record IdleEscalation(string Lane, int Count, int Minutes);
